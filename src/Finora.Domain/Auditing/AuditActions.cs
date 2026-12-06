using Finora.Domain.Notifications;

namespace Finora.Domain.Auditing;

public sealed record AuditActionDefinition(string Action, string Category, string Name);

public static class AuditActions
{
    public static IReadOnlyList<AuditActionDefinition> All { get; } =
    [
        new("Created", "General", "Created"),
        new("Updated", "General", "Updated"),
        new("Deleted", "General", "Deleted"),
        new("Posted", "General", "Posted"),
        new("StatusChanged", "Accounting", "Status changed"),
        new("LogoUpdated", "Company", "Logo updated"),
        new("CompanyDeleted", "Company", "Company deleted"),
        new("ProfileUpdated", "Security", "Profile updated"),
        new("AuthenticationSucceeded", "Security", "Signed in"),
        new("AuthenticationFailed", "Security", "Sign-in failed"),
        new("PasswordReset", "Security", "Password reset"),
        new("PasswordChanged", "Security", "Password changed"),
        new("DataExported", "Administration", "Data exported"),
        new("WorkspaceBackupExported", "Administration", "Workspace backup exported"),
        new("WorkspaceRestored", "Administration", "Workspace restored"),
        .. NotificationEvents.All.Select(item =>
            new AuditActionDefinition(item.EventType, item.Category, item.Name))
    ];

    public static AuditActionDefinition? Find(string action) =>
        All.FirstOrDefault(item => item.Action == action);
}
