using FluentAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using PetSpa.Api.Data;
using PetSpa.Api.Services.Notification;
using PetSpa.Core.DTOs.Notification;
using PetSpa.Core.Enums;
using PetSpa.Core.Interfaces.Notification;
using PetSpa.Tests.Care;
using PetSpa.Tests.Foundation;

namespace PetSpa.Tests.Notification;

public sealed class ReminderSchedulerPostgresTests
{
    private sealed class ObservingOutbox(
        PetSpaDbContext db,
        TimeProvider clock,
        List<string?> deliveriesAtEnqueue) : IEmailOutbox
    {
        private readonly EmailOutboxService _inner = new(db, clock);

        public async Task<bool> EnqueueAsync(EnqueueEmailRequest request, CancellationToken cancellationToken = default)
        {
            if (request.DonDatLichId is int bookingId)
            {
                var currentDelivery = await db.DonDatLichSet.AsNoTracking()
                    .Where(x => x.Id == bookingId)
                    .Select(x => x.EmailDelivery)
                    .SingleAsync(cancellationToken);
                deliveriesAtEnqueue.Add(currentDelivery);
            }

            return await _inner.EnqueueAsync(request, cancellationToken);
        }
    }

    [Fact]
    public async Task EnqueueDueReminders_UsesRealOutbox_Deduplicates_HandlesShiftChange_AndSkipsCancelledOrEmptyEmail()
    {
        var baseNow = new DateTimeOffset(2035, 1, 1, 0, 0, 0, TimeSpan.Zero);
        await using var fixture = await FoundationTestSupport.CreateAsync(baseNow);
        var targetDate = new DateOnly(2035, 1, 2);

        int shift2SlotId;
        int bOpenBoundaryId;
        int bInWindowId;
        int bClosedBoundaryId;
        int bCancelledId;
        int bNoEmailId;

        await using (var db = fixture.Database.CreateContext())
        {
            var slot1 = await db.KhungGioDatLichSet.OrderBy(s => s.Id).FirstAsync();
            var slot2 = await db.KhungGioDatLichSet.OrderBy(s => s.Id).Skip(1).FirstAsync();
            slot1.TongSlot = Math.Max(slot1.TongSlot, 10);
            slot1.TranPhut = Math.Max(slot1.TranPhut, 600);
            await db.SaveChangesAsync();
            shift2SlotId = slot2.Id;

            async Task<int> MakeBookingAsync(BookingState state, int slotId, TimeSpan offset, string email = "guest@example.test")
            {
                var booking = await fixture.AddBookingAsync(db, spa: true, roomId: null, deposit: false);
                booking.TrangThai = state;
                booking.KhungGioId = slotId;
                booking.BatDauDuKien = baseNow.Add(offset);
                booking.KetThucDuKien = baseNow.Add(offset).AddHours(2);
                booking.MocCuoiCa = baseNow.Add(offset).AddHours(4);
                booking.EmailSnapshot = email;
                booking.EmailDelivery = string.IsNullOrWhiteSpace(email) ? null : "SENT";
                return booking.Id;
            }

            bOpenBoundaryId = await MakeBookingAsync(BookingState.CONFIRMED, slot1.Id, TimeSpan.FromHours(23));
            bInWindowId = await MakeBookingAsync(BookingState.CONFIRMED, slot1.Id, TimeSpan.FromHours(23) + TimeSpan.FromMinutes(1));
            bClosedBoundaryId = await MakeBookingAsync(BookingState.CONFIRMED, slot1.Id, TimeSpan.FromHours(25));
            bCancelledId = await MakeBookingAsync(BookingState.CANCELLED, slot1.Id, TimeSpan.FromHours(24));
            bNoEmailId = await MakeBookingAsync(BookingState.CONFIRMED, slot1.Id, TimeSpan.FromHours(24), "");
            await db.SaveChangesAsync();
        }

        using var scheduler = new ReminderScheduler(
            fixture.Host.Services.GetRequiredService<IServiceScopeFactory>(),
            new ConfigurationBuilder().Build(),
            fixture.Clock,
            NullLogger<ReminderScheduler>.Instance);

        (await scheduler.EnqueueDueRemindersAsync()).Should().Be(2);
        (await scheduler.EnqueueDueRemindersAsync()).Should().Be(0);

        await using (var db = fixture.Database.CreateContext())
        {
            var rows = await db.EmailOutboxSet.OrderBy(x => x.Id).ToListAsync();
            rows.Select(x => x.DonDatLichId).Should().BeEquivalentTo([bInWindowId, bClosedBoundaryId]);
            rows.Should().OnlyContain(x => x.Loai == "REMINDER_24H" && x.TrangThai == EmailOutboxStatus.PENDING);

            (await db.DonDatLichSet.SingleAsync(x => x.Id == bInWindowId)).EmailDelivery.Should().Be("QUEUED");
            (await db.DonDatLichSet.SingleAsync(x => x.Id == bOpenBoundaryId)).EmailDelivery.Should().Be("SENT");
            (await db.DonDatLichSet.SingleAsync(x => x.Id == bCancelledId)).EmailDelivery.Should().Be("SENT");
            (await db.DonDatLichSet.SingleAsync(x => x.Id == bNoEmailId)).EmailDelivery.Should().BeNull();

            // Reschedule bInWindow to shift 2 on same date -> new dedupe key creates 2nd reminder row
            var target = await db.DonDatLichSet.SingleAsync(x => x.Id == bInWindowId);
            target.KhungGioId = shift2SlotId;
            await db.SaveChangesAsync();
        }

        (await scheduler.EnqueueDueRemindersAsync()).Should().Be(1);

        await using var verifyDb = fixture.Database.CreateContext();
        var secondShiftRows = await verifyDb.EmailOutboxSet
            .Where(x => x.DonDatLichId == bInWindowId)
            .OrderBy(x => x.Id)
            .ToListAsync();
        secondShiftRows.Should().HaveCount(2);
        secondShiftRows.Select(x => x.DedupeKey).Should().OnlyHaveUniqueItems();
        _ = targetDate;
    }

    [Fact]
    public async Task EnqueueDueReminders_LocksBookingPerTransactionAndSkipsBookingCancelledDuringLockWait()
    {
        var baseNow = new DateTimeOffset(2035, 1, 1, 0, 0, 0, TimeSpan.Zero);
        await using var fixture = await FoundationTestSupport.CreateAsync(baseNow);

        int bookingId;
        await using (var db = fixture.Database.CreateContext())
        {
            var booking = await fixture.AddBookingAsync(db, spa: true, roomId: null, deposit: false);
            booking.TrangThai = BookingState.CONFIRMED;
            booking.BatDauDuKien = baseNow.AddHours(24);
            booking.KetThucDuKien = baseNow.AddHours(26);
            booking.MocCuoiCa = baseNow.AddHours(28);
            booking.EmailDelivery = "SENT";
            bookingId = booking.Id;
            await db.SaveChangesAsync();
        }

        using var scheduler = new ReminderScheduler(
            fixture.Host.Services.GetRequiredService<IServiceScopeFactory>(),
            new ConfigurationBuilder().Build(),
            fixture.Clock,
            NullLogger<ReminderScheduler>.Instance);

        await using var blocker = new NpgsqlConnection(fixture.Database.ConnectionString);
        await blocker.OpenAsync();
        await using var tx = await blocker.BeginTransactionAsync();
        await using (var lockCmd = new NpgsqlCommand("SELECT id FROM don_dat_lich WHERE id = $1 FOR UPDATE", blocker))
        {
            lockCmd.Parameters.AddWithValue(bookingId);
            await lockCmd.ExecuteNonQueryAsync();
        }

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var sweepTask = scheduler.EnqueueDueRemindersAsync(timeout.Token);
        await CareTestSupport.WaitForLockWaitersAsync(
            fixture.Database.ConnectionString, "%don_dat_lich%FOR UPDATE%", 1, timeout.Token);

        await using (var cancelCmd = new NpgsqlCommand(
            "UPDATE don_dat_lich SET trang_thai = 'CANCELLED', email_delivery = 'SENT' WHERE id = $1", blocker, tx))
        {
            cancelCmd.Parameters.AddWithValue(bookingId);
            await cancelCmd.ExecuteNonQueryAsync(timeout.Token);
        }

        await tx.CommitAsync(timeout.Token);

        var enqueued = await sweepTask;
        enqueued.Should().Be(0);

        await using var verifyDb = fixture.Database.CreateContext();
        (await verifyDb.EmailOutboxSet.CountAsync(x => x.DonDatLichId == bookingId && x.Loai == "REMINDER_24H")).Should().Be(0);
        (await verifyDb.DonDatLichSet.SingleAsync(x => x.Id == bookingId)).EmailDelivery.Should().Be("SENT");
    }

    [Fact]
    public async Task EnqueueDueReminders_UpdatesEmailDeliveryBeforeEnqueue_AndKeepsSentWhenDuplicateSweepRollsBack()
    {
        var baseNow = new DateTimeOffset(2035, 1, 1, 0, 0, 0, TimeSpan.Zero);
        await using var fixture = await FoundationTestSupport.CreateAsync(baseNow);

        int bookingId;
        await using (var db = fixture.Database.CreateContext())
        {
            var booking = await fixture.AddBookingAsync(db, spa: true, roomId: null, deposit: false);
            booking.TrangThai = BookingState.CONFIRMED;
            booking.BatDauDuKien = baseNow.AddHours(24);
            booking.KetThucDuKien = baseNow.AddHours(26);
            booking.MocCuoiCa = baseNow.AddHours(28);
            booking.EmailDelivery = null;
            bookingId = booking.Id;
            await db.SaveChangesAsync();
        }

        var deliveriesAtEnqueue = new List<string?>();
        using var observedHost = fixture.Host.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.Replace(ServiceDescriptor.Scoped<IEmailOutbox>(sp =>
                    new ObservingOutbox(
                        sp.GetRequiredService<PetSpaDbContext>(),
                        sp.GetRequiredService<TimeProvider>(),
                        deliveriesAtEnqueue)))));

        using var scheduler = new ReminderScheduler(
            observedHost.Services.GetRequiredService<IServiceScopeFactory>(),
            new ConfigurationBuilder().Build(),
            fixture.Clock,
            NullLogger<ReminderScheduler>.Instance);

        // First sweep: booking must already be marked QUEUED before EnqueueAsync runs (R1.2 last write)
        (await scheduler.EnqueueDueRemindersAsync()).Should().Be(1);
        deliveriesAtEnqueue.Should().Equal("QUEUED");

        await using (var db = fixture.Database.CreateContext())
        {
            var booking = await db.DonDatLichSet.SingleAsync(x => x.Id == bookingId);
            booking.EmailDelivery.Should().Be("QUEUED");
            booking.EmailDelivery = "SENT";
            await db.SaveChangesAsync();
        }

        // Duplicate sweep: EnqueueAsync returns false -> rollback leaves EmailDelivery = SENT and adds no row
        (await scheduler.EnqueueDueRemindersAsync()).Should().Be(0);
        deliveriesAtEnqueue.Should().Equal("QUEUED", "QUEUED");

        await using var verifyDb = fixture.Database.CreateContext();
        (await verifyDb.EmailOutboxSet.CountAsync(x => x.DonDatLichId == bookingId && x.Loai == "REMINDER_24H")).Should().Be(1);
        (await verifyDb.DonDatLichSet.AsNoTracking().SingleAsync(x => x.Id == bookingId)).EmailDelivery.Should().Be("SENT");
    }
}
