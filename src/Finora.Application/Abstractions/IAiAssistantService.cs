using Finora.Application.Assistant;

namespace Finora.Application.Abstractions;

public interface IAiAssistantService
{
    bool IsAvailable { get; }

    Task<bool> HasCompanyAccessAsync(long tenantId, long companyId, CancellationToken cancellationToken);

    Task<AssistantChatResponse> ReplyAsync(
        long tenantId,
        long companyId,
        IReadOnlyList<AssistantMessage> messages,
        CancellationToken cancellationToken);
}
