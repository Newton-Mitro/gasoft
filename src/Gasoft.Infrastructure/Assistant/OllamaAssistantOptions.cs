namespace Gasoft.Infrastructure.Assistant;

public sealed class OllamaAssistantOptions
{
    public const string SectionName = "Ai:Ollama";

    public string BaseUrl { get; set; } = "http://localhost:11434";
    public string Model { get; set; } = "qwen2.5:3b";
}
