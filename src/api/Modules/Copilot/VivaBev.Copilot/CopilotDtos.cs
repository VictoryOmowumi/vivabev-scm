namespace VivaBev.Copilot;

/// <summary>One turn of the conversation as the browser keeps it: who said it and what they said.</summary>
public sealed record ChatTurn(string Role, string Content);

/// <summary>The conversation so far, ending with the user's new question.</summary>
public sealed record AskRequest(IReadOnlyList<ChatTurn> Messages);

/// <summary>A lookup Copilot made while answering, described for the person.</summary>
public sealed record CopilotStep(string Tool, string Description);

/// <param name="Provider">The provider that answered.</param>
/// <param name="FellBackFrom">Providers that failed first, with a short reason ("Gemini: rate limited").</param>
public sealed record AskReply(string Content, IReadOnlyList<CopilotStep> Steps, string Provider, IReadOnlyList<string> FellBackFrom);

/// <param name="Providers">The configured providers in the order they're tried (names only).</param>
public sealed record CopilotStatusDto(bool Configured, IReadOnlyList<string> Providers);

// ---- conversations (kept on the server, per person) ----

/// <summary>A new question. Leave ConversationId out to start a new conversation.</summary>
public sealed record AskQuestionRequest(Guid? ConversationId, string Question);

public sealed record AskQuestionReply(Guid ConversationId, string Title, AskReply Reply);

public sealed record ConversationSummaryDto(Guid Id, string Title, DateTime StartedAt, DateTime LastMessageAt, int Questions);

/// <param name="Role">user or assistant</param>
public sealed record ConversationMessageDto(
    string Role, string Content, IReadOnlyList<CopilotStep> Steps, string? Provider, IReadOnlyList<string> FellBackFrom, DateTime At);

public sealed record ConversationDto(Guid Id, string Title, DateTime StartedAt, IReadOnlyList<ConversationMessageDto> Messages);

public sealed record RenameConversationRequest(string Title);
