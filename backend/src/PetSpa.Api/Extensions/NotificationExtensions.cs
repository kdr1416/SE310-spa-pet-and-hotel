using Microsoft.Extensions.DependencyInjection.Extensions;
using PetSpa.Api.Services.Booking;
using PetSpa.Api.Services.Notification;
using PetSpa.Core.Interfaces.Notification;

namespace PetSpa.Api.Extensions;

public static class NotificationExtensions
{
    public static IServiceCollection AddNotificationOutbox(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddScoped<IEmailOutbox, EmailOutboxService>();
        services.TryAddScoped<EmailTemplateRenderer>();
        services.TryAddScoped<IOutboxEmailSender, SmtpEmailSender>();
        services.AddHostedService<EmailOutboxWorker>();
        services.AddHostedService<ReminderScheduler>();
        return services;
    }
}
