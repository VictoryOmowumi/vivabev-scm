using System.Text.Json;
using System.Text.Json.Nodes;
using VivaBev.SharedKernel.Security;

namespace VivaBev.Copilot.Tools;

/// <summary>
/// A read-only lookup the model can call. Tools run as the person asking: each is offered only to viewers who may
/// use it, and the module behind it filters rows by the same rules as its own screens.
/// </summary>
internal abstract class CopilotTool
{
    public abstract string Name { get; }
    public abstract string Description { get; }

    /// <summary>JSON Schema for the arguments.</summary>
    public virtual JsonObject Parameters => Schema.Object();

    /// <summary>What the people who may use it can see; a short phrase for the system prompt.</summary>
    public abstract string Covers { get; }

    public virtual bool IsAvailableTo(Viewer viewer) => true;

    /// <summary>A line for the person: what Copilot looked up.</summary>
    public abstract string Describe(ToolArgs args);

    public abstract Task<object> RunAsync(Viewer viewer, ToolArgs args, CancellationToken ct);

    public JsonObject Definition() => new()
    {
        ["type"] = "function",
        ["function"] = new JsonObject
        {
            ["name"] = Name,
            ["description"] = Description,
            ["parameters"] = Parameters,
        },
    };
}

/// <summary>Small helpers for writing JSON Schema.</summary>
internal static class Schema
{
    public static JsonObject Object(params (string Name, JsonObject Schema)[] properties)
    {
        var props = new JsonObject();
        foreach (var (name, schema) in properties)
            props[name] = schema;
        return new JsonObject { ["type"] = "object", ["properties"] = props };
    }

    public static JsonObject Required(this JsonObject schema, params string[] names)
    {
        schema["required"] = new JsonArray(names.Select(n => (JsonNode)n).ToArray());
        return schema;
    }

    public static JsonObject String(string description, params string[] allowed)
    {
        var s = new JsonObject { ["type"] = "string", ["description"] = description };
        if (allowed.Length > 0)
            s["enum"] = new JsonArray(allowed.Select(a => (JsonNode)a).ToArray());
        return s;
    }

    public static JsonObject Integer(string description) => new() { ["type"] = "integer", ["description"] = description };
}

/// <summary>The model's arguments, read forgivingly: models sometimes send numbers as strings or leave things out.</summary>
internal sealed class ToolArgs(JsonElement root)
{
    public static ToolArgs Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return new ToolArgs(default);
        using var doc = JsonDocument.Parse(json);
        return new ToolArgs(doc.RootElement.Clone());
    }

    public string? Text(string name)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(name, out var value))
            return null;
        var text = value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            _ => null,
        };
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    public int? Number(string name) => int.TryParse(Text(name), out var n) ? n : null;
}
