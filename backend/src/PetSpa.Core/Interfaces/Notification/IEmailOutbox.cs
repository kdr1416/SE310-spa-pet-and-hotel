using PetSpa.Core.DTOs.Notification;

namespace PetSpa.Core.Interfaces.Notification;

public interface IEmailOutbox
{
    // Caller saves business changes in its transaction first, enqueues last, then commits.
    // False means no email snapshot or a deduplicated/coalesced event; never invokes SMTP.
    Task<bool> EnqueueAsync(EnqueueEmailRequest request, CancellationToken cancellationToken = default);
}
