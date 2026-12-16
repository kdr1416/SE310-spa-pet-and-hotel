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

        List<int> candidateIds;
        await using (var queryScope = scopes.CreateAsyncScope())
        {
            var queryDb = queryScope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
            candidateIds = await queryDb.DonDatLichSet.AsNoTracking()
                .Where(b => b.TrangThai == BookingState.CONFIRMED
                    && b.BatDauDuKien > windowStart
                    && b.BatDauDuKien <= windowEnd
                    && !string.IsNullOrWhiteSpace(b.EmailSnapshot))
                .OrderBy(b => b.Id)
                .Select(b => b.Id)
                .ToListAsync(cancellationToken);
        }

        if (candidateIds.Count == 0)
            return 0;

        var enqueuedCount = 0;
        foreach (var bookingId in candidateIds)
        {
            await using var itemScope = scopes.CreateAsyncScope();
            var db = itemScope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
            var outbox = itemScope.ServiceProvider.GetRequiredService<IEmailOutbox>();

            await using var tx = db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync(cancellationToken)
                : null;

            // Lock booking row BEFORE enqueueing outbox to keep lock order don_dat_lich -> email_outbox.
            if (db.Database.IsRelational())
            {
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT id FROM don_dat_lich WHERE id = {bookingId} FOR UPDATE", cancellationToken);
            }

            var booking = await db.DonDatLichSet
                .Include(b => b.KhungGio)
                .SingleOrDefaultAsync(b => b.Id == bookingId, cancellationToken);

            if (booking is null ||
                booking.TrangThai != BookingState.CONFIRMED ||
                booking.BatDauDuKien <= windowStart ||
                booking.BatDauDuKien > windowEnd ||
                string.IsNullOrWhiteSpace(booking.EmailSnapshot))
            {
                if (tx is not null)
                    await tx.RollbackAsync(cancellationToken);
                continue;
            }

            if (db.Database.IsRelational())
            {
                await db.DonDatLichSet
                    .Where(b => b.Id == booking.Id)
                    .ExecuteUpdateAsync(u => u.SetProperty(b => b.EmailDelivery, "QUEUED"), cancellationToken);
            }

            // R1.2: enqueue is the last write in the business transaction; rollback if skipped/deduped.
            var enqueued = await outbox.EnqueueAsync(new EnqueueEmailRequest("REMINDER_24H", booking.Id)
            {
                NgayNhac = booking.KhungGio.Ngay,
                CaId = booking.KhungGio.CaLamViecId
            }, cancellationToken);

            if (!enqueued)
            {
                if (tx is not null)
                    await tx.RollbackAsync(cancellationToken);
                continue;
            }

            enqueuedCount++;
            if (!db.Database.IsRelational())
            {
                booking.EmailDelivery = "QUEUED";
                await db.SaveChangesAsync(cancellationToken);
            }

            if (tx is not null)
                await tx.CommitAsync(cancellationToken);
        }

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
