using System.Collections;
using System.IO.Compression;
using System.Linq.Expressions;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Finora.Application.Abstractions;
using Finora.Application.Licensing;
using Finora.Domain.Entities;
using Finora.Infrastructure.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Finora.Infrastructure.Persistence;

public sealed class TenantDataBackupService(
    AppDbContext db,
    ICurrentTenant currentTenant,
    ITokenService tokenService) : ITenantDataBackupService
{
    private const int FormatVersion = 1;
    private const long MaximumArchiveBytes = 50 * 1024 * 1024;
    private const long MaximumUncompressedBytes = 100 * 1024 * 1024;
    private const int MaximumRecords = 100_000;
    private const string ExportType = "Finora workspace backup";

    private static readonly HashSet<Type> ExcludedEntityTypes =
    [
        typeof(AppNotification),
        typeof(CompanyUser),
        typeof(NotificationEmailOutbox),
        typeof(NotificationPreference),
        typeof(TenantEmailConfiguration),
    ];

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public async Task<TenantDataBackup?> ExportAsync(CancellationToken cancellationToken)
    {
        if (currentTenant.TenantId is not long tenantId)
            return null;

        var tenant = await db.Tenants
            .IgnoreQueryFilters()
            .AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == tenantId, cancellationToken);
        if (tenant is null)
            return null;

        var entityTypes = GetBackupEntityTypes();
        var exportedTables = new List<ExportedTable>(entityTypes.Count);
        var totalRecords = 0;
        await using var archiveStream = new MemoryStream();
        using (var archive = new ZipArchive(archiveStream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var entityType in entityTypes)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var rows = await LoadRowsAsync(entityType.ClrType, tenantId, cancellationToken);
                totalRecords += rows.Count;
                if (totalRecords > MaximumRecords)
                    throw new TenantDataBackupValidationException("The workspace has too many records to back up.");

                var tableName = entityType.GetTableName()!;
                WriteEntityFile(archive, tableName, entityType, rows);
                exportedTables.Add(new ExportedTable(tableName, rows.Count));
            }

            var manifestEntry = archive.CreateEntry("manifest.json", CompressionLevel.Optimal);
            await using var manifestStream = manifestEntry.Open();
            await JsonSerializer.SerializeAsync(
                manifestStream,
                new
                {
                    formatVersion = FormatVersion,
                    exportType = ExportType,
                    generatedAtUtc = DateTimeOffset.UtcNow,
                    tenant = new { tenant.Id, tenant.Name },
                    excludes = new[]
                    {
                        "Authentication credentials and workspace/company memberships",
                        "Notification history and email delivery configuration",
                        "Audit history",
                        "Uploaded files such as company logos and expense receipts",
                    },
                    dataFiles = exportedTables.Select(table => new
                    {
                        file = $"data/{table.Name}.json",
                        table.RecordCount,
                    }),
                },
                JsonOptions,
                cancellationToken);
        }

        if (archiveStream.Length > MaximumArchiveBytes)
            throw new TenantDataBackupValidationException("Workspace backup files must be 50 MB or smaller.");

        return new TenantDataBackup(
            archiveStream.ToArray(),
            $"workspace-backup-{tenant.Slug}-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}.zip");
    }

    public async Task<TenantDataRestoreResult> RestoreAsCopyAsync(
        Stream backup,
        string tenantName,
        CancellationToken cancellationToken)
    {
        if (currentTenant.TenantId is not long sourceTenantId ||
            currentTenant.UserId is not long userId)
        {
            throw new TenantDataBackupValidationException("An active workspace and user are required.");
        }

        tenantName = tenantName.Trim();
        if (tenantName.Length is 0 or > 200)
        {
            throw new TenantDataBackupValidationException(
                "Enter a workspace name no longer than 200 characters.");
        }

        var tables = await ReadArchiveAsync(backup, cancellationToken);
        var trialPlan = await db.LicensePlans.AsNoTracking()
            .SingleOrDefaultAsync(plan => plan.Code == "TRIAL" && plan.IsAvailable, cancellationToken)
            ?? throw new InvalidOperationException(
                "The Trial license plan is missing or unavailable. Apply the licensing migration or contact support.");
        if (trialPlan.MaxActiveMembers is < 1 || trialPlan.TrialDays is <= 0)
            throw new InvalidOperationException(
                "The Trial license plan must allow at least one member and have a positive term.");
        var companyCount = tables
            .Where(table => table.EntityType.ClrType == typeof(Company))
            .Sum(table => table.Rows.Count);
        if (trialPlan.MaxCompanies is int companyLimit && companyCount > companyLimit)
        {
            db.AuditLogs.Add(new AuditLog
            {
                TenantId = sourceTenantId,
                ActorUserId = userId,
                Action = "LicenseLimitDenied",
                EntityType = nameof(TenantLicense),
                EntityId = sourceTenantId.ToString(),
                DetailsJson = JsonSerializer.Serialize(new
                {
                    resource = "companies",
                    current = companyCount,
                    limit = companyLimit,
                    operation = "workspace-restore"
                }),
                CreatedAt = DateTimeOffset.UtcNow
            });
            await db.SaveChangesAsync(cancellationToken);
            throw new LicenseLimitExceededException("companies", companyCount, companyLimit);
        }

        var sourceTenant = await db.Tenants
            .IgnoreQueryFilters()
            .AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == sourceTenantId, cancellationToken);
        if (sourceTenant is null)
            throw new TenantDataBackupValidationException("The active workspace could not be found.");

        var user = await db.Users
            .AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == userId, cancellationToken);
        if (user?.Email is null)
            throw new TenantDataBackupValidationException("The signed-in user could not be found.");

        var workspace = new Tenant
        {
            Name = tenantName,
            Slug = CreateWorkspaceSlug(tenantName),
        };
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        db.Tenants.Add(workspace);
        await db.SaveChangesAsync(cancellationToken);
        db.ChangeTracker.Clear();
        var trialStartedAt = DateTimeOffset.UtcNow;
        db.TenantLicenses.Add(new TenantLicense
        {
            TenantId = workspace.Id,
            PlanCode = "TRIAL",
            Status = "Trial",
            StartsAt = trialStartedAt,
            ExpiresAt = trialStartedAt.AddDays(trialPlan.TrialDays ?? 14),
            TrialStartedAt = trialStartedAt,
            BillingTerm = "Trial",
            UpdatedAt = trialStartedAt,
            Version = 1
        });
        await db.SaveChangesAsync(cancellationToken);
        db.ChangeTracker.Clear();

        var typeOrder = GetImportOrder(tables.Select(table => table.EntityType).ToArray());
        var keyMap = new Dictionary<KeyMappingKey, object?[]>();
        var pendingReferences = new List<PendingReference>();
        var includedTypes = tables.Select(table => table.EntityType).ToHashSet();

        using (db.SuppressSaveChangesHooks())
        {
            foreach (var entityType in typeOrder)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var table = tables.SingleOrDefault(item => item.EntityType == entityType);
                if (table is null || table.Rows.Count == 0)
                    continue;

                var records = table.Rows
                    .Select(row => CreateImportRecord(entityType, row))
                    .ToArray();
                foreach (var record in records)
                {
                    PrepareImportRecord(
                        record,
                        workspace.Id,
                        includedTypes,
                        keyMap,
                        pendingReferences);
                }

                db.AddRange(records.Select(record => record.Entity));
                await db.SaveChangesAsync(cancellationToken);

                foreach (var record in records)
                    AddKeyMappings(record, keyMap);

                db.ChangeTracker.Clear();
            }

            await ResolvePendingReferencesAsync(pendingReferences, keyMap, cancellationToken);
        }

        var companyId = await db.Companies
            .IgnoreQueryFilters()
            .Where(company => company.TenantId == workspace.Id)
            .OrderBy(company => company.Id)
            .Select(company => (long?)company.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (companyId is null)
            throw new TenantDataBackupValidationException("The backup must contain at least one company.");

        db.TenantUsers.Add(new TenantUser
        {
            TenantId = workspace.Id,
            UserId = userId,
            IsActive = true,
            Role = "Owner",
        });
        db.AuditLogs.Add(new AuditLog
        {
            TenantId = sourceTenantId,
            ActorUserId = userId,
            Action = "WorkspaceRestored",
            EntityType = nameof(Tenant),
            EntityId = workspace.Id.ToString(),
            DetailsJson = JsonSerializer.Serialize(new
            {
                sourceWorkspace = sourceTenant.Name,
                restoredWorkspace = workspace.Name,
            }),
            CreatedAt = DateTimeOffset.UtcNow,
        });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        var accessToken = tokenService.CreateToken(userId, user.Email, workspace.Id, "Owner");
        return new TenantDataRestoreResult(
            workspace.Id,
            workspace.Name,
            workspace.Slug,
            companyId.Value,
            accessToken);
    }

    private async Task<List<ImportedTable>> ReadArchiveAsync(
        Stream backup,
        CancellationToken cancellationToken)
    {
        if (backup.CanSeek && backup.Length > MaximumArchiveBytes)
            throw new TenantDataBackupValidationException("Backup files must be 50 MB or smaller.");

        try
        {
            using var archive = new ZipArchive(backup, ZipArchiveMode.Read, leaveOpen: true);
            var entries = archive.Entries.ToDictionary(entry => entry.FullName, StringComparer.Ordinal);
            if (!entries.TryGetValue("manifest.json", out var manifestEntry))
                throw new TenantDataBackupValidationException("The ZIP file has no backup manifest.");

            await using var manifestStream = manifestEntry.Open();
            var manifest = await JsonSerializer.DeserializeAsync<BackupManifest>(
                manifestStream,
                JsonOptions,
                cancellationToken);
            if (manifest is null ||
                manifest.FormatVersion != FormatVersion ||
                manifest.ExportType != ExportType ||
                manifest.Tenant is null ||
                manifest.Tenant.Id <= 0 ||
                manifest.DataFiles is null)
            {
                throw new TenantDataBackupValidationException(
                    "This is not a supported Finora workspace backup.");
            }

            var entityTypes = GetBackupEntityTypes()
                .ToDictionary(entity => entity.GetTableName()!, StringComparer.Ordinal);
            var dataFiles = new Dictionary<string, BackupDataFile>(StringComparer.Ordinal);
            if (manifest.DataFiles.Count != entityTypes.Count)
            {
                throw new TenantDataBackupValidationException(
                    "The backup is incomplete or was created by an incompatible Finora version.");
            }

            foreach (var dataFile in manifest.DataFiles)
            {
                if (dataFile is null || string.IsNullOrWhiteSpace(dataFile.File))
                    throw new TenantDataBackupValidationException("The backup manifest is incomplete.");

                var tableName = GetTableNameFromFile(dataFile.File);
                if (!entityTypes.ContainsKey(tableName) ||
                    !dataFiles.TryAdd(tableName, dataFile) ||
                    dataFile.RecordCount is < 0 or > MaximumRecords)
                {
                    throw new TenantDataBackupValidationException(
                        "The backup manifest contains an invalid or unsupported data file.");
                }
            }

            if (entityTypes.Keys.Any(tableName => !dataFiles.ContainsKey(tableName)))
            {
                throw new TenantDataBackupValidationException(
                    "The backup is incomplete or was created by an incompatible Finora version.");
            }

            if (dataFiles.Values.Sum(file => (long)file.RecordCount) > MaximumRecords)
                throw new TenantDataBackupValidationException("The backup contains too many records.");

            var listedEntries = dataFiles.Values.Select(file => file.File)
                .Append("manifest.json")
                .ToHashSet(StringComparer.Ordinal);
            if (entries.Keys.Any(name => !listedEntries.Contains(name)) ||
                listedEntries.Any(name => !entries.ContainsKey(name)))
            {
                throw new TenantDataBackupValidationException(
                    "The ZIP contents do not match the backup manifest.");
            }

            long uncompressedBytes = 0;
            var tables = new List<ImportedTable>(dataFiles.Count);
            foreach (var (tableName, dataFile) in dataFiles)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var entry = entries[dataFile.File];
                uncompressedBytes += entry.Length;
                if (uncompressedBytes > MaximumUncompressedBytes)
                    throw new TenantDataBackupValidationException("The backup expands beyond the allowed size.");

                await using var entryStream = entry.Open();
                using var document = await JsonDocument.ParseAsync(
                    entryStream,
                    new JsonDocumentOptions { MaxDepth = 64 },
                    cancellationToken);
                if (document.RootElement.ValueKind != JsonValueKind.Array ||
                    document.RootElement.GetArrayLength() != dataFile.RecordCount)
                {
                    throw new TenantDataBackupValidationException(
                        $"The backup data for '{tableName}' is incomplete.");
                }

                var rows = document.RootElement.EnumerateArray()
                    .Select(row =>
                    {
                        if (row.ValueKind != JsonValueKind.Object ||
                            !row.TryGetProperty("tenantId", out var archivedTenantId) ||
                            !archivedTenantId.TryGetInt64(out var rowTenantId) ||
                            rowTenantId != manifest.Tenant.Id)
                        {
                            throw new TenantDataBackupValidationException(
                                "The backup contains records outside its declared workspace.");
                        }

                        return row.Clone();
                    })
                    .ToList();
                tables.Add(new ImportedTable(entityTypes[tableName], rows));
            }

            if (!tables.Any(table =>
                    table.EntityType.ClrType == typeof(Company) &&
                    table.Rows.Count > 0))
            {
                throw new TenantDataBackupValidationException(
                    "The backup must contain at least one company.");
            }

            return tables;
        }
        catch (TenantDataBackupValidationException)
        {
            throw;
        }
        catch (Exception exception) when (exception is InvalidDataException or JsonException or ArgumentException)
        {
            throw new TenantDataBackupValidationException(
                "The selected file is not a valid Finora workspace backup.");
        }
    }

    private static string GetTableNameFromFile(string fileName)
    {
        if (!fileName.StartsWith("data/", StringComparison.Ordinal) ||
            !fileName.EndsWith(".json", StringComparison.Ordinal) ||
            fileName.Contains("..", StringComparison.Ordinal) ||
            fileName.Contains('\\'))
        {
            throw new TenantDataBackupValidationException(
                "The backup manifest contains an invalid data file path.");
        }

        return fileName["data/".Length..^".json".Length];
    }

    private List<IEntityType> GetBackupEntityTypes() =>
        db.Model.GetEntityTypes()
            .Where(entity =>
                entity.ClrType.IsClass &&
                !entity.ClrType.IsAbstract &&
                typeof(TenantOwnedEntity).IsAssignableFrom(entity.ClrType) &&
                !ExcludedEntityTypes.Contains(entity.ClrType) &&
                entity.GetTableName() is not null)
            .OrderBy(entity => entity.GetTableName(), StringComparer.Ordinal)
            .ToList();

    private async Task<List<object>> LoadRowsAsync(
        Type entityType,
        long tenantId,
        CancellationToken cancellationToken)
    {
        var setMethod = typeof(DbContext)
            .GetMethod(nameof(DbContext.Set), Type.EmptyTypes)!
            .MakeGenericMethod(entityType);
        IQueryable query = (IQueryable)setMethod.Invoke(db, null)!;
        var ignoreFilters = typeof(EntityFrameworkQueryableExtensions)
            .GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(method =>
                method.Name == nameof(EntityFrameworkQueryableExtensions.IgnoreQueryFilters) &&
                method.IsGenericMethodDefinition &&
                method.GetParameters().Length == 1)
            .MakeGenericMethod(entityType);
        query = (IQueryable)ignoreFilters.Invoke(null, [query])!;

        var parameter = Expression.Parameter(entityType, "row");
        var tenantProperty = entityType.GetProperty(nameof(TenantOwnedEntity.TenantId))!;
        var tenantMatch = Expression.Equal(
            Expression.Property(parameter, tenantProperty),
            Expression.Constant(tenantId));
        var filter = Expression.Lambda(tenantMatch, parameter);
        var where = Expression.Call(
            typeof(Queryable),
            nameof(Queryable.Where),
            [entityType],
            query.Expression,
            Expression.Quote(filter));
        query = query.Provider.CreateQuery(where);
        var take = Expression.Call(
            typeof(Queryable),
            nameof(Queryable.Take),
            [entityType],
            query.Expression,
            Expression.Constant(MaximumRecords + 1));
        query = query.Provider.CreateQuery(take);

        var method = typeof(TenantDataBackupService)
            .GetMethod(nameof(ReadRowsAsync), BindingFlags.Static | BindingFlags.NonPublic)!
            .MakeGenericMethod(entityType);
        var task = (Task)method.Invoke(null, [query, cancellationToken])!;
        await task;
        return ((IEnumerable)task.GetType().GetProperty("Result")!.GetValue(task)!)
            .Cast<object>()
            .ToList();
    }

    private static async Task<List<TEntity>> ReadRowsAsync<TEntity>(
        IQueryable query,
        CancellationToken cancellationToken) where TEntity : class =>
        await EntityFrameworkQueryableExtensions.ToListAsync(
            ((IQueryable<TEntity>)query).AsNoTracking(),
            cancellationToken);

    private void WriteEntityFile(
        ZipArchive archive,
        string tableName,
        IEntityType entityType,
        IReadOnlyList<object> rows)
    {
        var entry = archive.CreateEntry($"data/{tableName}.json", CompressionLevel.Optimal);
        using var entryStream = entry.Open();
        using var writer = new Utf8JsonWriter(entryStream);
        writer.WriteStartArray();
        var properties = entityType.GetProperties().ToArray();

        foreach (var row in rows)
        {
            writer.WriteStartObject();
            foreach (var property in properties)
            {
                writer.WritePropertyName(JsonOptions.PropertyNamingPolicy!.ConvertName(property.Name));
                var value = property.PropertyInfo?.GetValue(row) ??
                    db.Entry(row).Property(property.Name).CurrentValue;
                JsonSerializer.Serialize(writer, value, property.ClrType, JsonOptions);
            }

            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    private ImportedRecord CreateImportRecord(IEntityType entityType, JsonElement row)
    {
        try
        {
            var entity = JsonSerializer.Deserialize(row.GetRawText(), entityType.ClrType, JsonOptions)
                ?? throw new TenantDataBackupValidationException("A backup record could not be read.");
            var values = entityType.GetProperties().ToDictionary(
                property => property.Name,
                property => ReadArchivedValue(row, property, entity),
                StringComparer.Ordinal);
            return new ImportedRecord(entityType, entity, values);
        }
        catch (JsonException)
        {
            throw new TenantDataBackupValidationException("A backup record contains invalid data.");
        }
    }

    private static object? ReadArchivedValue(JsonElement row, IProperty property, object entity)
    {
        var jsonName = JsonOptions.PropertyNamingPolicy!.ConvertName(property.Name);
        if (!row.TryGetProperty(jsonName, out var value))
            return property.PropertyInfo?.GetValue(entity);
        if (value.ValueKind == JsonValueKind.Null)
            return null;
        return JsonSerializer.Deserialize(value.GetRawText(), property.ClrType, JsonOptions);
    }

    private void PrepareImportRecord(
        ImportedRecord record,
        long newTenantId,
        IReadOnlySet<IEntityType> includedTypes,
        IReadOnlyDictionary<KeyMappingKey, object?[]> keyMap,
        ICollection<PendingReference> pendingReferences)
    {
        var tenantProperty = record.EntityType.FindProperty(nameof(TenantOwnedEntity.TenantId))!;
        SetPropertyValue(record.Entity, tenantProperty, newTenantId);

        foreach (var property in record.EntityType.FindPrimaryKey()!.Properties
                     .Where(property => property.ValueGenerated != ValueGenerated.Never))
        {
            SetPropertyValue(record.Entity, property, GetDefaultValue(property.ClrType));
        }

        foreach (var mediaPropertyName in new[] { "LogoUrl", "ReceiptFileName" })
        {
            if (record.EntityType.FindProperty(mediaPropertyName) is { } mediaProperty)
                SetPropertyValue(record.Entity, mediaProperty, null);
        }

        foreach (var foreignKey in record.EntityType.GetForeignKeys())
        {
            if (!includedTypes.Contains(foreignKey.PrincipalEntityType) ||
                !typeof(TenantOwnedEntity).IsAssignableFrom(foreignKey.PrincipalEntityType.ClrType))
            {
                continue;
            }

            if (foreignKey.Properties.Any(property =>
                    property.IsNullable &&
                    record.SourceValues[property.Name] is null))
                continue;

            var sourceSignature = CreateKeySignature(
                foreignKey.PrincipalKey.Properties,
                foreignKey.Properties.Select(property => record.SourceValues[property.Name]).ToArray());
            var mappingKey = CreateMappingKey(foreignKey.PrincipalKey, sourceSignature);
            if (keyMap.TryGetValue(mappingKey, out var targetValues))
            {
                SetForeignKeyValues(record.Entity, foreignKey, targetValues);
                continue;
            }

            if (foreignKey.IsRequired)
            {
                throw new TenantDataBackupValidationException(
                    $"A required relationship in '{record.EntityType.GetTableName()}' could not be restored.");
            }

            var nullableProperties = foreignKey.Properties
                .Where(property => property.IsNullable)
                .ToArray();
            if (nullableProperties.Length == 0)
            {
                throw new TenantDataBackupValidationException(
                    $"A relationship in '{record.EntityType.GetTableName()}' could not be restored.");
            }

            foreach (var property in nullableProperties)
                SetPropertyValue(record.Entity, property, null);
            pendingReferences.Add(new PendingReference(record, foreignKey, sourceSignature));
        }
    }

    private void SetForeignKeyValues(object entity, IForeignKey foreignKey, object?[] values)
    {
        for (var index = 0; index < foreignKey.Properties.Count; index++)
            SetPropertyValue(entity, foreignKey.Properties[index], values[index]);
    }

    private void AddKeyMappings(
        ImportedRecord record,
        IDictionary<KeyMappingKey, object?[]> keyMap)
    {
        foreach (var key in record.EntityType.GetKeys())
        {
            var sourceSignature = CreateKeySignature(key.Properties, record.SourceValues);
            var targetValues = key.Properties
                .Select(property => GetPropertyValue(record.Entity, property))
                .ToArray();
            keyMap[CreateMappingKey(key, sourceSignature)] = targetValues;
        }
    }

    private async Task ResolvePendingReferencesAsync(
        IReadOnlyCollection<PendingReference> pendingReferences,
        IReadOnlyDictionary<KeyMappingKey, object?[]> keyMap,
        CancellationToken cancellationToken)
    {
        foreach (var pending in pendingReferences)
        {
            var mappingKey = CreateMappingKey(
                pending.ForeignKey.PrincipalKey,
                pending.SourceSignature);
            if (!keyMap.TryGetValue(mappingKey, out var targetValues))
            {
                throw new TenantDataBackupValidationException(
                    $"A relationship in '{pending.Record.EntityType.GetTableName()}' points to missing backup data.");
            }
        }

        if (pendingReferences.Count == 0)
            return;

        var attachedEntities = new HashSet<object>();
        foreach (var pending in pendingReferences)
        {
            var mappingKey = CreateMappingKey(
                pending.ForeignKey.PrincipalKey,
                pending.SourceSignature);
            var targetValues = keyMap[mappingKey];
            if (attachedEntities.Add(pending.Record.Entity))
                db.Attach(pending.Record.Entity);

            for (var index = 0; index < pending.ForeignKey.Properties.Count; index++)
            {
                var property = pending.ForeignKey.Properties[index];
                var entry = db.Entry(pending.Record.Entity).Property(property.Name);
                if (!Equals(entry.CurrentValue, targetValues[index]))
                    entry.CurrentValue = targetValues[index];
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        db.ChangeTracker.Clear();
    }

    private static List<IEntityType> GetImportOrder(IReadOnlyCollection<IEntityType> entityTypes)
    {
        var includedTypes = entityTypes.ToHashSet();
        var dependencies = entityTypes.ToDictionary(
            entityType => entityType,
            _ => new HashSet<IEntityType>());
        foreach (var entityType in entityTypes)
        {
            foreach (var foreignKey in entityType.GetForeignKeys())
            {
                if (foreignKey.IsRequired &&
                    foreignKey.PrincipalEntityType != entityType &&
                    includedTypes.Contains(foreignKey.PrincipalEntityType))
                {
                    dependencies[entityType].Add(foreignKey.PrincipalEntityType);
                }
            }
        }

        var ordered = new List<IEntityType>(entityTypes.Count);
        var completed = new HashSet<IEntityType>();
        while (ordered.Count < entityTypes.Count)
        {
            var ready = entityTypes
                .Where(entityType =>
                    !completed.Contains(entityType) &&
                    dependencies[entityType].All(completed.Contains))
                .OrderBy(entityType => entityType.GetTableName(), StringComparer.Ordinal)
                .ToArray();
            if (ready.Length == 0)
            {
                throw new TenantDataBackupValidationException(
                    "The backup contains circular required relationships that cannot be restored.");
            }

            foreach (var entityType in ready)
            {
                completed.Add(entityType);
                ordered.Add(entityType);
            }
        }

        return ordered;
    }

    private static string CreateKeySignature(
        IReadOnlyList<IProperty> properties,
        IReadOnlyDictionary<string, object?> values) =>
        CreateKeySignature(properties, properties.Select(property => values[property.Name]).ToArray());

    private static string CreateKeySignature(
        IReadOnlyList<IProperty> properties,
        IReadOnlyList<object?> values) =>
        string.Concat(properties.Select((property, index) =>
        {
            var json = JsonSerializer.Serialize(values[index], property.ClrType, JsonOptions);
            return $"{property.Name.Length}:{property.Name}{json.Length}:{json}";
        }));

    private static KeyMappingKey CreateMappingKey(IKey key, string sourceSignature) =>
        new(
            key.DeclaringEntityType.ClrType,
            string.Join("|", key.Properties.Select(property => property.Name)),
            sourceSignature);

    private object? GetPropertyValue(object entity, IProperty property) =>
        property.PropertyInfo is not null
            ? property.PropertyInfo.GetValue(entity)
            : db.Entry(entity).Property(property.Name).CurrentValue;

    private void SetPropertyValue(object entity, IProperty property, object? value)
    {
        if (property.PropertyInfo?.SetMethod is not null)
            property.PropertyInfo.SetValue(entity, value);
        else
            db.Entry(entity).Property(property.Name).CurrentValue = value;
    }

    private static object? GetDefaultValue(Type type) =>
        type.IsValueType ? Activator.CreateInstance(type) : null;

    private static string CreateWorkspaceSlug(string name)
    {
        var baseSlug = new string(name
            .ToLowerInvariant()
            .Select(character => char.IsAsciiLetterOrDigit(character) ? character : '-')
            .ToArray());
        while (baseSlug.Contains("--", StringComparison.Ordinal))
            baseSlug = baseSlug.Replace("--", "-", StringComparison.Ordinal);
        baseSlug = baseSlug.Trim('-');
        if (baseSlug.Length > 75)
            baseSlug = baseSlug[..75].TrimEnd('-');
        if (baseSlug.Length == 0)
            baseSlug = "restored-workspace";
        return $"{baseSlug}-{Guid.NewGuid():N}"[..Math.Min(baseSlug.Length + 13, 100)];
    }

    private sealed class BackupManifest
    {
        public int FormatVersion { get; set; }
        public string? ExportType { get; set; }
        public BackupTenant? Tenant { get; set; }
        public List<BackupDataFile?>? DataFiles { get; set; }
    }

    private sealed class BackupTenant
    {
        public long Id { get; set; }
        public string? Name { get; set; }
    }

    private sealed class BackupDataFile
    {
        public string File { get; set; } = string.Empty;
        public int RecordCount { get; set; }
    }

    private sealed record ExportedTable(string Name, int RecordCount);
    private sealed record ImportedTable(IEntityType EntityType, List<JsonElement> Rows);
    private sealed record ImportedRecord(
        IEntityType EntityType,
        object Entity,
        IReadOnlyDictionary<string, object?> SourceValues);
    private sealed record KeyMappingKey(Type EntityType, string KeyProperties, string SourceSignature);
    private sealed record PendingReference(
        ImportedRecord Record,
        IForeignKey ForeignKey,
        string SourceSignature);
}
