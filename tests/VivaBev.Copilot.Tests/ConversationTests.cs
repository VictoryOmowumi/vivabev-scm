using VivaBev.Copilot.Domain;
using VivaBev.SharedKernel.Domain;

namespace VivaBev.Copilot.Tests;

public class ConversationTests
{
    private static readonly DateTime Now = new(2026, 12, 15, 14, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void The_title_is_the_first_line_of_the_first_question_shortened_to_fit()
    {
        var c = new Conversation(Guid.NewGuid(), "  Which invoices are on hold?\nAnd why?", Now);
        Assert.Equal("Which invoices are on hold?", c.Title);

        var long_ = new Conversation(Guid.NewGuid(), new string('x', 300), Now);
        Assert.Equal(Conversation.TitleLength, long_.Title.Length);
        Assert.EndsWith("…", long_.Title);
    }

    [Fact]
    public void Each_answered_question_adds_a_question_and_an_answer_in_order()
    {
        var c = new Conversation(Guid.NewGuid(), "First", Now);
        c.Record("First", "Answer one", "[]", "Gemini", null, Now);
        c.Record("Second", "Answer two", "[]", "Groq", "Gemini: rate limited", Now.AddMinutes(3));

        Assert.Equal(new[] { 1, 2, 3, 4 }, c.Messages.Select(m => m.Sequence));
        Assert.Equal(new[] { MessageRole.User, MessageRole.Assistant, MessageRole.User, MessageRole.Assistant }, c.Messages.Select(m => m.Role));
        Assert.Equal("Gemini: rate limited", c.Messages.Last().FellBackFrom);
        Assert.Equal(Now.AddMinutes(3), c.LastMessageAt);
    }

    [Fact]
    public void A_conversation_needs_a_title()
    {
        var c = new Conversation(Guid.NewGuid(), "First", Now);
        Assert.Throws<DomainException>(() => c.Rename("  "));
        c.Rename("Laptop budget");
        Assert.Equal("Laptop budget", c.Title);
    }
}
