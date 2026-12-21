using VivaBev.Identity.Contracts;
using VivaBev.Notifications.Email;

namespace VivaBev.Notifications.Tests;

public class NotificationTests
{
    private static readonly DateTime Now = new(2027, 3, 1, 9, 30, 0, DateTimeKind.Utc);
    private static readonly Guid Grace = Guid.NewGuid();

    private static Notification Make(bool email = true, string? body = "Laptops for new analysts · ₦2,550,000 · from Tunde Bakare") =>
        new(new NotificationRequest(Grace, NotificationKinds.ApprovalNeeded, "REQ-2027-00012 needs your approval",
            body, "/approvals?item=abc", Email: email), Now);

    [Fact]
    public void A_new_notification_is_unread_and_waiting_for_its_email()
    {
        var n = Make();

        Assert.Null(n.ReadAt);
        Assert.Equal(EmailStatus.Pending, n.EmailStatus);
        Assert.Equal(Now, n.CreatedAt);
    }

    [Fact]
    public void In_app_only_notifications_never_queue_an_email() =>
        Assert.Equal(EmailStatus.NotRequired, Make(email: false).EmailStatus);

    [Fact]
    public void Reading_it_twice_keeps_the_first_time()
    {
        var n = Make();
        n.MarkRead(Now);
        n.MarkRead(Now.AddHours(1));

        Assert.Equal(Now, n.ReadAt);
    }

    [Fact]
    public void Long_text_is_shortened_rather_than_failing_the_decision_that_raised_it()
    {
        var n = Make(body: new string('x', 5000));

        Assert.Equal(1000, n.Body!.Length);
        Assert.EndsWith("…", n.Body);
    }

    [Fact]
    public void A_failed_email_is_retried_then_given_up()
    {
        var n = Make();

        n.EmailFailed("Mailbox unavailable");
        n.EmailFailed("Mailbox unavailable");
        Assert.Equal(EmailStatus.Pending, n.EmailStatus);

        n.EmailFailed("Mailbox unavailable");
        Assert.Equal(EmailStatus.Failed, n.EmailStatus);
        Assert.Equal(Notification.MaxEmailAttempts, n.EmailAttempts);
    }

    [Fact]
    public void The_email_greets_the_person_and_links_back_into_the_app()
    {
        var person = new UserSummaryDto(Grace, "Grace Etim", "grace@vivabev.example", Guid.NewGuid(), Guid.NewGuid(), null, true);

        var email = EmailDispatcher.Compose(Make(), person, "http://localhost:5174/");

        Assert.Equal("grace@vivabev.example", email.To);
        Assert.Equal("REQ-2027-00012 needs your approval", email.Subject);
        Assert.StartsWith("Hi Grace,", email.Body);
        Assert.Contains("http://localhost:5174/approvals?item=abc", email.Body);
    }
}
