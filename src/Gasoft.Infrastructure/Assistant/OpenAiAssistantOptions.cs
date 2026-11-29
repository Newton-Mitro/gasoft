namespace Gasoft.Infrastructure.Assistant;

public sealed class OpenAiAssistantOptions
{
    public const string SectionName = "Ai:OpenAI";

    public string ApiKey { get; set; } = string.Empty;
    public string Model { get; set; } = "gpt-4o-mini";
}
