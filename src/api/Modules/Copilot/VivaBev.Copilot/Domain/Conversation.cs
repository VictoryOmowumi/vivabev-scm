using VivaBev.SharedKernel.Domain;

namespace VivaBev.Copilot.Domain;

public enum MessageRole
{
    User,
    Assistant,
}

/// <summary>
/// One person's conversation with Copilot. It belongs to whoever started it: nobody else can open it, whatever
/// their role. Only answered questions are kept; a question that got no answer leaves no trace.
/// </summary>
public sealed class Conversation : AggregateRoot
{
    public const int TitleLength = 120;

    private readonly List<ConversationMessage> _messages = [];

    private Conversation() { }

    public Conversation(Guid userId, string firstQuestion, DateTime now)
    {
        UserId = userId;
        Title = TitleFrom(firstQuestion);
        StartedAt = now;
        LastMessageAt = now;
    }

    public Guid UserId { get; private set; }
    public string Title { get; private set; } = null!;
    public DateTime StartedAt { get; private set; }
    public DateTime LastMessageAt { get; private set; }

    public IReadOnlyCollection<ConversationMessage> Messages => _messages.AsReadOnly();

    /// <summary>A question and the answer to it.</summary>
    public void Record(string question, string answer, string stepsJson, string provider, string? fellBackFrom, DateTime now)
    {
        var next = _messages.Count == 0 ? 1 : _messages.Max(m => m.Sequence) + 1;
        _messages.Add(new ConversationMessage(Id, next, MessageRole.User, question, null, null, null, now));
        _messages.Add(new ConversationMessage(Id, next + 1, MessageRole.Assistant, answer, stepsJson, provider, fellBackFrom, now));
        LastMessageAt = now;
    }

    public void Rename(string title)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new DomainException("Give the conversation a title.");
        Title = TitleFrom(title);
    }

    /// <summary>The first line of the question, shortened to fit.</summary>
    private static string TitleFrom(string text)
    {
        var line = text.Trim().Split('\n')[0].Trim();
        return line.Length <= TitleLength ? line : line[..(TitleLength - 1)].TrimEnd() + "…";
    }
}

public sealed class ConversationMessage : Entity
{
    private ConversationMessage() { }

    internal ConversationMessage(Guid conversationId, int sequence, MessageRole role, string content, string? stepsJson,
        string? provider, string? fellBackFrom, DateTime at)
    {
        ConversationId = conversationId;
        Sequence = sequence;
        Role = role;
        Content = content;
        StepsJson = stepsJson;
        Provider = provider;
        FellBackFrom = fellBackFrom;
        At = at;
    }

    public Guid ConversationId { get; private set; }
    public int Sequence { get; private set; }
    public MessageRole Role { get; private set; }
    public string Content { get; private set; } = null!;
    public string? StepsJson { get; private set; }     // the lookups behind an answer, as JSON
    public string? Provider { get; private set; }      // which model answered
    public string? FellBackFrom { get; private set; }  // e.g. "Gemini: rate limited"
    public DateTime At { get; private set; }
}
