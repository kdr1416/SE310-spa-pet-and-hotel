using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Billing;
using PetSpa.Core.DTOs.Scheduling;
using PetSpa.Core.Entities.Scheduling;
using PetSpa.Core.Enums;
using PetSpa.Tests.Foundation;

namespace PetSpa.Tests.Scheduling;

public sealed class AdminCapacityPostgresTests
{
    private static readonly DateTimeOffset BaseNow = new(2035, 1, 1, 1, 0, 0, TimeSpan.Zero);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    [Theory]
    [InlineData(false)]
    [InlineData(true)] // The shift is only the return shift of the booking.
    public async Task E34b_BlocksShiftTimeChangeOrDeactivationForHotelOnlyBookingWithoutSpaCounters(bool returnShift)
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(BaseNow);

        CaLamViec shift;
        int roomTypeId;
        await using (var db = fixture.Database.CreateContext())
        {
            roomTypeId = await db.LoaiPhongSet.OrderBy(r => r.Id).Select(r => r.Id).FirstAsync();

            var hotelOnly = await fixture.AddBookingAsync(db, spa: false, roomId: roomTypeId, deposit: false);
            hotelOnly.TrangThai = BookingState.CONFIRMED;
            var slot = await db.KhungGioDatLichSet.SingleAsync(k => k.Id == hotelOnly.KhungGioId);
            slot.SlotDaDat.Should().Be(0);
            slot.PhutDaGiu.Should().Be(0);
            shift = await db.CaLamViecSet.SingleAsync(s => returnShift ? s.Id != slot.CaLamViecId : s.Id == slot.CaLamViecId);
            if (returnShift)
                hotelOnly.CaTraId = await db.KhungGioDatLichSet.Where(k => k.CaLamViecId == shift.Id).Select(k => k.Id).SingleAsync();
            await db.SaveChangesAsync();
        }

        using var admin = await fixture.AdminClientAsync();

        var changeTime = await admin.PutAsJsonAsync($"/api/admin/shifts/{shift.Id}", new ShiftWriteRequest
        {
            RequestId = Guid.NewGuid(),
            TenCa = shift.TenCa,
            GioBatDau = shift.GioBatDau.AddMinutes(-30),
            GioKetThuc = shift.GioKetThuc.AddMinutes(-30),
            SucChuaPet = 10,
            TranPhut = 480,
            DangHoatDong = true
        }, JsonOptions);
        changeTime.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await changeTime.Content.ReadFromJsonAsync<ApiResponse<ShiftDto>>(JsonOptions))!
            .ErrorCode.Should().Be("CAPACITY_EXCEEDED");

        var deactivate = await admin.PutAsJsonAsync($"/api/admin/shifts/{shift.Id}", new ShiftWriteRequest
        {
            RequestId = Guid.NewGuid(),
            TenCa = shift.TenCa,
            GioBatDau = shift.GioBatDau,
            GioKetThuc = shift.GioKetThuc,
            SucChuaPet = 10,
            TranPhut = 480,
            DangHoatDong = false
        }, JsonOptions);
        deactivate.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await deactivate.Content.ReadFromJsonAsync<ApiResponse<ShiftDto>>(JsonOptions))!
            .ErrorCode.Should().Be("CAPACITY_EXCEEDED");
    }

    [Fact]
    public async Task E33_CountsSameDayStays_ButNotThePetReleasedOnItsIntakeDay()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(BaseNow);
        int roomTypeId;
        await using (var db = fixture.Database.CreateContext())
        {
            roomTypeId = await db.LoaiPhongSet.OrderBy(r => r.Id).Select(r => r.Id).FirstAsync();
            for (var i = 0; i < 3; i++)
            {
                var booking = await fixture.AddBookingAsync(db, spa: false, roomId: roomTypeId, deposit: false);
                booking.TrangThai = BookingState.IN_PROGRESS;
                booking.KetThucDuKien = booking.MocCuoiCa;
                var pet = booking.ChiTietDonDonDatLichItems.Single();
                pet.SoDemChot = 0;
                if (i > 0) continue;
                pet.TrangThaiChamSoc = PetCareState.CANCELLED;
                pet.CheckInAt = BaseNow;
                pet.TraLaiAt = BaseNow;
                pet.SoDemDaO = 0;
            }
            await db.SaveChangesAsync();
        }

        using var admin = await fixture.AdminClientAsync();
        foreach (var (rooms, status) in new[] { (1, HttpStatusCode.Conflict), (2, HttpStatusCode.OK) })
            (await admin.PatchAsJsonAsync($"/api/admin/room-types/{roomTypeId}",
                new { requestId = Guid.NewGuid(), soLuongPhong = rooms }, JsonOptions)).StatusCode.Should().Be(status);
    }

    [Fact]
    public async Task E33_E34a_E34c_E56_EnforceCapacityGuardsHolidayChecksAndIdempotencyOnPostgres()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(BaseNow);

        int shiftId;
        int roomTypeId;
        DateOnly intakeDay;
        DateOnly checkoutDay;
        DateOnly stayThroughDay;

        await using (var db = fixture.Database.CreateContext())
        {
            var shift = await db.CaLamViecSet.OrderBy(s => s.Id).FirstAsync();
            shiftId = shift.Id;
            roomTypeId = await db.LoaiPhongSet.OrderBy(r => r.Id).Select(r => r.Id).FirstAsync();

            var hotelBooking = await fixture.AddBookingAsync(db, spa: true, roomId: roomTypeId, deposit: false);
            hotelBooking.TrangThai = BookingState.CONFIRMED;
            // Extend hotel stay to 2 nights so day+1 is stay-through and day+2 is checkout.
            hotelBooking.KetThucDuKien = hotelBooking.BatDauDuKien.AddDays(2);
            hotelBooking.ChiTietDonDonDatLichItems.Single().SoDemChot = 2;

            var slot = await db.KhungGioDatLichSet.SingleAsync(k => k.Id == hotelBooking.KhungGioId);
            slot.SlotDaDat = 2;
            slot.PhutDaGiu = 120;
            intakeDay = slot.Ngay;
            stayThroughDay = intakeDay.AddDays(1);
            checkoutDay = intakeDay.AddDays(2);

            await db.SaveChangesAsync();
        }

        using var admin = await fixture.AdminClientAsync();

        // E34a read
        var settings = await admin.GetAsync("/api/admin/capacity-settings");
        settings.StatusCode.Should().Be(HttpStatusCode.OK);

        // E33 room patch idempotency & conflict
        var roomReq = Guid.NewGuid();
        var roomBody = new { requestId = roomReq, soLuongPhong = 3 };
        (await admin.PatchAsJsonAsync($"/api/admin/room-types/{roomTypeId}", roomBody, JsonOptions))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await admin.PatchAsJsonAsync($"/api/admin/room-types/{roomTypeId}", roomBody, JsonOptions))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await admin.PatchAsJsonAsync($"/api/admin/room-types/{roomTypeId}", new { requestId = roomReq, soLuongPhong = 4 }, JsonOptions))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);

        // E34c blocks reducing slot below held counters
        var lowSlot = await admin.PutAsJsonAsync($"/api/admin/slots/{intakeDay:yyyy-MM-dd}/{shiftId}", new SlotWriteRequest
        {
            RequestId = Guid.NewGuid(), MoNhanKhach = true, TongSlot = 1, TranPhut = 200
        }, JsonOptions);
        lowSlot.StatusCode.Should().Be(HttpStatusCode.Conflict);

        // E56 blocks holiday on intake or checkout day, allows stay-through day (D17)
        (await admin.PutAsJsonAsync($"/api/admin/holidays/{intakeDay:yyyy-MM-dd}", new HolidayWriteRequest
        {
            RequestId = Guid.NewGuid(), NghiNhanKhach = true, LyDo = "Ngày nhận"
        }, JsonOptions)).StatusCode.Should().Be(HttpStatusCode.Conflict);

        (await admin.PutAsJsonAsync($"/api/admin/holidays/{checkoutDay:yyyy-MM-dd}", new HolidayWriteRequest
        {
            RequestId = Guid.NewGuid(), NghiNhanKhach = true, LyDo = "Ngày trả"
        }, JsonOptions)).StatusCode.Should().Be(HttpStatusCode.Conflict);

        var holidayReq = Guid.NewGuid();
        var holidayBody = new HolidayWriteRequest
        {
            RequestId = holidayReq, NghiNhanKhach = true, LyDo = "Nghỉ lễ giữa kỳ lưu trú"
        };
        (await admin.PutAsJsonAsync($"/api/admin/holidays/{stayThroughDay:yyyy-MM-dd}", holidayBody, JsonOptions))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await admin.PutAsJsonAsync($"/api/admin/holidays/{stayThroughDay:yyyy-MM-dd}", holidayBody, JsonOptions))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await admin.PutAsJsonAsync($"/api/admin/holidays/{stayThroughDay:yyyy-MM-dd}", new HolidayWriteRequest
        {
            RequestId = holidayReq, NghiNhanKhach = false, LyDo = "Khác"
        }, JsonOptions)).StatusCode.Should().Be(HttpStatusCode.Conflict);

        // E34c blocks opening a slot for intake on a marked holiday
        var openHolidaySlot = await admin.PutAsJsonAsync($"/api/admin/slots/{stayThroughDay:yyyy-MM-dd}/{shiftId}", new SlotWriteRequest
        {
            RequestId = Guid.NewGuid(), MoNhanKhach = true, TongSlot = 5, TranPhut = 240
        }, JsonOptions);
        openHolidaySlot.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await openHolidaySlot.Content.ReadFromJsonAsync<ApiResponse<SlotDto>>(JsonOptions))!
            .ErrorCode.Should().Be("CAPACITY_EXCEEDED");
    }
}
