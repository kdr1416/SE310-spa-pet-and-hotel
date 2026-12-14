using Microsoft.EntityFrameworkCore;
using PetSpa.Api.Data;
using PetSpa.Core.DTOs.Notification;
using PetSpa.Core.Enums;
using PetSpa.Core.Interfaces.Notification;

namespace PetSpa.Api.Services.Notification;

public sealed class ReminderScheduler(
    IServiceScopeFactory scopes,
    IConfiguration configuration,
    TimeProvider clock,
    ILogger<ReminderScheduler> logger,
    IHostEnvironment? environment = null) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(15);

    public async Task<int> EnqueueDueRemindersAsync(CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow();
        var windowStart = now.AddHours(23);
        var windowEnd = now.AddHours(25);

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
        var outbox = scope.ServiceProvider.GetRequiredService<IEmailOutbox>();

        var candidates = await db.DonDatLichSet.AsNoTracking()
            .Where(b => b.TrangThai == BookingState.CONFIRMED
                && b.BatDauDuKien > windowStart
                && b.BatDauDuKien <= windowEnd
                && !string.IsNullOrWhiteSpace(b.EmailSnapshot))
            .Select(b => new { b.Id, b.KhungGio.Ngay, b.KhungGio.CaLamViecId })
            .OrderBy(b => b.Id)
            .ToListAsync(cancellationToken);

        if (candidates.Count == 0)
            return 0;

        await using var tx = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;

        var enqueuedCount = 0;
        foreach (var item in candidates)
        {
            var enqueued = await outbox.EnqueueAsync(new EnqueueEmailRequest("REMINDER_24H", item.Id)
            {
                NgayNhac = item.Ngay,
                CaId = item.CaLamViecId
            }, cancellationToken);

            if (!enqueued)
                continue;

            enqueuedCount++;
            if (db.Database.IsRelational())
            {
                await db.DonDatLichSet
                    .Where(b => b.Id == item.Id)
                    .ExecuteUpdateAsync(u => u.SetProperty(b => b.EmailDelivery, "QUEUED"), cancellationToken);
            }
            else
            {
                var booking = await db.DonDatLichSet.SingleOrDefaultAsync(b => b.Id == item.Id, cancellationToken);
                if (booking is not null)
                {
                    booking.EmailDelivery = "QUEUED";
                    await db.SaveChangesAsync(cancellationToken);
                }
            }
        }

        if (tx is not null)
            await tx.CommitAsync(cancellationToken);

        return enqueuedCount;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var enabled = configuration.GetValue<bool?>("EmailOutbox:ReminderEnabled")
            ?? configuration.GetValue<bool?>("EmailOutbox:WorkerEnabled")
            ?? !(environment?.IsEnvironment("Testing") ?? false);
        if (!enabled)
            return;

        while (!stoppingToken.IsCancellationRequested)
        {
            try { await EnqueueDueRemindersAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception failure)
            {
                logger.LogWarning("ReminderSweepFailed FailureType: {FailureType}", failure.GetType().Name);
            }

            try { await Task.Delay(Interval, clock, stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }
}
