namespace VivaBev.Notifications.Email;

public enum EmailMode
{
    /// <summary>Write each email to the log. Nothing leaves the machine.</summary>
    Log,
    /// <summary>Save each email as an .eml file in <see cref="EmailOptions.Folder"/>; open them in any mail app.</summary>
    Folder,
    /// <summary>Send through the SMTP server in <see cref="EmailOptions.Smtp"/>.</summary>
    Smtp,
}

public sealed class EmailOptions
{
    public const string Section = "Notifications:Email";

    public EmailMode Mode { get; set; } = EmailMode.Log;
    public string From { get; set; } = "VivaBev SCM <no-reply@vivabev.example>";
    /// <summary>Where the app is, so links in emails open it, e.g. http://localhost:5174.</summary>
    public string AppBaseUrl { get; set; } = "http://localhost:5174";
    /// <summary>For <see cref="EmailMode.Folder"/>; relative paths are under the API's folder.</summary>
    public string Folder { get; set; } = "mail";
    public SmtpOptions Smtp { get; set; } = new();
    /// <summary>How often the outbox is checked.</summary>
    public int PollSeconds { get; set; } = 20;
}

public sealed class SmtpOptions
{
    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 25;
    public bool EnableSsl { get; set; }
    /// <summary>Keep in user-secrets, never in appsettings.</summary>
    public string? UserName { get; set; }
    public string? Password { get; set; }
}
