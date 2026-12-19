using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PetSpa.Api.Data;
using PetSpa.Api.Services.Notification;
using PetSpa.Core.Entities.Notification;
using PetSpa.Core.Enums;
using PetSpa.Tests.Foundation;
using static PetSpa.Tests.Notification.OutboxAdminTestSupport;

namespace PetSpa.Tests.Notification;

public sealed class EmailOutboxRetentionTests
{
    private static ServiceProvider Services(FoundationFixture fixture) => new ServiceCollection()
        .AddDbContext<PetSpaDbContext>(o => o.UseNpgsql(fixture.Database.ConnectionString))
        .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

    private static EmailOutboxRetentionService Service(ServiceProvider services, FoundationFixture fixture, ILogger<EmailOutboxRetentionService>? logger = null) =>
        new(services.GetRequiredService<IServiceScopeFactory>(), EmailTemplateRendererTests.Config, fixture.Clock,
            logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<EmailOutboxRetentionService>.Instance);

    [Fact]
    public async Task Purge_DeletesOnlySentRowsOlderThanNinetyDays()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var booking = await BookingIdAsync(fixture);
        var tooOld = await AddRowAsync(fixture, booking, EmailOutboxStatus.SENT, sentAt: Now.AddDays(-90).AddSeconds(-1));
        var edge = await AddRowAsync(fixture, booking, EmailOutboxStatus.SENT, sentAt: Now.AddDays(-90));
        var recent = await AddRowAsync(fixture, booking, EmailOutboxStatus.SENT, sentAt: Now.AddDays(-89));
        var ancient = Now.AddDays(-400);
        var kept = new List<int>();
        foreach (var status in new[] { EmailOutboxStatus.DEAD, EmailOutboxStatus.FAILED, EmailOutboxStatus.PENDING, EmailOutboxStatus.SENDING })
            kept.Add(await AddRowAsync(fixture, booking, status, createdAt: ancient, sentAt: ancient));
        using var services = Services(fixture);
        using var service = Service(services, fixture);

        var deleted = await service.PurgeAsync(CancellationToken.None);

        Assert.Equal(1, deleted);
        await using var db = fixture.Database.CreateContext();
        var remaining = await db.EmailOutboxSet.AsNoTracking().Select(x => x.Id).ToListAsync();
        Assert.DoesNotContain(tooOld, remaining);
        Assert.Contains(edge, remaining);
        Assert.Contains(recent, remaining);
        foreach (var id in kept) Assert.Contains(id, remaining);
    }

    [Fact]
    public async Task Purge_BatchesOf500_UntilEmpty_AndIsIdempotent()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var booking = await BookingIdAsync(fixture);
        await using (var db = fixture.Database.CreateContext())
        {
            for (var i = 0; i < 1201; i++)
                db.EmailOutboxSet.Add(new EmailOutbox
                {
                    Loai = "BOOKING_CREATED", DonDatLichId = booking, NguoiNhan = "guest@example.test",
                    TrangThai = EmailOutboxStatus.SENT, SentAt = Now.AddDays(-120), GuiLucSomNhat = Now.AddDays(-120),
                    CreatedAt = Now.AddDays(-120)
                });
            await db.SaveChangesAsync();
        }
        using var services = Services(fixture);
        using var service = Service(services, fixture);

        Assert.Equal(1201, await service.PurgeAsync(CancellationToken.None));
        Assert.Equal(0, await service.PurgeAsync(CancellationToken.None));
        await using var verify = fixture.Database.CreateContext();
        Assert.Equal(0, await verify.EmailOutboxSet.CountAsync());
    }

    [Fact]
    public async Task Purge_DoesNotChangeBookingEmailDelivery()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var booking = await BookingIdAsync(fixture, "SENT");
        await AddRowAsync(fixture, booking, EmailOutboxStatus.SENT, sentAt: Now.AddDays(-200));
        using var services = Services(fixture);
        using var service = Service(services, fixture);

        Assert.Equal(1, await service.PurgeAsync(CancellationToken.None));

        await using var db = fixture.Database.CreateContext();
        var don = await db.DonDatLichSet.AsNoTracking().SingleAsync(x => x.Id == booking);
        Assert.Equal("SENT", don.EmailDelivery);
    }

    [Fact]
    public async Task Purge_LogsOnlyTheDeletedCount()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        await AddRowAsync(fixture, null, EmailOutboxStatus.SENT, "TRACKING_RESEND", Now.AddDays(-200), "someone.private@example.com");
        using var services = Services(fixture);
        var logs = new CapturedLogs();
        using var service = Service(services, fixture, logs);

        await service.PurgeAsync(CancellationToken.None);

        var message = Assert.Single(logs.Messages, m => m.Contains("EmailOutboxRetentionCompleted"));
        Assert.Contains("Deleted: 1", message);
        Assert.DoesNotContain(logs.Messages, m => m.Contains("example.com") || m.Contains("someone"));
    }

    private sealed class CapturedLogs : ILogger<EmailOutboxRetentionService>
    {
        public List<string> Messages { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => true;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? exception, Func<TState, Exception?, string> format)
            => Messages.Add(format(state, exception));
    }
}
