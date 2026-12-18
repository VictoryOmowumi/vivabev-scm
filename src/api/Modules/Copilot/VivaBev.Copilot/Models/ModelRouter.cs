using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace VivaBev.Copilot.Models;

/// <summary>
/// One message in a conversation with the model, as JSON in the chat completions format. Origin is the provider
/// that wrote it (assistant messages only), because providers add their own fields: Gemini attaches thought
/// signatures to tool calls and expects them back, while Groq adds reasoning it refuses to receive. Extra fields
/// go back only to the provider that wrote them, and only if it's configured to keep them.
/// </summary>
internal sealed record ChatMessage(JsonObject Json, string? Origin = null)
{
    public static ChatMessage Instructions(string text) => new(new JsonObject { ["role"] = "system", ["content"] = text });
    public static ChatMessage User(string text) => new(new JsonObject { ["role"] = "user", ["content"] = text });
    public static ChatMessage Assistant(string text) => new(new JsonObject { ["role"] = "assistant", ["content"] = text });

    public static ChatMessage ToolResult(string toolCallId, string content) =>
        new(new JsonObject { ["role"] = "tool", ["tool_call_id"] = toolCallId, ["content"] = content });

    /// <summary>The message as a given provider should receive it.</summary>
    public JsonObject For(string provider, bool preserveFields) =>
        Origin is null || (Origin == provider && preserveFields) ? (JsonObject)Json.DeepClone() : Standard(Json);

    /// <summary>Only the standard fields: role, content and tool calls (id, type, function name and arguments).</summary>
    internal static JsonObject Standard(JsonObject message)
    {
        var clean = new JsonObject { ["role"] = message["role"]?.DeepClone() };
        if (message["content"] is JsonValue content)
            clean["content"] = content.DeepClone();
        if (message["tool_calls"] is JsonArray calls)
        {
            var standard = new JsonArray();
            foreach (var call in calls.OfType<JsonObject>())
                standard.Add(new JsonObject
                {
                    ["id"] = call["id"]?.DeepClone(),
                    ["type"] = "function",
                    ["function"] = new JsonObject
                    {
                        ["name"] = call["function"]?["name"]?.DeepClone(),
                        ["arguments"] = call["function"]?["arguments"]?.DeepClone() ?? "{}",
                    },
                });
            clean["tool_calls"] = standard;
            clean["content"] ??= "";
        }
        return clean;
    }
}

/// <summary>A model's reply, and which provider gave it.</summary>
internal sealed record ModelReply(JsonObject Message, int ProviderIndex, string Provider);

/// <summary>Every configured provider failed.</summary>
internal sealed class AllProvidersFailedException(IReadOnlyList<ModelProviderException> failures)
    : Exception("No model provider answered: " + string.Join("; ", failures.Select(f => f.Message)))
{
    public IReadOnlyList<ModelProviderException> Failures { get; } = failures;
}

/// <summary>
/// Sends a conversation to the first provider that answers. Providers are tried in configured order, starting
/// from the one that last answered in this question (so a conversation doesn't hop back to a provider that just
/// failed). Any failure moves on to the next.
/// </summary>
internal sealed class ModelRouter(ChatModelClient client, IOptions<CopilotOptions> options, ILogger<ModelRouter> log)
{
    public IReadOnlyList<ModelProviderOptions> Providers { get; } =
        options.Value.Providers.Where(p => p.IsConfigured).ToList();

    public async Task<ModelReply> CompleteAsync(IReadOnlyList<ChatMessage> messages, JsonArray? tools, int startAt,
        List<ModelProviderException> failures, CancellationToken ct)
    {
        for (var i = startAt; i < Providers.Count; i++)
        {
            var provider = Providers[i];
            var body = new JsonObject
            {
                ["model"] = provider.Model,
                ["messages"] = new JsonArray(messages.Select(m => (JsonNode)m.For(provider.Name, provider.PreserveMessageFields)).ToArray()),
                ["temperature"] = 0.2,
            };
            if (tools is { Count: > 0 })
            {
                body["tools"] = tools.DeepClone();
                body["tool_choice"] = "auto";
            }
            if (!string.IsNullOrWhiteSpace(provider.ReasoningEffort))
                body["reasoning_effort"] = provider.ReasoningEffort;

            try
            {
                var response = await client.CompleteAsync(provider, body, ct);
                var message = response["choices"]?[0]?["message"] as JsonObject
                    ?? throw new ModelProviderException(provider.Name, "no message in the response");
                return new ModelReply(message, i, provider.Name);
            }
            catch (ModelProviderException e)
            {
                log.LogWarning("Copilot provider {Provider} failed ({Reason}); trying the next one", provider.Name, e.Reason);
                failures.Add(e);
            }
        }

        throw new AllProvidersFailedException(failures);
    }
}
