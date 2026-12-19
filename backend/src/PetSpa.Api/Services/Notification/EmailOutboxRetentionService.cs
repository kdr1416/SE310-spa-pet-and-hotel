using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using PetSpa.Api.Data;

namespace PetSpa.Api.Services.Notification;

/// <summary>
/// S3-O1: removes SENT email_outbox rows whose sent_at is older than 90 days. DEAD/FAILED/PENDING/SENDING rows are
/// never touched here (they are still actionable), and bookings are not modified (email_delivery is already final).
/// </summary>
public sealed class EmailOutboxRetentionService(IServiceScopeFactory scopes, IConfiguration configuration,
    TimeProvider clock, ILogger<EmailOutboxRetentionService> logger, IHostEnvironment? environment = null) : BackgroundService
{
    private const int BatchSize = 500;
    private static readonly TimeSpan StartupDelay = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan Interval = TimeSpan.FromHours(24);

    public async Task<int> PurgeAsync(CancellationToken cancellationToken)
    {
        var cutoff = clock.GetUtcNow().AddDays(-EmailOutboxAdminService.RetentionDays);
        var total = 0;
        while (true)
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
            var deleted = await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM email_outbox WHERE id IN (
                    SELECT id FROM email_outbox
                    WHERE trang_thai = 'SENT' AND sent_at < {cutoff}
                    ORDER BY id LIMIT {BatchSize})
                """, cancellationToken);
            if (deleted == 0) break;
            total += deleted;
        }
        logger.LogInformation("EmailOutboxRetentionCompleted Deleted: {Deleted}", total);
        return total;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!(configuration.GetValue<bool?>("EmailOutbox:RetentionEnabled") ?? !(environment?.IsEnvironment("Testing") ?? false))) return;
        try { await Task.Delay(StartupDelay, stoppingToken); }
        catch (OperationCanceledException) { return; }
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await PurgeAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception failure)
            { logger.LogWarning("EmailOutboxRetentionFailed FailureType: {FailureType}", failure.GetType().Name); }
            try { await Task.Delay(Interval, stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }
}
