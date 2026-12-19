using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Billing;
using PetSpa.Core.DTOs.Scheduling;
using PetSpa.Tests.Foundation;

namespace PetSpa.Tests.Scheduling;

/// <summary>
/// PostgreSQL lock-ordering tests for the capacity admin writes (E34b, E56) against the booking flow (E04).
/// E04 locks khung_gio_dat_lich rows (ORDER BY id) first and loai_phong rows second. Each test plays the booking
/// side by hand: a transaction that already holds the E04 locks and has an uncommitted change. The admin request
/// must then WAIT for that transaction (pg_stat_activity shows a Lock waiter) and, once it commits, validate against
/// the committed state. Without the locks the admin request reads the stale committed state and succeeds.
/// </summary>
public sealed class AdminCapacityConcurrencyTests
{
    private static readonly DateTimeOffset BaseNow = new(2035, 1, 1, 1, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(20);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    [Fact]
    public async Task E34b_WaitsForBookingHoldingTheShiftSlotsThenRejectsCapacityBelowCommittedBookings()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(BaseNow);

        int shiftId;
        int slotId;
        ShiftWriteRequest shrink;
        await using (var db = fixture.Database.CreateContext())
        {
            var slot = await db.KhungGioDatLichSet.Include(k => k.CaLamViec).OrderBy(k => k.Id).FirstAsync();
            slotId = slot.Id;
            shiftId = slot.CaLamViecId;
            slot.SlotDaDat.Should().Be(0);
            slot.CaLamViec.SucChuaPet.Should().BeGreaterThan(3);
            // Same hours and name, capacity below the 5 seats the booking is about to commit.
            shrink = new ShiftWriteRequest
            {
                RequestId = Guid.NewGuid(), TenCa = slot.CaLamViec.TenCa, GioBatDau = slot.CaLamViec.GioBatDau,
                GioKetThuc = slot.CaLamViec.GioKetThuc, SucChuaPet = 3, TranPhut = slot.CaLamViec.TranPhut, DangHoatDong = true
            };
        }

        using var admin = await fixture.AdminClientAsync();

        // Booking side (E04): lock the slot row, then take one more seat, but do not commit yet.
        await using var booking = new NpgsqlConnection(fixture.Database.ConnectionString);
        await booking.OpenAsync();
        await using var bookingTx = await booking.BeginTransactionAsync();
        await ExecuteAsync(booking, bookingTx, $"SELECT id FROM khung_gio_dat_lich WHERE id = {slotId} ORDER BY id FOR UPDATE");
        await ExecuteAsync(booking, bookingTx, $"UPDATE khung_gio_dat_lich SET slot_da_dat = 5 WHERE id = {slotId}");

        // Admin side (E34b): shrink the shift capacity below the 5 seats the booking is about to commit.
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var request = admin.PutAsJsonAsync($"/api/admin/shifts/{shiftId}", shrink, JsonOptions, cts.Token);
        var committed = false;
        try
        {
            await AssertRequestIsBlockedOnLockAsync(fixture, request, "E34b did not wait for the booking's slot lock");

            await bookingTx.CommitAsync();
            committed = true;
            using var response = await request.WaitAsync(Deadline);

            response.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await response.Content.ReadFromJsonAsync<ApiResponse<ShiftDto>>(JsonOptions))!
                .ErrorCode.Should().Be("CAPACITY_EXCEEDED");
            await using var verify = fixture.Database.CreateContext();
            (await verify.CaLamViecSet.AsNoTracking().SingleAsync(s => s.Id == shiftId)).SucChuaPet.Should().BeGreaterThan(3);
            (await verify.KhungGioDatLichSet.AsNoTracking().SingleAsync(k => k.Id == slotId)).SlotDaDat.Should().Be(5);
        }
        finally
        {
            if (!committed) await bookingTx.RollbackAsync(CancellationToken.None);
            await cts.CancelAsync();
            try { using var _ = await request; } catch (OperationCanceledException) { }
        }
    }

    [Fact]
    public async Task E56_WaitsForHotelBookingHoldingRoomTypeLocksThenRejectsCheckoutDay()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(BaseNow);

        int roomTypeId;
        int slotId;
        await using (var db = fixture.Database.CreateContext())
        {
            roomTypeId = await db.LoaiPhongSet.OrderBy(r => r.Id).Select(r => r.Id).FirstAsync();
            slotId = await db.KhungGioDatLichSet.OrderBy(k => k.Id).Select(k => k.Id).FirstAsync();
        }

        using var admin = await fixture.AdminClientAsync();

        // Booking side (E04 order): slots first, loai_phong second, then insert a Hotel booking (uncommitted).
        await using var bookingDb = fixture.Database.CreateContext();
        await using var bookingTx = await bookingDb.Database.BeginTransactionAsync();
        await bookingDb.Database.ExecuteSqlInterpolatedAsync($"SELECT id FROM khung_gio_dat_lich WHERE id = {slotId} ORDER BY id FOR UPDATE");
        await bookingDb.Database.ExecuteSqlInterpolatedAsync($"SELECT id FROM loai_phong WHERE id = {roomTypeId} ORDER BY id FOR UPDATE");
        var hotel = await fixture.AddBookingAsync(bookingDb, spa: false, roomId: roomTypeId, deposit: false);
        var checkoutDay = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(hotel.KetThucDuKien, HcmZone).DateTime);

        // Admin side (E56): mark the checkout day as a holiday. The checkout day has no slot of its own, so the
        // only lock that can serialise this request with the booking is the loai_phong lock.
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var request = admin.PutAsJsonAsync($"/api/admin/holidays/{checkoutDay:yyyy-MM-dd}", new HolidayWriteRequest
        {
            RequestId = Guid.NewGuid(), NghiNhanKhach = true, LyDo = "Race với booking Hotel"
        }, JsonOptions, cts.Token);
        var committed = false;
        try
        {
            await AssertRequestIsBlockedOnLockAsync(fixture, request, "E56 did not wait for the booking's room type lock");

            await bookingTx.CommitAsync();
            committed = true;
            using var response = await request.WaitAsync(Deadline);

            response.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await response.Content.ReadFromJsonAsync<ApiResponse<HolidayDto>>(JsonOptions))!
                .ErrorCode.Should().Be("CAPACITY_EXCEEDED");
            await using var verify = fixture.Database.CreateContext();
            (await verify.NgayNghiSet.AnyAsync(h => h.Ngay == checkoutDay)).Should().BeFalse();
        }
        finally
        {
            if (!committed) await bookingTx.RollbackAsync(CancellationToken.None);
            await cts.CancelAsync();
            try { using var _ = await request; } catch (OperationCanceledException) { }
        }
    }

    private static readonly TimeZoneInfo HcmZone = OperatingSystem.IsWindows()
        ? TimeZoneInfo.FindSystemTimeZoneById("SE Asia Standard Time")
        : TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh");

    private static async Task ExecuteAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// Barrier: the admin request must still be pending AND PostgreSQL must report a backend waiting on a lock.
    /// If the request finishes first, it never waited for the booking transaction, which is the race being fixed.
    /// </summary>
    private static async Task AssertRequestIsBlockedOnLockAsync(
        FoundationFixture fixture, Task<HttpResponseMessage> request, string failureMessage)
    {
        await using var monitor = new NpgsqlConnection(fixture.Database.ConnectionString);
        await monitor.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock'", monitor);

        var deadline = DateTime.UtcNow + Deadline;
        while (DateTime.UtcNow < deadline)
        {
            request.IsCompleted.Should().BeFalse(failureMessage);
            if ((long)(await command.ExecuteScalarAsync())! > 0)
            {
                request.IsCompleted.Should().BeFalse(failureMessage);
                return;
            }

            await Task.Delay(20);
        }

        throw new TimeoutException("No backend was ever waiting on a lock: " + failureMessage);
    }
}
