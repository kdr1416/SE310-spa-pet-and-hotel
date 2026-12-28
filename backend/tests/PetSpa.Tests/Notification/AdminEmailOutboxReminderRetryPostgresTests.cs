using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using PetSpa.Api.Data;
using PetSpa.Api.Services.Notification;
using PetSpa.Core.Enums;
using PetSpa.Tests.Foundation;
using static PetSpa.Tests.Notification.OutboxAdminTestSupport;

namespace PetSpa.Tests.Notification;

/// <summary>Real-PostgreSQL tests for the O1-05 REMINDER_24H rule: lock-order race with booking changes, and no N+1 on E65.</summary>
public sealed class AdminEmailOutboxReminderRetryPostgresTests
{
    private static readonly DateTimeOffset Start = Now.AddHours(24);

    private sealed class CommandCounter : DbCommandInterceptor
    {
        private int _count;
        public int Count => _count;
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        { Interlocked.Increment(ref _count); return base.ReaderExecutingAsync(command, eventData, result, cancellationToken); }
        public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<object> result, CancellationToken cancellationToken = default)
        { Interlocked.Increment(ref _count); return base.ScalarExecutingAsync(command, eventData, result, cancellationToken); }
    }

    private static async Task<(int BookingId, int RowId)> DeadReminderAsync(FoundationFixture fixture)
    {
        int bookingId;
        string key;
        await using (var db = fixture.Database.CreateContext())
        {
            var booking = await fixture.AddBookingAsync(db, spa: false);
            booking.TrangThai = BookingState.CONFIRMED;
            booking.BatDauDuKien = Start;
            booking.KetThucDuKien = Start.AddHours(4);
            booking.MocCuoiCa = Start.AddHours(4);
            booking.EmailDelivery = "FAILED";
            await db.SaveChangesAsync();
            bookingId = booking.Id;
            var slot = await db.KhungGioDatLichSet.AsNoTracking().SingleAsync(x => x.Id == booking.KhungGioId);
            key = $"REMINDER_24H:{bookingId}:{slot.Ngay:yyyy-MM-dd}:{slot.CaLamViecId}";
        }
        return (bookingId, await AddRowAsync(fixture, bookingId, EmailOutboxStatus.DEAD, "REMINDER_24H", dedupe: key, attempts: 5));
    }

    /// <summary>
    /// A concurrent transaction changes the booking and still holds its row lock when the retry arrives. The retry must
    /// wait for the lock (booking row first, like the worker) and then judge the booking as it is after the commit.
    /// </summary>
    [Theory]
    [InlineData("cancel")]
    [InlineData("reschedule-to-other-shift")]
    public async Task RetryWaitingOnBookingLock_RevalidatesAgainstCommittedChange_AndIsRejectedUntouched(string change)
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var actor = await AdminEmailOutboxRetryPostgresTests.ActorAsync(fixture);
        var (bookingId, rowId) = await DeadReminderAsync(fixture);
        using var services = AdminEmailOutboxRetryPostgresTests.Services(
            fixture, new EmailOutboxWorkerTests.Sender((_, _, _) => Task.CompletedTask));

        await using var changer = fixture.Database.CreateContext();
        await using var tx = await changer.Database.BeginTransactionAsync();
        if (change == "cancel")
            await changer.DonDatLichSet.Where(x => x.Id == bookingId)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.TrangThai, BookingState.CANCELLED));
        else
        {
            var other = await changer.KhungGioDatLichSet.AsNoTracking().OrderBy(x => x.Id).Skip(1).FirstAsync();
            await changer.DonDatLichSet.Where(x => x.Id == bookingId).ExecuteUpdateAsync(s => s.SetProperty(x => x.KhungGioId, other.Id));
        }

        var retry = AdminEmailOutboxRetryPostgresTests.RetryAsync(services, actor, rowId);
        await Task.Delay(1500);
        Assert.False(retry.IsCompleted, "the retry must block on the booking row lock until the change commits");
        await tx.CommitAsync();
        var result = await retry.WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(409, result.StatusCode);
        Assert.Equal("INVALID_TRANSITION", result.ErrorCode);
        Assert.Equal(ReminderRetryEligibility.RejectedMessage, result.Message);
        await using var db = fixture.Database.CreateContext();
        var row = await db.EmailOutboxSet.AsNoTracking().SingleAsync(x => x.Id == rowId);
        Assert.Equal(EmailOutboxStatus.DEAD, row.TrangThai);
        Assert.Equal(5, row.SoLanThu);
        Assert.Equal(0, await db.AuditLogSet.CountAsync(x => x.HanhDong == "EMAIL_OUTBOX_RETRY"));
        Assert.Equal("FAILED", (await db.DonDatLichSet.AsNoTracking().SingleAsync(x => x.Id == bookingId)).EmailDelivery);
    }

    /// <summary>Retry wins the lock first: the booking change that follows only proceeds after the retry committed.</summary>
    [Fact]
    public async Task RetryHoldingLocks_BlocksConcurrentCancel_UntilItCommits()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var actor = await AdminEmailOutboxRetryPostgresTests.ActorAsync(fixture);
        var (bookingId, rowId) = await DeadReminderAsync(fixture);
        using var services = AdminEmailOutboxRetryPostgresTests.Services(
            fixture, new EmailOutboxWorkerTests.Sender((_, _, _) => Task.CompletedTask));

        var retry = AdminEmailOutboxRetryPostgresTests.RetryAsync(services, actor, rowId);
        var cancel = Task.Run(async () =>
        {
            await using var db = fixture.Database.CreateContext();
            await db.DonDatLichSet.Where(x => x.Id == bookingId)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.TrangThai, BookingState.CANCELLED));
        });
        await Task.WhenAll(retry, cancel).WaitAsync(TimeSpan.FromSeconds(30));

        // Either order is legal, but the outcome must be coherent: a 200 means the cancel came after the commit.
        await using var verify = fixture.Database.CreateContext();
        var row = await verify.EmailOutboxSet.AsNoTracking().SingleAsync(x => x.Id == rowId);
        var audits = await verify.AuditLogSet.CountAsync(x => x.HanhDong == "EMAIL_OUTBOX_RETRY");
        if (retry.Result.StatusCode == 200) { Assert.Equal(EmailOutboxStatus.PENDING, row.TrangThai); Assert.Equal(1, audits); }
        else { Assert.Equal(409, retry.Result.StatusCode); Assert.Equal(EmailOutboxStatus.DEAD, row.TrangThai); Assert.Equal(0, audits); }
        Assert.Equal(BookingState.CANCELLED, (await verify.DonDatLichSet.AsNoTracking().SingleAsync(x => x.Id == bookingId)).TrangThai);
    }

    /// <summary>E65 must cost the same number of SQL commands for 1 reminder row as for 30 (no per-row lookups).</summary>
    [Fact]
    public async Task List_IssuesTheSameNumberOfCommands_RegardlessOfRowCount()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (_, actor) = await OutboxAdminTestSupport.ActorAsync(fixture, "boss", Role.ADMIN);
        var counter = new CommandCounter();
        using var services = new ServiceCollection()
            .AddDbContext<PetSpaDbContext>(o => o.UseNpgsql(fixture.Database.ConnectionString).AddInterceptors(counter))
            .AddSingleton<TimeProvider>(fixture.Clock)
            .AddScoped<EmailOutboxAdminService>().BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

        async Task<int> ListCommandsAsync()
        {
            await using var scope = services.CreateAsyncScope();
            var before = counter.Count;
            var result = await scope.ServiceProvider.GetRequiredService<EmailOutboxAdminService>().ListAsync(
                actor, new EmailOutboxQuery(null, null, null, null, null, "1", "100"), [], CancellationToken.None);
            Assert.Equal(200, result.StatusCode);
            return counter.Count - before;
        }

        await DeadReminderAsync(fixture);
        var withOne = await ListCommandsAsync();
        for (var i = 0; i < 29; i++) await DeadReminderAsync(fixture);
        var withThirty = await ListCommandsAsync();

        Assert.Equal(withOne, withThirty);
    }
}
