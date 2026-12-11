namespace PetSpa.Api.Services.Notification;

public sealed record RenderedEmail(string Subject, string HtmlBody, string TextBody);

public interface IOutboxEmailSender
{
    Task SendAsync(string recipient, RenderedEmail email, CancellationToken cancellationToken);
}
