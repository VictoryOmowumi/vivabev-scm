using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using VivaBev.Copilot.Domain;
using VivaBev.Copilot.Infrastructure;
using VivaBev.SharedKernel.Errors;
using VivaBev.SharedKernel.Security;

namespace VivaBev.Copilot.Application;

/// <summary>
/// Keeps each person's conversations: asks Copilot with the conversation so far, and saves the question and answer
/// once it's answered. A conversation can only ever be opened by the person who started it.
/// </summary>
internal sealed class ConversationService(CopilotDbContext db, CopilotService copilot, TimeProvider clock)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private const int ListSize = 50;

    public async Task<AskQuestionReply> AskAsync(Viewer viewer, string userName, AskQuestionRequest request, CancellationToken ct)
    {
        var question = request.Question?.Trim() ?? "";
        var conversation = request.ConversationId is { } id ? await LoadAsync(viewer.UserId, id, tracked: true, ct) : null;

        var turns = conversation?.Messages.OrderBy(m => m.Sequence)
            .Select(m => new ChatTurn(m.Role == MessageRole.User ? "user" : "assistant", m.Content))
            .ToList() ?? [];
        turns.Add(new ChatTurn("user", question));

        var reply = await copilot.AskAsync(viewer, userName, new AskRequest(turns), ct);

        var now = clock.GetUtcNow().UtcDateTime;
        if (conversation is null)
        {
            conversation = new Conversation(viewer.UserId, question, now);
            db.Conversations.Add(conversation);
        }
        conversation.Record(question, reply.Content, JsonSerializer.Serialize(reply.Steps, Json), reply.Provider,
            reply.FellBackFrom.Count == 0 ? null : string.Join("; ", reply.FellBackFrom), now);
        await db.SaveChangesAsync(ct);

        return new AskQuestionReply(conversation.Id, conversation.Title, reply);
    }

    public async Task<IReadOnlyList<ConversationSummaryDto>> ListAsync(Guid userId, CancellationToken ct) =>
        await db.Conversations.AsNoTracking()
            .Where(c => c.UserId == userId)
            .OrderByDescending(c => c.LastMessageAt)
            .Take(ListSize)
            .Select(c => new ConversationSummaryDto(c.Id, c.Title, c.StartedAt, c.LastMessageAt, c.Messages.Count / 2))
            .ToListAsync(ct);

    public async Task<ConversationDto> GetAsync(Guid userId, Guid id, CancellationToken ct)
    {
        var c = await LoadAsync(userId, id, tracked: false, ct);
        return new ConversationDto(c.Id, c.Title, c.StartedAt, c.Messages.OrderBy(m => m.Sequence)
            .Select(m => new ConversationMessageDto(
                m.Role == MessageRole.User ? "user" : "assistant", m.Content, StepsOf(m.StepsJson), m.Provider,
                string.IsNullOrEmpty(m.FellBackFrom) ? [] : m.FellBackFrom.Split("; "), m.At))
            .ToList());
    }

    public async Task RenameAsync(Guid userId, Guid id, string title, CancellationToken ct)
    {
        var c = await LoadAsync(userId, id, tracked: true, ct);
        c.Rename(title);
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteAsync(Guid userId, Guid id, CancellationToken ct)
    {
        var c = await LoadAsync(userId, id, tracked: true, ct);
        db.Conversations.Remove(c);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>The conversation, if it's this person's. Anyone else's looks the same as one that doesn't exist.</summary>
    private async Task<Conversation> LoadAsync(Guid userId, Guid id, bool tracked, CancellationToken ct)
    {
        var query = db.Conversations.Include(c => c.Messages).AsQueryable();
        if (!tracked)
            query = query.AsNoTracking();
        return await query.SingleOrDefaultAsync(c => c.Id == id && c.UserId == userId, ct)
            ?? throw new NotFoundException("That conversation was not found.");
    }

    private static IReadOnlyList<CopilotStep> StepsOf(string? json)
    {
        if (string.IsNullOrEmpty(json))
            return [];
        try
        {
            return JsonSerializer.Deserialize<List<CopilotStep>>(json, Json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
