using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace VivaBev.Notifications.Email;

public sealed record EmailMessage(string To, string ToName, string Subject, string Body);

public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken ct);
}

/// <summary>Sends by the configured mode: to the log, to a folder of .eml files, or over SMTP.</summary>
internal sealed class EmailSender(IOptions<EmailOptions> options, IHostEnvironment environment, ILogger<EmailSender> logger)
    : IEmailSender
{
    public async Task SendAsync(EmailMessage message, CancellationToken ct)
    {
        var settings = options.Value;
        if (settings.Mode == EmailMode.Log)
        {
            logger.LogInformation("Email to {To}: {Subject}\n{Body}", message.To, message.Subject, message.Body);
            return;
        }

        using var mail = new MailMessage
        {
            From = new MailAddress(settings.From), // "VivaBev SCM <no-reply@…>" or a bare address
            Subject = message.Subject,
            Body = message.Body,
            IsBodyHtml = false,
        };
        mail.To.Add(new MailAddress(message.To, message.ToName));

        using var client = Client(settings);
        await client.SendMailAsync(mail, ct);
    }

    private SmtpClient Client(EmailOptions settings)
    {
        if (settings.Mode == EmailMode.Folder)
        {
            var folder = Path.GetFullPath(Path.Combine(environment.ContentRootPath, settings.Folder));
            Directory.CreateDirectory(folder);
            return new SmtpClient
            {
                DeliveryMethod = SmtpDeliveryMethod.SpecifiedPickupDirectory,
                PickupDirectoryLocation = folder,
            };
        }

        return new SmtpClient(settings.Smtp.Host, settings.Smtp.Port)
        {
            EnableSsl = settings.Smtp.EnableSsl,
            Credentials = settings.Smtp.UserName is { Length: > 0 } user
                ? new NetworkCredential(user, settings.Smtp.Password)
                : null,
        };
    }
}
