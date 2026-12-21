namespace VivaBev.Notifications;

/// <summary>Something one person should know about.</summary>
/// <param name="Kind">What sort of thing it is, e.g. "ApprovalNeeded"; the bell shows an icon for it.</param>
/// <param name="Link">Where to go in the app, e.g. "/approvals?item=…". A path, not a full URL.</param>
/// <param name="DedupKey">
/// Set for reminders that could repeat (a late order checked every hour): a person gets one notification per key.
/// </param>
/// <param name="Email">Also send it by email. On by default; off for things only worth seeing in the app.</param>
public sealed record NotificationRequest(
    Guid UserId, string Kind, string Title, string? Body, string Link, string? DedupKey = null, bool Email = true);

/// <summary>
/// Tells people things: in the app (the bell) and by email. Saves on the request's shared connection, so a
/// notification raised inside a transaction is kept only if the transaction commits. Email goes out afterwards.
/// </summary>
public interface INotifier
{
    Task NotifyAsync(NotificationRequest request, CancellationToken ct = default);
}

public static class NotificationKinds
{
    public const string ApprovalNeeded = "ApprovalNeeded";
    public const string Approved = "Approved";
    public const string Rejected = "Rejected";
    public const string OrderLate = "OrderLate";
}
