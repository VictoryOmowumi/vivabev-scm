using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using VivaBev.Infrastructure.Persistence;
using VivaBev.Notifications.Email;

namespace VivaBev.Notifications;

public static class NotificationsModule
{
    /// <summary>The bell in the app, and the email that goes with it (see the "Notifications:Email" settings).</summary>
    public static IServiceCollection AddNotifications(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<NotificationsDbContext>(configuration, NotificationsDbContext.SchemaName);
        services.Configure<EmailOptions>(configuration.GetSection(EmailOptions.Section));
        services.AddScoped<INotifier, Notifier>();
        services.AddScoped<IEmailSender, EmailSender>();
        services.AddHostedService<EmailDispatcher>();
        return services;
    }

    public static IEndpointRouteBuilder MapNotificationEndpoints(this IEndpointRouteBuilder app)
    {
        NotificationEndpoints.Map(app);
        return app;
    }
}
