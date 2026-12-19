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
        services.TryAddSingleton<OtpCodeDeriver>();
        services.TryAddScoped<EmailTemplateRenderer>();
        services.TryAddScoped<IOutboxEmailSender, SmtpEmailSender>();
        services.TryAddScoped<EmailOutboxAdminService>();
        services.AddHostedService<EmailOutboxWorker>();
        services.AddHostedService<EmailOutboxRetentionService>();
        services.AddHostedService<ReminderScheduler>();
        return services;
    }
}
