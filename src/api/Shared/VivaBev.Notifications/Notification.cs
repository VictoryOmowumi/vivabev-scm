using VivaBev.SharedKernel.Domain;

namespace VivaBev.Notifications;

public enum EmailStatus { NotRequired, Pending, Sent, Failed }

/// <summary>One thing one person should know. Also the outbox for its email.</summary>
public sealed class Notification : Entity
{
    public const int MaxEmailAttempts = 3;

    private Notification() { }

    internal Notification(NotificationRequest request, DateTime now)
    {
        UserId = request.UserId;
        Kind = request.Kind;
        // A notification must never be the reason a decision fails: long text is shortened, not refused
        Title = Clip(Guard.Required(request.Title, "Title", int.MaxValue), 200);
        Body = string.IsNullOrWhiteSpace(request.Body) ? null : Clip(request.Body.Trim(), 1000);
        Link = Guard.Required(request.Link, "Link", 300);
        DedupKey = request.DedupKey;
        CreatedAt = now;
        EmailStatus = request.Email ? EmailStatus.Pending : EmailStatus.NotRequired;
    }

    public Guid UserId { get; private set; }
    public string Kind { get; private set; } = null!;
    public string Title { get; private set; } = null!;
    public string? Body { get; private set; }
    public string Link { get; private set; } = null!;
    public string? DedupKey { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? ReadAt { get; private set; }

    public EmailStatus EmailStatus { get; private set; }
    public int EmailAttempts { get; private set; }
    public DateTime? EmailedAt { get; private set; }
    public string? EmailError { get; private set; }

    private static string Clip(string value, int max) => value.Length <= max ? value : value[..(max - 1)] + "…";

    public void MarkRead(DateTime now) => ReadAt ??= now;

    internal void EmailSent(DateTime now)
    {
        EmailAttempts++;
        EmailStatus = EmailStatus.Sent;
        EmailedAt = now;
        EmailError = null;
    }

    /// <summary>Tried again on the next round, up to <see cref="MaxEmailAttempts"/> times.</summary>
    internal void EmailFailed(string error)
    {
        EmailAttempts++;
        EmailError = error.Length > 500 ? error[..500] : error;
        if (EmailAttempts >= MaxEmailAttempts)
            EmailStatus = EmailStatus.Failed;
    }

    /// <summary>Nowhere to send it (the person has no email address).</summary>
    internal void EmailNotPossible(string reason)
    {
        EmailStatus = EmailStatus.Failed;
        EmailError = reason;
    }
}
