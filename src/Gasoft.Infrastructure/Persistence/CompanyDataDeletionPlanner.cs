using Gasoft.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Gasoft.Infrastructure.Persistence;

public sealed record CompanyDataDeleteStatement(
    string TableName,
    string Sql,
    bool RepeatUntilNoRowsAffected);

public static class CompanyDataDeletionPlanner
{
    public static IReadOnlyList<CompanyDataDeleteStatement> CreateStatements(IModel model)
    {
        var companyType = model.FindEntityType(typeof(Company))
            ?? throw new InvalidOperationException("The company entity is missing from the EF model.");
        var tableTypes = model.GetEntityTypes()
            .Where(entityType => entityType.GetTableName() is not null)
            .ToArray();
        var deletionTypes = tableTypes
            .Where(entityType =>
                entityType == companyType ||
                entityType.FindProperty(nameof(TenantOwnedEntity.TenantId)) is not null &&
                entityType.FindProperty("CompanyId") is not null)
            .ToHashSet();
        var foreignKeys = tableTypes.SelectMany(entityType => entityType.GetForeignKeys()).ToArray();

        bool addedType;
        do
        {
            addedType = false;
            foreach (var foreignKey in foreignKeys)
            {
                if (deletionTypes.Contains(foreignKey.PrincipalEntityType) &&
                    deletionTypes.Add(foreignKey.DeclaringEntityType))
                    addedType = true;
            }
        } while (addedType);

        var orderedTypes = OrderDependentsFirst(companyType, deletionTypes, foreignKeys);
        var seenTables = new HashSet<(string? Schema, string Table)>();
        var statements = new List<CompanyDataDeleteStatement>();
        foreach (var entityType in orderedTypes)
        {
            var tableName = entityType.GetTableName()!;
            var schema = entityType.GetSchema();
            if (!seenTables.Add((schema, tableName)))
                continue;

            var alias = "d0";
            var predicates = new List<string>
            {
                BuildCompanyScope(
                    entityType,
                    alias,
                    companyType,
                    deletionTypes,
                    new HashSet<IEntityType>(),
                    1)
            };
            var selfReferences = entityType.GetForeignKeys()
                .Where(foreignKey =>
                    foreignKey.PrincipalEntityType == entityType &&
                    foreignKey.DeleteBehavior is not (DeleteBehavior.Cascade or DeleteBehavior.SetNull))
                .ToArray();
            for (var index = 0; index < selfReferences.Length; index++)
            {
                var foreignKey = selfReferences[index];
                var childAlias = $"s{index}";
                var comparisons = foreignKey.Properties
                    .Zip(foreignKey.PrincipalKey.Properties)
                    .Select(pair =>
                        $"{Column(childAlias, entityType, pair.First)} = " +
                        $"{Column(alias, entityType, pair.Second)}")
                    .ToArray();
                if (comparisons.Length == 0)
                    continue;

                var childScope = BuildCompanyScope(
                    entityType,
                    childAlias,
                    companyType,
                    deletionTypes,
                    new HashSet<IEntityType>(),
                    1);
                predicates.Add(
                    $"NOT EXISTS (SELECT 1 FROM {TableName(entityType)} AS {Quote(childAlias)} " +
                    $"WHERE {string.Join(" AND ", comparisons)} AND ({childScope}))");
            }

            var sql =
                $"DELETE FROM {TableName(entityType)} AS {Quote(alias)} WHERE {string.Join(" AND ", predicates)}";
            statements.Add(new CompanyDataDeleteStatement(
                TableName(entityType),
                sql,
                selfReferences.Length > 0));
        }

        return statements;
    }

    private static IReadOnlyList<IEntityType> OrderDependentsFirst(
        IEntityType companyType,
        IReadOnlySet<IEntityType> deletionTypes,
        IReadOnlyList<IForeignKey> foreignKeys)
    {
        var ordered = new List<IEntityType>();
        var states = new Dictionary<IEntityType, int>();

        void Visit(IEntityType entityType)
        {
            if (states.TryGetValue(entityType, out var state))
            {
                if (state == 1)
                    throw new InvalidOperationException("Company data contains a circular foreign-key dependency.");
                return;
            }

            states[entityType] = 1;
            foreach (var dependent in foreignKeys
                .Where(foreignKey =>
                    foreignKey.PrincipalEntityType == entityType &&
                    foreignKey.DeclaringEntityType != entityType &&
                    deletionTypes.Contains(foreignKey.DeclaringEntityType))
                .Select(foreignKey => foreignKey.DeclaringEntityType)
                .Distinct()
                .OrderBy(dependent => dependent.Name, StringComparer.Ordinal))
                Visit(dependent);

            states[entityType] = 2;
            ordered.Add(entityType);
        }

        foreach (var entityType in deletionTypes
            .Where(entityType => entityType != companyType)
            .OrderBy(entityType => entityType.Name, StringComparer.Ordinal))
            Visit(entityType);
        Visit(companyType);

        return ordered;
    }

    private static string BuildCompanyScope(
        IEntityType entityType,
        string alias,
        IEntityType companyType,
        IReadOnlySet<IEntityType> deletionTypes,
        HashSet<IEntityType> path,
        int nextAlias)
    {
        if (entityType == companyType)
        {
            var tenantId = entityType.FindProperty(nameof(TenantOwnedEntity.TenantId))
                ?? throw new InvalidOperationException("The company entity has no tenant identifier.");
            var id = entityType.FindProperty(nameof(Company.Id))
                ?? throw new InvalidOperationException("The company entity has no identifier.");
            return $"{Column(alias, entityType, tenantId)} = @tenantId AND " +
                $"{Column(alias, entityType, id)} = @companyId";
        }

        var entityTenantId = entityType.FindProperty(nameof(TenantOwnedEntity.TenantId));
        var entityCompanyId = entityType.FindProperty("CompanyId");
        if (entityTenantId is not null && entityCompanyId is not null)
        {
            return $"{Column(alias, entityType, entityTenantId)} = @tenantId AND " +
                $"{Column(alias, entityType, entityCompanyId)} = @companyId";
        }

        if (!path.Add(entityType))
            return "FALSE";

        var predicates = new List<string>();
        foreach (var foreignKey in entityType.GetForeignKeys())
        {
            if (!deletionTypes.Contains(foreignKey.PrincipalEntityType) ||
                foreignKey.PrincipalEntityType == entityType)
                continue;

            var principalAlias = $"d{nextAlias++}";
            var comparisons = foreignKey.Properties
                .Zip(foreignKey.PrincipalKey.Properties)
                .Select(pair =>
                    $"{Column(alias, entityType, pair.First)} = " +
                    $"{Column(principalAlias, foreignKey.PrincipalEntityType, pair.Second)}")
                .ToArray();
            if (comparisons.Length == 0)
                continue;

            var principalScope = BuildCompanyScope(
                foreignKey.PrincipalEntityType,
                principalAlias,
                companyType,
                deletionTypes,
                path,
                nextAlias);
            predicates.Add(
                $"EXISTS (SELECT 1 FROM {TableName(foreignKey.PrincipalEntityType)} AS {Quote(principalAlias)} " +
                $"WHERE {string.Join(" AND ", comparisons)} AND ({principalScope}))");
        }

        path.Remove(entityType);
        return predicates.Count == 0 ? "FALSE" : $"({string.Join(" OR ", predicates)})";
    }

    private static string TableName(IEntityType entityType)
    {
        var tableName = entityType.GetTableName()
            ?? throw new InvalidOperationException($"Entity {entityType.Name} has no table.");
        var schema = entityType.GetSchema();
        return schema is null
            ? Quote(tableName)
            : $"{Quote(schema)}.{Quote(tableName)}";
    }

    private static string Column(string alias, IEntityType entityType, IProperty property)
    {
        var tableName = entityType.GetTableName()
            ?? throw new InvalidOperationException($"Entity {entityType.Name} has no table.");
        var storeObject = StoreObjectIdentifier.Table(tableName, entityType.GetSchema());
        var columnName = property.GetColumnName(storeObject)
            ?? throw new InvalidOperationException(
                $"Property {property.Name} on {entityType.Name} has no column mapping.");
        return $"{Quote(alias)}.{Quote(columnName)}";
    }

    private static string Quote(string identifier) =>
        $"\"{identifier.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
}
