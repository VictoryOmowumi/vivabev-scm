namespace VivaBev.Copilot;

/// <summary>
/// The "Copilot" configuration section. Providers are tried in order: the first is the main one, the rest are
/// fallbacks. API keys belong in user-secrets or environment variables, never in appsettings.json.
/// </summary>
public sealed class CopilotOptions
{
    public const string Section = "Copilot";

    public List<ModelProviderOptions> Providers { get; set; } = [];

    /// <summary>How many rounds of tool calls one question may take before Copilot must answer.</summary>
    public int MaxToolRounds { get; set; } = 6;

    /// <summary>Questions one person may ask in ten minutes; protects the free-tier quotas.</summary>
    public int QuestionsPerUserPerTenMinutes { get; set; } = 30;
}

/// <summary>Any provider with an OpenAI-compatible chat completions endpoint: Gemini, Groq, OpenRouter, Ollama...</summary>
public sealed class ModelProviderOptions
{
    public string Name { get; set; } = "";
    public string BaseUrl { get; set; } = "";   // e.g. https://api.groq.com/openai/v1/
    public string Model { get; set; } = "";
    public string? ApiKey { get; set; }
    public string? ReasoningEffort { get; set; } // sent as reasoning_effort when set (Gemini understands it)
    public int TimeoutSeconds { get; set; } = 30;

    /// <summary>
    /// Send this provider's own extra fields back to it in later rounds. Gemini needs this (its tool calls carry
    /// thought signatures it expects to see again); stricter APIs such as Groq reject fields they don't know, so
    /// by default only the standard fields go back.
    /// </summary>
    public bool PreserveMessageFields { get; set; }
    public bool Enabled { get; set; } = true;

    public bool IsConfigured =>
        Enabled && !string.IsNullOrWhiteSpace(ApiKey) && !string.IsNullOrWhiteSpace(BaseUrl) && !string.IsNullOrWhiteSpace(Model);
}
