using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;
using PetSpa.Api.Data;
using PetSpa.Api.Services.Notification;
using PetSpa.Core.Entities.Notification;
using PetSpa.Core.Enums;
using PetSpa.Tests.Foundation;

namespace PetSpa.Tests.Notification;

public sealed class EmailOutboxWorkerTests
{
    private static readonly DateTimeOffset Now = new(2035, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(2, EmailOutboxStatus.SENT, "SENT")]
    [InlineData(5, EmailOutboxStatus.DEAD, "FAILED")]
    public async Task RetryBackoff_CountsOnlyFailures_AndStopsAfterFifthFailure(int failures, EmailOutboxStatus expected, string delivery)
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var id = await AddRow(fixture);
        var calls = 0;
        var sender = new Sender((_, _, _) => ++calls <= failures
            ? Task.FromException(new InvalidOperationException("SECRET email body / recipient")) : Task.CompletedTask);
        using var services = Services(fixture, sender);
        var logs = new CapturedLogs();
        using var worker = new EmailOutboxWorker(services.GetRequiredService<IServiceScopeFactory>(),
            EmailTemplateRendererTests.Config, fixture.Clock, logs);
        int[] minutes = [1, 5, 15, 60];
        for (var i = 0; i < failures; i++)
        {
            Assert.Equal(1, await worker.ProcessBatchAsync());
            await using var db = fixture.Database.CreateContext();
            var row = await db.EmailOutboxSet.SingleAsync(x => x.Id == id);
            Assert.Equal(i + 1, row.SoLanThu);
            Assert.NotNull(row.LoiCuoi);
            Assert.DoesNotContain("SECRET", row.LoiCuoi);
            Assert.Null(row.KhoaDen);
            Assert.Equal(i == 4 ? EmailOutboxStatus.DEAD : EmailOutboxStatus.FAILED, row.TrangThai);
            var booking = await db.DonDatLichSet.SingleAsync(x => x.Id == row.DonDatLichId);
            Assert.Equal(i == 4 ? "FAILED" : "QUEUED", booking.EmailDelivery);
            if (i < 4)
            {
                Assert.Equal(fixture.Clock.UtcNow.AddMinutes(minutes[i]), row.GuiLucSomNhat);
                Assert.Equal(0, await worker.ProcessBatchAsync());
                fixture.Clock.UtcNow = row.GuiLucSomNhat;
            }
        }
        Assert.Equal(failures == 5 ? 0 : 1, await worker.ProcessBatchAsync());
        await using (var db = fixture.Database.CreateContext())
        {
            var row = await db.EmailOutboxSet.SingleAsync(x => x.Id == id);
            Assert.Equal(expected, row.TrangThai);
            Assert.Equal(failures, row.SoLanThu);
            Assert.Equal(delivery, (await db.DonDatLichSet.SingleAsync(x => x.Id == row.DonDatLichId)).EmailDelivery);
            Assert.Equal(expected == EmailOutboxStatus.SENT, row.SentAt.HasValue);
        }
        Assert.Equal(failures == 5 ? 5 : failures + 1, calls);
        Assert.Equal(failures == 5, logs.Messages.Any(x => x.Contains("EmailOutboxDead")));
        Assert.All(logs.Messages, log => { Assert.DoesNotContain("SECRET", log); Assert.DoesNotContain("@example.test", log); });
    }

    [Fact]
    public async Task OldResult_DoesNotOverwriteDeliveryOfNewerPendingRow()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var id = await AddRow(fixture);
        var entered = Signal(); var release = Signal();
        using var services = Services(fixture, new Sender(async (_, _, ct) => { entered.SetResult(); await release.Task.WaitAsync(ct); }));
        using var worker = Worker(services, fixture.Clock);
        var run = worker.ProcessBatchAsync();
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await using (var db = fixture.Database.CreateContext())
        {
            var old = await db.EmailOutboxSet.SingleAsync(x => x.Id == id);
            db.EmailOutboxSet.Add(Row(old.DonDatLichId!.Value, fixture.Clock.UtcNow.AddHours(1)));
            await db.SaveChangesAsync();
        }
        release.SetResult();
        Assert.Equal(1, await run);
        await using (var db = fixture.Database.CreateContext())
        {
            Assert.Equal(EmailOutboxStatus.SENT, (await db.EmailOutboxSet.SingleAsync(x => x.Id == id)).TrangThai);
            Assert.Equal("QUEUED", (await db.DonDatLichSet.SingleAsync()).EmailDelivery);
        }
    }

    [Fact]
    public async Task TwoWorkers_ClaimTwentyRowsWithoutDuplicateSend()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        await AddRow(fixture, 20);
        var sent = new ConcurrentBag<string>();
        using var services = Services(fixture, new Sender((recipient, _, _) => { sent.Add(recipient); return Task.CompletedTask; }));
        using var a = Worker(services, fixture.Clock); using var b = Worker(services, fixture.Clock);
        var counts = await Task.WhenAll(a.ProcessBatchAsync(), b.ProcessBatchAsync());
        Assert.Equal(20, counts.Sum());
        Assert.Equal(20, sent.Count);
        Assert.Equal(20, sent.Distinct().Count());
        await using var db = fixture.Database.CreateContext();
        Assert.Equal(20, await db.EmailOutboxSet.CountAsync(x => x.TrangThai == EmailOutboxStatus.SENT));
    }

    [Fact]
    public async Task Claim_SkipsLockedRows_AndRecoversOnlyExpiredLeases()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var first = await AddRow(fixture, 5);
        await using (var db = fixture.Database.CreateContext())
        {
            var rows = await db.EmailOutboxSet.OrderBy(x => x.Id).ToListAsync();
            rows[1].TrangThai = EmailOutboxStatus.SENDING; rows[1].KhoaDen = Now.AddMinutes(-1);
            rows[2].TrangThai = EmailOutboxStatus.SENDING; rows[2].KhoaDen = Now.AddMinutes(1);
            rows[3].GuiLucSomNhat = Now.AddMinutes(1);
            rows[4].TrangThai = EmailOutboxStatus.DEAD;
            await db.SaveChangesAsync();
        }
        await using var locked = fixture.Database.CreateContext();
        await using var tx = await locked.Database.BeginTransactionAsync();
        await locked.Database.ExecuteSqlInterpolatedAsync($"SELECT id FROM email_outbox WHERE id = {first} FOR UPDATE");
        var sent = new ConcurrentBag<string>();
        using var services = Services(fixture, new Sender((recipient, _, _) => { sent.Add(recipient); return Task.CompletedTask; }));
        using var worker = Worker(services, fixture.Clock);
        Assert.Equal(1, await worker.ProcessBatchAsync().WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Single(sent);
        await tx.RollbackAsync();
        Assert.Equal(1, await worker.ProcessBatchAsync());
        await using var verify = fixture.Database.CreateContext();
        Assert.Equal(2, await verify.EmailOutboxSet.CountAsync(x => x.TrangThai == EmailOutboxStatus.SENT));
    }

    [Fact]
    public async Task SmtpRunsWithoutDatabaseLocks_CancellationLeavesLeaseRecoverable()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var id = await AddRow(fixture);
        var entered = Signal();
        using var services = Services(fixture, new Sender(async (_, _, ct) => { entered.SetResult(); await Task.Delay(Timeout.Infinite, ct); }));
        using var worker = Worker(services, fixture.Clock);
        using var cancellation = new CancellationTokenSource();
        var run = worker.ProcessBatchAsync(cancellation.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await using (var db = fixture.Database.CreateContext())
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlRawAsync("SELECT id FROM don_dat_lich FOR UPDATE NOWAIT");
            await db.Database.ExecuteSqlRawAsync("SELECT id FROM email_outbox FOR UPDATE NOWAIT");
            await tx.RollbackAsync();
        }
        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
        await using (var db = fixture.Database.CreateContext())
        {
            var row = await db.EmailOutboxSet.SingleAsync(x => x.Id == id);
            Assert.Equal(EmailOutboxStatus.SENDING, row.TrangThai);
            Assert.Equal(0, row.SoLanThu);
            Assert.Equal(Now.AddMinutes(2), row.KhoaDen);
        }
    }

    [Fact]
    public async Task TrackingResend_DoesNotUpdateAnyBookingDelivery()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        await using (var db = fixture.Database.CreateContext())
        {
            var booking = await fixture.AddBookingAsync(db);
            booking.EmailDelivery = "FAILED";
            db.EmailOutboxSet.Add(new EmailOutbox { Loai = "TRACKING_RESEND", NguoiNhan = booking.EmailSnapshot,
                Payload = System.Text.Json.JsonSerializer.Serialize(new PetSpa.Core.DTOs.Notification.EmailOutboxPayload { DanhSachMaDon = [booking.Id] }),
                GuiLucSomNhat = Now });
            await db.SaveChangesAsync();
        }
        var calls = 0;
        using var services = Services(fixture, new Sender((_, _, _) => { calls++; return Task.CompletedTask; }));
        using var worker = Worker(services, fixture.Clock);
        Assert.Equal(1, await worker.ProcessBatchAsync());
        Assert.Equal(1, calls);
        await using var verify = fixture.Database.CreateContext();
        Assert.Equal(EmailOutboxStatus.SENT, (await verify.EmailOutboxSet.SingleAsync()).TrangThai);
        Assert.Equal("FAILED", (await verify.DonDatLichSet.SingleAsync()).EmailDelivery);
    }

    [Fact]
    public async Task StaleLeaseOwner_CannotFinalizeAfterAnotherWorkerReclaims()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var id = await AddRow(fixture);
        var entered = Signal(); var release = Signal();
        using var oldServices = Services(fixture, new Sender(async (_, _, ct) =>
        { entered.SetResult(); await release.Task.WaitAsync(ct); throw new Exception("late failure"); }));
        using var oldWorker = Worker(oldServices, fixture.Clock);
        var oldRun = oldWorker.ProcessBatchAsync();
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        fixture.Clock.UtcNow = Now.AddMinutes(3);
        var newEntered = Signal(); var newRelease = Signal();
        using var services = Services(fixture, new Sender(async (_, _, ct) => { newEntered.SetResult(); await newRelease.Task.WaitAsync(ct); }));
        using var worker = Worker(services, fixture.Clock);
        var newRun = worker.ProcessBatchAsync();
        await newEntered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        release.SetResult();
        await oldRun;
        await using (var verify = fixture.Database.CreateContext())
        {
            var inFlight = await verify.EmailOutboxSet.SingleAsync(x => x.Id == id);
            Assert.Equal(EmailOutboxStatus.SENDING, inFlight.TrangThai);
            Assert.Equal(fixture.Clock.UtcNow.AddMinutes(2), inFlight.KhoaDen);
            Assert.Equal(0, inFlight.SoLanThu);
        }
        newRelease.SetResult();
        Assert.Equal(1, await newRun);
        await using var db = fixture.Database.CreateContext();
        var row = await db.EmailOutboxSet.SingleAsync(x => x.Id == id);
        Assert.Equal(EmailOutboxStatus.SENT, row.TrangThai);
        Assert.Equal(0, row.SoLanThu);
        Assert.Null(row.LoiCuoi);
        Assert.Equal("SENT", (await db.DonDatLichSet.SingleAsync()).EmailDelivery);
    }

    internal static ServiceProvider Services(FoundationFixture fixture, IOutboxEmailSender sender) => new ServiceCollection()
        .AddDbContext<PetSpaDbContext>(o => o.UseNpgsql(fixture.Database.ConnectionString))
        .AddSingleton(EmailTemplateRendererTests.Config).AddScoped<EmailTemplateRenderer>()
        .AddSingleton(sender).BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

    internal static EmailOutboxWorker Worker(ServiceProvider services, TimeProvider clock) => new(
        services.GetRequiredService<IServiceScopeFactory>(), EmailTemplateRendererTests.Config, clock, NullLogger<EmailOutboxWorker>.Instance);

    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal sealed class Sender(Func<string, RenderedEmail, CancellationToken, Task> send) : IOutboxEmailSender
    { public Task SendAsync(string recipient, RenderedEmail email, CancellationToken ct) => send(recipient, email, ct); }

    private sealed class CapturedLogs : ILogger<EmailOutboxWorker>
    {
        public List<string> Messages { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => true;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? exception, Func<TState, Exception?, string> format)
        { Assert.Null(exception); Messages.Add(format(state, exception)); }
    }

    internal static EmailOutbox Row(int bookingId, DateTimeOffset due) => new()
    { Loai = "BOOKING_CREATED", DonDatLichId = bookingId, NguoiNhan = "guest@example.test", GuiLucSomNhat = due, CreatedAt = Now };

    internal static async Task<int> AddRow(FoundationFixture fixture, int count = 1)
    {
        await using var db = fixture.Database.CreateContext();
        var booking = await fixture.AddBookingAsync(db);
        booking.EmailDelivery = "QUEUED";
        var rows = Enumerable.Range(0, count).Select(i => { var row = Row(booking.Id, Now); row.NguoiNhan = $"guest{i}@example.test"; return row; }).ToArray();
        db.EmailOutboxSet.AddRange(rows);
        await db.SaveChangesAsync();
        return rows[0].Id;
    }
}
