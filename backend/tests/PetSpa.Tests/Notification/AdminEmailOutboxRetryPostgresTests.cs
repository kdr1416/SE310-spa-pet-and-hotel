using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PetSpa.Api.Data;
using PetSpa.Api.Services.Notification;
using PetSpa.Core.DTOs.Notification;
using PetSpa.Core.Enums;
using PetSpa.Tests.Foundation;
using static PetSpa.Tests.Notification.OutboxAdminTestSupport;

namespace PetSpa.Tests.Notification;

/// <summary>Real-PostgreSQL concurrency and worker-integration tests for E66 (S3-O1).</summary>
public sealed class AdminEmailOutboxRetryPostgresTests
{
    internal static ServiceProvider Services(FoundationFixture fixture, IOutboxEmailSender sender) => new ServiceCollection()
        .AddDbContext<PetSpaDbContext>(o => o.UseNpgsql(fixture.Database.ConnectionString))
        .AddSingleton<TimeProvider>(fixture.Clock)
        .AddScoped<EmailOutboxAdminService>().AddScoped<EmailOutboxService>()
        .AddSingleton(EmailTemplateRendererTests.Config).AddScoped<EmailTemplateRenderer>()
        .AddSingleton(sender).BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

    internal static async Task<OutboxAdminResult<EmailOutboxItem>> RetryAsync(ServiceProvider services, int actorId, int id)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<EmailOutboxAdminService>()
            .RetryAsync(actorId, id, new EmailOutboxRetryRequest { RequestId = Guid.NewGuid() }, "trace", CancellationToken.None);
    }

    internal static async Task<int> ActorAsync(FoundationFixture fixture)
    {
        var (_, id) = await OutboxAdminTestSupport.ActorAsync(fixture, "boss", Role.ADMIN);
        return id;
    }

    [Fact]
    public async Task ConcurrentRetries_DifferentRequestIds_ExactlyOneSucceeds()
    {
        for (var round = 0; round < 3; round++)
        {
            await using var fixture = await FoundationTestSupport.CreateAsync(Now);
            var actor = await ActorAsync(fixture);
            var id = await AddRowAsync(fixture, await BookingIdAsync(fixture, "FAILED"));
            using var services = Services(fixture, new EmailOutboxWorkerTests.Sender((_, _, _) => Task.CompletedTask));

            var results = await Task.WhenAll(RetryAsync(services, actor, id), RetryAsync(services, actor, id))
                .WaitAsync(TimeSpan.FromSeconds(30));

            Assert.Equal([200, 409], results.Select(x => x.StatusCode).Order());
            Assert.Equal("INVALID_TRANSITION", results.Single(x => x.StatusCode == 409).ErrorCode);
            await using var db = fixture.Database.CreateContext();
            Assert.Equal(1, await db.AuditLogSet.CountAsync(x => x.HanhDong == "EMAIL_OUTBOX_RETRY"));
            Assert.Equal(EmailOutboxStatus.PENDING, (await db.EmailOutboxSet.SingleAsync(x => x.Id == id)).TrangThai);
        }
    }

    [Fact]
    public async Task RetryRacingWorkerFinalizeAndEnqueue_NoDeadlock_AndEndStateIsConsistent()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var actor = await ActorAsync(fixture);
        var booking = await BookingIdAsync(fixture, "FAILED");
        var dead = await AddRowAsync(fixture, booking, EmailOutboxStatus.DEAD, "BOOKING_CREATED", Now.AddMinutes(-10));
        var pending = await AddRowAsync(fixture, booking, EmailOutboxStatus.PENDING, "BOOKING_CONFIRMED", Now.AddMinutes(-5));
        using var services = Services(fixture, new EmailOutboxWorkerTests.Sender((_, _, _) => Task.CompletedTask));
        using var worker = EmailOutboxWorkerTests.Worker(services, fixture.Clock);

        async Task EnqueueAsync()
        {
            await using var scope = services.CreateAsyncScope();
            var context = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
            await using var tx = await context.Database.BeginTransactionAsync();
            await scope.ServiceProvider.GetRequiredService<EmailOutboxService>().EnqueueAsync(new("SERVICES_CHANGED", booking));
            await tx.CommitAsync();
        }

        var retry = RetryAsync(services, actor, dead);
        await Task.WhenAll(retry, worker.ProcessBatchAsync(), EnqueueAsync()).WaitAsync(TimeSpan.FromSeconds(30));

        Assert.True(retry.Result.StatusCode is 200 or 409, $"unexpected {retry.Result.StatusCode}");
        await using var db = fixture.Database.CreateContext();
        var rows = await db.EmailOutboxSet.AsNoTracking().Where(x => x.DonDatLichId == booking).OrderBy(x => x.Id).ToListAsync();
        var audits = await db.AuditLogSet.CountAsync(x => x.HanhDong == "EMAIL_OUTBOX_RETRY");
        Assert.Equal(retry.Result.StatusCode == 200 ? 1 : 0, audits);
        Assert.Equal(EmailOutboxStatus.SENT, rows.Single(x => x.Id == pending).TrangThai);
        if (retry.Result.StatusCode == 409)
            Assert.Equal(EmailOutboxStatus.DEAD, rows.Single(x => x.Id == dead).TrangThai);
    }

    [Fact]
    public async Task RetryThenWorker_SendsOnce_ThenMarksSent()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var actor = await ActorAsync(fixture);
        var booking = await BookingIdAsync(fixture, "FAILED");
        var id = await AddRowAsync(fixture, booking, EmailOutboxStatus.DEAD, attempts: 5);
        var sends = 0;
        using var services = Services(fixture, new EmailOutboxWorkerTests.Sender((_, _, _) => { sends++; return Task.CompletedTask; }));
        using var worker = EmailOutboxWorkerTests.Worker(services, fixture.Clock);

        Assert.Equal(200, (await RetryAsync(services, actor, id)).StatusCode);
        Assert.Equal(1, await worker.ProcessBatchAsync());
        Assert.Equal(0, await worker.ProcessBatchAsync());

        Assert.Equal(1, sends);
        await using var db = fixture.Database.CreateContext();
        var row = await db.EmailOutboxSet.AsNoTracking().SingleAsync(x => x.Id == id);
        Assert.Equal(EmailOutboxStatus.SENT, row.TrangThai);
        Assert.NotNull(row.SentAt);
        Assert.Equal("SENT", (await db.DonDatLichSet.AsNoTracking().SingleAsync(x => x.Id == booking)).EmailDelivery);
    }

    [Fact]
    public async Task RetryThenWorkerFails_FollowsBackoffFromAttemptOne_AndDiesAfterFiveFailures()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var actor = await ActorAsync(fixture);
        var booking = await BookingIdAsync(fixture, "FAILED");
        var id = await AddRowAsync(fixture, booking, EmailOutboxStatus.DEAD, attempts: 5);
        using var services = Services(fixture, new EmailOutboxWorkerTests.Sender((_, _, _) => Task.FromException(new InvalidOperationException("boom"))));
        using var worker = EmailOutboxWorkerTests.Worker(services, fixture.Clock);
        Assert.Equal(200, (await RetryAsync(services, actor, id)).StatusCode);

        int[] minutes = [1, 5, 15, 60];
        for (var attempt = 1; attempt <= 5; attempt++)
        {
            Assert.Equal(1, await worker.ProcessBatchAsync());
            await using var db = fixture.Database.CreateContext();
            var row = await db.EmailOutboxSet.AsNoTracking().SingleAsync(x => x.Id == id);
            Assert.Equal(attempt, row.SoLanThu);
            if (attempt < 5)
            {
                Assert.Equal(EmailOutboxStatus.FAILED, row.TrangThai);
                Assert.Equal(fixture.Clock.UtcNow.AddMinutes(minutes[attempt - 1]), row.GuiLucSomNhat);
                fixture.Clock.UtcNow = row.GuiLucSomNhat;
            }
            else
            {
                Assert.Equal(EmailOutboxStatus.DEAD, row.TrangThai);
                Assert.Equal("FAILED", (await db.DonDatLichSet.AsNoTracking().SingleAsync(x => x.Id == booking)).EmailDelivery);
            }
        }
        Assert.Equal(0, await worker.ProcessBatchAsync());
    }
}
