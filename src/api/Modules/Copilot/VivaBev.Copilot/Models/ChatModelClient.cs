using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;

namespace VivaBev.Copilot.Models;

/// <summary>A provider failed: rate limited, down, slow, a bad key or model, or an answer we couldn't read.</summary>
internal sealed class ModelProviderException(string provider, string reason, int? statusCode = null)
    : Exception($"{provider}: {reason}")
{
    public string Provider { get; } = provider;
    public string Reason { get; } = reason;
    public int? StatusCode { get; } = statusCode;

    /// <summary>A short, user-safe description of what went wrong.</summary>
    public string Plain => StatusCode switch
    {
        429 => "rate limited",
        401 or 403 => "API key refused",
        404 => "model not found",
        >= 500 => "unavailable",
        null when Reason == "timed out" => "timed out",
        _ => "error",
    };
}

/// <summary>Posts one request to an OpenAI-compatible /chat/completions endpoint.</summary>
internal sealed class ChatModelClient(HttpClient http)
{
    public async Task<JsonObject> CompleteAsync(ModelProviderOptions provider, JsonObject body, CancellationToken ct)
    {
        var url = new Uri(new Uri(provider.BaseUrl.TrimEnd('/') + "/"), "chat/completions");
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", provider.ApiKey);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(provider.TimeoutSeconds, 5)));

        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, timeout.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new ModelProviderException(provider.Name, "timed out");
        }
        catch (HttpRequestException e)
        {
            throw new ModelProviderException(provider.Name, e.Message);
        }

        using (response)
        {
            var text = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
                throw new ModelProviderException(provider.Name,
                    $"HTTP {(int)response.StatusCode}: {(text.Length > 300 ? text[..300] : text)}", (int)response.StatusCode);

            try
            {
                return JsonNode.Parse(text) as JsonObject
                    ?? throw new ModelProviderException(provider.Name, "empty response");
            }
            catch (System.Text.Json.JsonException)
            {
                throw new ModelProviderException(provider.Name, "response was not JSON");
            }
        }
    }
}
