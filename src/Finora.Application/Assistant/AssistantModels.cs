namespace Finora.Application.Assistant;

public sealed record AssistantMessage(string Role, string Content);

public sealed record AssistantChatRequest(
    IReadOnlyList<AssistantMessage>? Messages,
    bool AcknowledgeProviderData = false);

public sealed record AssistantSource(
    string Title,
    string Path,
    string Period,
    IReadOnlyDictionary<string, string> QueryParams);

public sealed record AssistantChatResponse(string Content, IReadOnlyList<AssistantSource> Sources);

public sealed record AssistantStatus(bool IsAvailable);

public sealed class AssistantConfigurationException()
    : Exception("AI assistance is not configured.");

public sealed class AssistantProviderException(
    string message,
    Exception? innerException = null,
    int? providerStatusCode = null,
    string? providerErrorCode = null)
    : Exception(message, innerException)
{
    public int? ProviderStatusCode { get; } = providerStatusCode;
    public string? ProviderErrorCode { get; } = providerErrorCode;
}
