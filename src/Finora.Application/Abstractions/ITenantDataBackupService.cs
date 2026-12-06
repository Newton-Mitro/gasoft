namespace Finora.Application.Abstractions;

public sealed record TenantDataBackup(byte[] Content, string FileName);

public sealed record TenantDataRestoreResult(
    long TenantId,
    string TenantName,
    string WorkspaceSlug,
    long CompanyId,
    string AccessToken);

public sealed class TenantDataBackupValidationException(string message) : Exception(message);

public interface ITenantDataBackupService
{
    Task<TenantDataBackup?> ExportAsync(CancellationToken cancellationToken);

    Task<TenantDataRestoreResult> RestoreAsCopyAsync(
        Stream backup,
        string tenantName,
        CancellationToken cancellationToken);
}
