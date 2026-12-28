using Microsoft.Extensions.Hosting;
using Microsoft.EntityFrameworkCore;
using PetSpa.Api.Data;
using PetSpa.Core.Entities.Notification;
using PetSpa.Core.Enums;

namespace PetSpa.Api.Services.Notification;

public sealed class EmailOutboxWorker(IServiceScopeFactory scopes, IConfiguration configuration,
    TimeProvider clock, ILogger<EmailOutboxWorker> logger, IHostEnvironment? environment = null) : BackgroundService
{
    private static readonly int[] BackoffMinutes = [1, 5, 15, 60];

    public async Task<int> ProcessBatchAsync(CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow();
        var lease = now.AddMinutes(2);
        List<EmailOutbox> claimed;
        await using (var scope = scopes.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
            await using var tx = await db.Database.BeginTransactionAsync(cancellationToken);
            claimed = await db.EmailOutboxSet.FromSqlInterpolated($"""
                WITH candidates AS (
                    SELECT id FROM email_outbox
                    WHERE (trang_thai IN ('PENDING', 'FAILED') AND gui_luc_som_nhat <= {now})
                       OR (trang_thai = 'SENDING' AND khoa_den < {now})
                    ORDER BY id LIMIT 10 FOR UPDATE SKIP LOCKED
                )
                UPDATE email_outbox e SET trang_thai = 'SENDING', khoa_den = {lease}
                FROM candidates c WHERE e.id = c.id RETURNING e.*
                """).AsNoTracking().ToListAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
        }
        foreach (var row in claimed.OrderBy(x => x.Id))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var success = false;
            string? skipReason = null;
            await using (var scope = scopes.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
                // Use the timestamp returned by PostgreSQL (microsecond precision) as the lease token.
                if (!await db.EmailOutboxSet.AnyAsync(x => x.Id == row.Id && x.TrangThai == EmailOutboxStatus.SENDING
                        && x.KhoaDen == row.KhoaDen && x.KhoaDen >= clock.GetUtcNow(), cancellationToken)) continue;
                try
                {
                    if (row.Loai == "OTP_CHALLENGE")
                        skipReason = await OtpChallengeMailGuard.GetSkipReasonAsync(db, row, clock.GetUtcNow(), cancellationToken);
                    if (skipReason is null)
                    {
                        var email = await scope.ServiceProvider.GetRequiredService<EmailTemplateRenderer>().RenderAsync(row, cancellationToken);
                        await scope.ServiceProvider.GetRequiredService<IOutboxEmailSender>().SendAsync(row.NguoiNhan, email, cancellationToken);
                        success = true;
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
                catch (Exception failure)
                {
                    // Exception messages can contain recipients, server replies or email bodies.
                    logger.LogWarning("EmailOutboxSendFailed OutboxId: {OutboxId} FailureType: {FailureType}", row.Id, failure.GetType().Name);
                }
            }
            await FinalizeAsync(row, success, cancellationToken, skipReason);
        }
        return claimed.Count;
    }

    private async Task FinalizeAsync(EmailOutbox claimed, bool success, CancellationToken ct, string? skipReason = null)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // Match the business lock order: booking first, then outbox. Never hold either across SMTP.
        if (claimed.DonDatLichId is int bookingId)
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT id FROM don_dat_lich WHERE id = {bookingId} FOR UPDATE", ct);
        var rows = await db.EmailOutboxSet.FromSqlInterpolated($"SELECT * FROM email_outbox WHERE id = {claimed.Id} FOR UPDATE").ToListAsync(ct);
        var row = rows.Single();
        if (row.TrangThai != EmailOutboxStatus.SENDING || row.KhoaDen != claimed.KhoaDen)
        {
            await tx.RollbackAsync(ct);
            return;
        }
        var now = clock.GetUtcNow();
        row.KhoaDen = null;
        if (success)
        {
            row.TrangThai = EmailOutboxStatus.SENT;
            row.SentAt = now;
            row.LoiCuoi = null;
        }
        else if (skipReason is not null)
        {
            // Stale OTP mail: nothing was sent, so this is not a delivery attempt.
            row.TrangThai = EmailOutboxStatus.DEAD;
            row.LoiCuoi = skipReason;
        }
        else
        {
            row.SoLanThu++;
            row.LoiCuoi = "DELIVERY_FAILED";
            row.TrangThai = row.SoLanThu >= 5 ? EmailOutboxStatus.DEAD : EmailOutboxStatus.FAILED;
            if (row.TrangThai != EmailOutboxStatus.DEAD) row.GuiLucSomNhat = now.AddMinutes(BackoffMinutes[row.SoLanThu - 1]);
        }
        await db.SaveChangesAsync(ct);
        if (row.DonDatLichId is int id)
        {
            var delivery = row.TrangThai == EmailOutboxStatus.SENT ? "SENT" : row.TrangThai == EmailOutboxStatus.DEAD ? "FAILED" : "QUEUED";
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE don_dat_lich SET email_delivery = {delivery}, email_attempt_at = {now}
                WHERE id = {id} AND NOT EXISTS (
                    SELECT 1 FROM email_outbox WHERE don_dat_lich_id = {id} AND id > {row.Id})
                """, ct);
        }
        await tx.CommitAsync(ct);
        if (row.TrangThai == EmailOutboxStatus.DEAD)
            logger.LogWarning("EmailOutboxDead OutboxId: {OutboxId}", row.Id);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!(configuration.GetValue<bool?>("EmailOutbox:WorkerEnabled") ?? !(environment?.IsEnvironment("Testing") ?? false))) return;
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await ProcessBatchAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception failure)
            { logger.LogWarning("EmailOutboxSweepFailed FailureType: {FailureType}", failure.GetType().Name); }
            try { await Task.Delay(TimeSpan.FromSeconds(15), clock, stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }
}
