using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using VivaBev.Copilot.Application;
using VivaBev.Copilot.Models;
using VivaBev.Copilot.Tools;
using VivaBev.SharedKernel.Security;

namespace VivaBev.Copilot.Tests;

public class CopilotServiceTests
{
    private static readonly Viewer Amaka = new(Guid.NewGuid(), Guid.NewGuid(), new HashSet<string> { Permissions.Copilot.Use });

    /// <summary>Answers each request with the next queued response and keeps what was sent.</summary>
    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Queue<(HttpStatusCode Status, string Body)> _responses = new();
        public List<(Uri Url, JsonObject Body)> Sent { get; } = [];

        public FakeHandler Then(HttpStatusCode status, string body)
        {
            _responses.Enqueue((status, body));
            return this;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Sent.Add((request.RequestUri!, (JsonObject)JsonNode.Parse(await request.Content!.ReadAsStringAsync(ct))!));
            var (status, body) = _responses.Dequeue();
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    private sealed class FakeTool(string name, Func<Viewer, bool>? available = null) : CopilotTool
    {
        public List<string?> Calls { get; } = [];
        public override string Name => name;
        public override string Description => "test tool";
        public override string Covers => name;
        public override bool IsAvailableTo(Viewer viewer) => available?.Invoke(viewer) ?? true;
        public override string Describe(ToolArgs args) => $"Ran {name}";

        public override Task<object> RunAsync(Viewer viewer, ToolArgs args, CancellationToken ct)
        {
            Calls.Add(args.Text("number"));
            return Task.FromResult<object>(new { found = args.Text("number"), amount = 850000 });
        }
    }

    private static string Text(string content) =>
        new JsonObject { ["choices"] = new JsonArray(new JsonObject { ["message"] = new JsonObject { ["role"] = "assistant", ["content"] = content } }) }.ToJsonString();

    private static string ToolCall(string tool, string arguments, JsonObject? extra = null)
    {
        var call = new JsonObject
        {
            ["id"] = "call_1",
            ["type"] = "function",
            ["function"] = new JsonObject { ["name"] = tool, ["arguments"] = arguments },
        };
        if (extra is not null)
            call["extra_content"] = extra;
        var message = new JsonObject { ["role"] = "assistant", ["content"] = null, ["tool_calls"] = new JsonArray(call) };
        return new JsonObject { ["choices"] = new JsonArray(new JsonObject { ["message"] = message }) }.ToJsonString();
    }

    private static (CopilotService Service, FakeHandler Http) Build(params CopilotTool[] tools)
    {
        var options = Options.Create(new CopilotOptions
        {
            Providers =
            [
                new ModelProviderOptions { Name = "Gemini", BaseUrl = "https://gemini.test/v1beta/openai/", Model = "flash", ApiKey = "g-key", ReasoningEffort = "low", PreserveMessageFields = true },
                new ModelProviderOptions { Name = "Groq", BaseUrl = "https://groq.test/openai/v1", Model = "llama", ApiKey = "q-key" },
                new ModelProviderOptions { Name = "Unset", BaseUrl = "https://unset.test/", Model = "x" }, // no key: skipped
            ],
            MaxToolRounds = 3,
            QuestionsPerUserPerTenMinutes = 5,
        });
        var http = new FakeHandler();
        var router = new ModelRouter(new ChatModelClient(new HttpClient(http)), options, NullLogger<ModelRouter>.Instance);
        var service = new CopilotService(router, tools, new CopilotRateLimiter(options, TimeProvider.System), options,
            TimeProvider.System, NullLogger<CopilotService>.Instance);
        return (service, http);
    }

    private static AskRequest Ask(string question) => new([new ChatTurn("user", question)]);

    [Fact]
    public async Task The_main_provider_answers_when_it_can()
    {
        var (copilot, http) = Build();
        http.Then(HttpStatusCode.OK, Text("Hello Amaka."));

        var reply = await copilot.AskAsync(Amaka, "Amaka", Ask("Hi"), CancellationToken.None);

        Assert.Equal("Hello Amaka.", reply.Content);
        Assert.Equal("Gemini", reply.Provider);
        Assert.Empty(reply.FellBackFrom);
        var (url, body) = Assert.Single(http.Sent);
        Assert.Equal("https://gemini.test/v1beta/openai/chat/completions", url.ToString());
        Assert.Equal("low", body["reasoning_effort"]!.GetValue<string>());
        Assert.Equal("system", body["messages"]![0]!["role"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_rate_limited_main_provider_falls_back_to_the_next()
    {
        var (copilot, http) = Build();
        http.Then(HttpStatusCode.TooManyRequests, """{"error":{"message":"quota"}}""")
            .Then(HttpStatusCode.OK, Text("From Groq."));

        var reply = await copilot.AskAsync(Amaka, "Amaka", Ask("Hi"), CancellationToken.None);

        Assert.Equal("Groq", reply.Provider);
        Assert.Equal(new[] { "Gemini: rate limited" }, reply.FellBackFrom);
        Assert.Equal("https://groq.test/openai/v1/chat/completions", http.Sent[1].Url.ToString());
        Assert.Null(http.Sent[1].Body["reasoning_effort"]);
    }

    [Fact]
    public async Task When_every_provider_fails_it_says_so()
    {
        var (copilot, http) = Build();
        http.Then(HttpStatusCode.TooManyRequests, "{}").Then(HttpStatusCode.ServiceUnavailable, "{}");

        var e = await Assert.ThrowsAsync<AllProvidersFailedException>(() => copilot.AskAsync(Amaka, "Amaka", Ask("Hi"), CancellationToken.None));
        Assert.Equal(new[] { "rate limited", "unavailable" }, e.Failures.Select(f => f.Plain));
    }

    [Fact]
    public async Task Tool_calls_run_as_the_viewer_and_their_results_go_back_to_the_model()
    {
        var tool = new FakeTool("get_requisition");
        var (copilot, http) = Build(tool);
        http.Then(HttpStatusCode.OK, ToolCall("get_requisition", """{"number":"REQ-2027-00012"}"""))
            .Then(HttpStatusCode.OK, Text("REQ-2027-00012 is for ₦850,000."));

        var reply = await copilot.AskAsync(Amaka, "Amaka", Ask("How much is REQ-2027-00012?"), CancellationToken.None);

        Assert.Equal(new[] { "REQ-2027-00012" }, tool.Calls);
        Assert.Equal("Ran get_requisition", Assert.Single(reply.Steps).Description);
        var second = (JsonArray)http.Sent[1].Body["messages"]!;
        var result = second[^1]!.AsObject();
        Assert.Equal("tool", result["role"]!.GetValue<string>());
        Assert.Equal("call_1", result["tool_call_id"]!.GetValue<string>());
        Assert.Contains("850000", result["content"]!.GetValue<string>());
    }

    [Fact]
    public async Task Tools_the_viewer_cannot_use_are_not_offered()
    {
        var open = new FakeTool("my_approvals");
        var finance = new FakeTool("find_invoices", v => v.Has(Permissions.Finance.ViewInvoices));
        var (copilot, http) = Build(open, finance);
        http.Then(HttpStatusCode.OK, Text("ok"));

        await copilot.AskAsync(Amaka, "Amaka", Ask("Any invoices on hold?"), CancellationToken.None);

        var offered = ((JsonArray)http.Sent[0].Body["tools"]!).Select(t => t!["function"]!["name"]!.GetValue<string>());
        Assert.Equal(new[] { "my_approvals" }, offered);
    }

    [Fact]
    public async Task Provider_specific_fields_go_back_only_to_the_provider_that_wrote_them()
    {
        var (copilot, http) = Build(new FakeTool("get_requisition"));
        var signature = new JsonObject { ["google"] = new JsonObject { ["thought_signature"] = "sig" } };
        http.Then(HttpStatusCode.OK, ToolCall("get_requisition", """{"number":"REQ-1"}""", signature))
            .Then(HttpStatusCode.TooManyRequests, "{}")          // Gemini fails on the follow-up
            .Then(HttpStatusCode.OK, Text("Answered by Groq"));   // Groq gets the history without Gemini's fields

        var reply = await copilot.AskAsync(Amaka, "Amaka", Ask("REQ-1?"), CancellationToken.None);

        Assert.Equal("Groq", reply.Provider);
        // Gemini keeps its thought signature; Groq only ever gets the standard fields
        var toGemini = http.Sent[1].Body["messages"]![2]!["tool_calls"]![0]!.AsObject();
        var toGroq = http.Sent[2].Body["messages"]![2]!["tool_calls"]![0]!.AsObject();
        Assert.NotNull(toGemini["extra_content"]);
        Assert.Null(toGroq["extra_content"]);
        Assert.Equal("get_requisition", toGroq["function"]!["name"]!.GetValue<string>());
    }

    [Fact]
    public async Task After_the_tool_round_limit_the_model_must_answer_without_tools()
    {
        var (copilot, http) = Build(new FakeTool("get_requisition"));
        for (var i = 0; i < 3; i++)
            http.Then(HttpStatusCode.OK, ToolCall("get_requisition", """{"number":"REQ-1"}"""));
        http.Then(HttpStatusCode.OK, Text("Here's what I found."));

        var reply = await copilot.AskAsync(Amaka, "Amaka", Ask("Loop"), CancellationToken.None);

        Assert.Equal("Here's what I found.", reply.Content);
        Assert.Equal(4, http.Sent.Count);
        Assert.Null(http.Sent[3].Body["tools"]);
    }

    [Fact]
    public async Task Questions_are_rate_limited_per_person()
    {
        var (copilot, http) = Build();
        for (var i = 0; i < 6; i++)
            http.Then(HttpStatusCode.OK, Text("ok"));

        for (var i = 0; i < 5; i++)
            await copilot.AskAsync(Amaka, "Amaka", Ask("Hi"), CancellationToken.None);

        await Assert.ThrowsAsync<CopilotBusyException>(() => copilot.AskAsync(Amaka, "Amaka", Ask("Hi"), CancellationToken.None));
    }

    [Fact]
    public async Task The_conversation_must_end_with_a_question()
    {
        var (copilot, _) = Build();
        await Assert.ThrowsAsync<VivaBev.SharedKernel.Domain.DomainException>(() =>
            copilot.AskAsync(Amaka, "Amaka", new AskRequest([new ChatTurn("assistant", "Hi")]), CancellationToken.None));
    }

    [Fact]
    public async Task Providers_not_set_to_keep_their_fields_get_only_the_standard_ones_back()
    {
        var (copilot, http) = Build(new FakeTool("get_requisition"));
        http.Then(HttpStatusCode.TooManyRequests, "{}") // Gemini busy: Groq handles the whole question
            .Then(HttpStatusCode.OK, ToolCall("get_requisition", """{"number":"REQ-1"}""", new JsonObject { ["reasoning"] = "thinking" }))
            .Then(HttpStatusCode.OK, Text("Done"));

        await copilot.AskAsync(Amaka, "Amaka", Ask("REQ-1?"), CancellationToken.None);

        var call = http.Sent[2].Body["messages"]![2]!["tool_calls"]![0]!.AsObject();
        Assert.Null(call["extra_content"]);
        Assert.Equal("call_1", call["id"]!.GetValue<string>());
    }
}
