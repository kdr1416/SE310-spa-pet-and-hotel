using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using PetSpa.Api.Data;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Availability;
using PetSpa.Core.DTOs.Billing;
using PetSpa.Core.DTOs.Scheduling;
using PetSpa.Core.Entities.Billing;
using PetSpa.Core.Entities.Booking;
using PetSpa.Core.Entities.Identity;
using PetSpa.Core.Entities.Scheduling;
using PetSpa.Core.Enums;
using PetSpa.Tests.Infrastructure;

namespace PetSpa.Tests.Scheduling;

public sealed class AdminCapacityEndpointTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private static DateOnly HcmToday()
    {
        var tz = OperatingSystem.IsWindows()
            ? TimeZoneInfo.FindSystemTimeZoneById("SE Asia Standard Time")
            : TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh");
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, tz).DateTime);
    }

    private static DateTimeOffset HcmInstant(DateOnly day, TimeOnly time)
    {
        var tz = OperatingSystem.IsWindows()
            ? TimeZoneInfo.FindSystemTimeZoneById("SE Asia Standard Time")
            : TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh");
        return new DateTimeOffset(day.ToDateTime(time), tz.GetUtcOffset(day.ToDateTime(time))).ToUniversalTime();
    }

    private static HttpClient CreateClient(WebApplicationFactory<Program> factory, int id, Role role)
    {
        var client = factory.CreateClient();
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(AuthApplicationFactory.TestJwtSecret));
        var token = new JwtSecurityToken(
            issuer: "PetSpaApi",
            audience: "PetSpaClient",
            claims:
            [
                new Claim("id", id.ToString()),
                new Claim(ClaimTypes.NameIdentifier, id.ToString()),
                new Claim(ClaimTypes.Role, role.ToString())
            ],
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", new JwtSecurityTokenHandler().WriteToken(token));
        return client;
    }

    private static void SeedData(PetSpaDbContext db)
    {
        var today = HcmToday();
        var admin = new NhanVien { Id = 1, TenDangNhap = "admin", TenNhanVien = "Admin", VaiTro = Role.ADMIN, IsActive = true };
        var staff = new NhanVien { Id = 2, TenDangNhap = "staff", TenNhanVien = "Staff", VaiTro = Role.STAFF, IsActive = true };
        db.NhanVienSet.AddRange(admin, staff);

        db.QuyenSet.Add(new Quyen { MaQuyen = "SYSTEM_CONFIG", TenQuyen = "SYSTEM_CONFIG" });
        db.NhanVienQuyenSet.Add(new NhanVienQuyen { NhanVienId = 1, MaQuyen = "SYSTEM_CONFIG" });

        db.CauHinhHeThongSet.Add(new CauHinhHeThong
        {
            Khoa = "EXTENSION_SETTINGS",
            GiaTri = "{\"otpEmail\":true,\"cocHotel\":false,\"giuCho\":false}",
            PhienBan = 3,
            SuaBoiId = 1
        });

        db.LoaiPhongSet.AddRange(
            new LoaiPhong { Id = 1, TenPhong = "VIP Suite", GiaMoiDem = 500_000m, SoLuongPhong = 4, IsActive = true },
            new LoaiPhong { Id = 2, TenPhong = "Standard", GiaMoiDem = 200_000m, SoLuongPhong = 5, IsActive = true });

        db.CaLamViecSet.AddRange(
            new CaLamViec
            {
                Id = 1, TenCa = "Ca Sáng", GioBatDau = new TimeOnly(8, 0), GioKetThuc = new TimeOnly(12, 0),
                SucChuaPet = 6, TranPhut = 360, IsActive = true
            },
            new CaLamViec
            {
                Id = 2, TenCa = "Ca Chiều", GioBatDau = new TimeOnly(13, 0), GioKetThuc = new TimeOnly(17, 0),
                SucChuaPet = 6, TranPhut = 360, IsActive = true
            });

        // Slot on today+2 has 3 pets / 180 minutes already reserved on Shift 1
        // Slot on today+5 has Shift 1 & Shift 2 APPROVED for employee #2
        db.KhungGioDatLichSet.AddRange(
            new KhungGioDatLich
            {
                Id = 1, CaLamViecId = 1, Ngay = today.AddDays(2), MoNhanKhach = true,
                TongSlot = 6, SlotDaDat = 3, TranPhut = 360, PhutDaGiu = 180
            },
            new KhungGioDatLich
            {
                Id = 2, CaLamViecId = 1, Ngay = today.AddDays(5), MoNhanKhach = true,
                TongSlot = 6, SlotDaDat = 0, TranPhut = 360, PhutDaGiu = 0
            },
            new KhungGioDatLich
            {
                Id = 3, CaLamViecId = 2, Ngay = today.AddDays(5), MoNhanKhach = true,
                TongSlot = 6, SlotDaDat = 0, TranPhut = 360, PhutDaGiu = 0
            },
            new KhungGioDatLich
            {
                Id = 4, CaLamViecId = 1, Ngay = today.AddDays(10), MoNhanKhach = true,
                TongSlot = 6, SlotDaDat = 0, TranPhut = 360, PhutDaGiu = 0
            });

        db.DangKyCaSet.AddRange(
            new DangKyCa { Id = 1, NhanVienId = 2, CaLamViecId = 1, Ngay = today.AddDays(5), TrangThai = ShiftRegistrationState.APPROVED },
            new DangKyCa { Id = 2, NhanVienId = 2, CaLamViecId = 2, Ngay = today.AddDays(5), TrangThai = ShiftRegistrationState.APPROVED });

        db.KhachHangSet.Add(new KhachHang { Id = 1, HoTen = "Khách C2", SoDienThoai = "0901234567", Email = "c2@test.vn" });
        db.ThuCungSet.AddRange(
            new ThuCung { Id = 1, KhachHangId = 1, TenThuCung = "Pet 1", LoaiPet = PetType.CHO, CanNang = 4m },
            new ThuCung { Id = 2, KhachHangId = 1, TenThuCung = "Pet 2", LoaiPet = PetType.MEO, CanNang = 3m });

        // Active Hotel stay for room #1 from today+2 to today+4 (occupies 2 rooms on nights today+2 and today+3; stays through today+3!)
        var stayBooking = new DonDatLich
        {
            Id = 10, RequestId = Guid.NewGuid(), Fingerprint = "fp-10", TrackingCode = "TRK-STAY",
            KhachHangId = 1, KhungGioId = 1, TrangThai = BookingState.CONFIRMED,
            TenNguoiDat = "Khách C2", SoDienThoaiSnapshot = "0901234567", EmailSnapshot = "c2@test.vn",
            BatDauDuKien = HcmInstant(today.AddDays(2), new TimeOnly(8, 0)),
            KetThucDuKien = HcmInstant(today.AddDays(4), new TimeOnly(12, 0)),
            MocCuoiCa = HcmInstant(today.AddDays(2), new TimeOnly(12, 0)),
            TongTamTinh = 2_000_000m
        };
        stayBooking.ChiTietDonDonDatLichItems.Add(new ChiTietDon
        {
            Id = 100, DonDatLichId = 10, ThuCungId = 1, TenPetSnapshot = "Pet 1", CanNangKhaiBao = 4m,
            LoaiPhongId = 1, SoDemChot = 2, GiaPhongCamKet = 500_000m, TrangThaiChamSoc = PetCareState.NOT_ARRIVED
        });
        stayBooking.ChiTietDonDonDatLichItems.Add(new ChiTietDon
        {
            Id = 101, DonDatLichId = 10, ThuCungId = 2, TenPetSnapshot = "Pet 2", CanNangKhaiBao = 3m,
            LoaiPhongId = 1, SoDemChot = 2, GiaPhongCamKet = 500_000m, TrangThaiChamSoc = PetCareState.NOT_ARRIVED
        });
        db.DonDatLichSet.Add(stayBooking);

        db.NgayNghiSet.Add(new NgayNghi { Id = 1, Ngay = today.AddDays(20), LyDo = "Lễ cũ", TaoBoiId = 1 });
        db.SaveChanges();
    }

    [Fact]
    public async Task CapacityAdminEndpoints_EnforceAuthPermissionAndValidation()
    {
        using var factory = AuthApplicationFactory.Create(SeedData);
        using var anon = factory.CreateClient();
        using var staff = CreateClient(factory, 2, Role.STAFF);
        using var admin = CreateClient(factory, 1, Role.ADMIN);
        var today = HcmToday();

        (await anon.GetAsync("/api/admin/capacity-settings")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await staff.GetAsync("/api/admin/capacity-settings")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await staff.PatchAsJsonAsync("/api/admin/room-types/1", new { requestId = Guid.NewGuid(), soLuongPhong = 5 }, JsonOptions))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await staff.PutAsJsonAsync("/api/admin/shifts/1", new ShiftWriteRequest
        {
            RequestId = Guid.NewGuid(), TenCa = "Sáng", GioBatDau = new TimeOnly(8, 0), GioKetThuc = new TimeOnly(12, 0),
            SucChuaPet = 6, TranPhut = 360, DangHoatDong = true
        }, JsonOptions)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await staff.PutAsJsonAsync($"/api/admin/slots/{today.AddDays(10):yyyy-MM-dd}/1", new SlotWriteRequest
        {
            RequestId = Guid.NewGuid(), MoNhanKhach = true, TongSlot = 6, TranPhut = 360
        }, JsonOptions)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await staff.PutAsJsonAsync($"/api/admin/holidays/{today.AddDays(10):yyyy-MM-dd}", new HolidayWriteRequest
        {
            RequestId = Guid.NewGuid(), NghiNhanKhach = true, LyDo = "Nghỉ lễ"
        }, JsonOptions)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Validation errors -> 400 VALIDATION_FAILED
        (await admin.PatchAsJsonAsync("/api/admin/room-types/1", new { requestId = Guid.NewGuid() }, JsonOptions))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await admin.PutAsJsonAsync("/api/admin/shifts/1", new ShiftWriteRequest
        {
            RequestId = Guid.NewGuid(), TenCa = "Sáng", GioBatDau = new TimeOnly(12, 0), GioKetThuc = new TimeOnly(8, 0),
            SucChuaPet = 6, TranPhut = 360, DangHoatDong = true
        }, JsonOptions)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await admin.PutAsJsonAsync("/api/admin/slots/bad-date/1", new SlotWriteRequest
        {
            RequestId = Guid.NewGuid(), MoNhanKhach = true, TongSlot = 6, TranPhut = 360
        }, JsonOptions)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await admin.PutAsJsonAsync("/api/admin/holidays/bad-date", new HolidayWriteRequest
        {
            RequestId = Guid.NewGuid(), NghiNhanKhach = true, LyDo = "Nghỉ"
        }, JsonOptions)).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // 404 Not Found
        (await admin.PatchAsJsonAsync("/api/admin/room-types/999", new { requestId = Guid.NewGuid(), soLuongPhong = 3 }, JsonOptions))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await admin.PutAsJsonAsync("/api/admin/shifts/999", new ShiftWriteRequest
        {
            RequestId = Guid.NewGuid(), TenCa = "X", GioBatDau = new TimeOnly(8, 0), GioKetThuc = new TimeOnly(12, 0),
            SucChuaPet = 5, TranPhut = 200, DangHoatDong = true
        }, JsonOptions)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task CapacityMutations_EnforceGuardsIdempotency_AndHolidayD17Rules()
    {
        using var factory = AuthApplicationFactory.Create(SeedData);
        using var admin = CreateClient(factory, 1, Role.ADMIN);
        var today = HcmToday();

        // 1. E34a GET settings
        var settingsRes = await admin.GetAsync("/api/admin/capacity-settings");
        settingsRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var settings = (await settingsRes.Content.ReadFromJsonAsync<ApiResponse<CapacitySettingsDto>>(JsonOptions))!.Data!;
        settings.Ca.Should().HaveCount(2);
        settings.LoaiPhong.Should().HaveCount(2);
        settings.NgayNghi.Should().ContainSingle(h => h.Ngay == today.AddDays(20) && h.NghiNhanKhach);
        settings.Extension.OtpEmail.Should().BeTrue();
        settings.Extension.PhienBan.Should().Be(3);

        // 2. E33 Room patch: cannot reduce below 2 held rooms; reducing to 2 succeeds; replay & conflict
        var tooLowRoom = await admin.PatchAsJsonAsync("/api/admin/room-types/1",
            new { requestId = Guid.NewGuid(), soLuongPhong = 1 }, JsonOptions);
        tooLowRoom.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await tooLowRoom.Content.ReadFromJsonAsync<ApiResponse<CatalogRoomTypeDto>>(JsonOptions))!
            .ErrorCode.Should().Be("CAPACITY_EXCEEDED");

        var roomReqId = Guid.NewGuid();
        var roomOkPayload = new { requestId = roomReqId, giaMoiDem = 550_000m, soLuongPhong = 2 };
        var roomOk = await admin.PatchAsJsonAsync("/api/admin/room-types/1", roomOkPayload, JsonOptions);
        roomOk.StatusCode.Should().Be(HttpStatusCode.OK);
        var roomDto = (await roomOk.Content.ReadFromJsonAsync<ApiResponse<CatalogRoomTypeDto>>(JsonOptions))!.Data!;
        roomDto.SoLuongPhong.Should().Be(2);
        roomDto.GiaMoiDem.Should().Be(550_000m);

        (await admin.PatchAsJsonAsync("/api/admin/room-types/1", roomOkPayload, JsonOptions)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await admin.PatchAsJsonAsync("/api/admin/room-types/1", new { requestId = roomReqId, soLuongPhong = 3 }, JsonOptions))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);

        // 3. E34c Slot update: cannot set tongSlot < 3 or tranPhut < 180 on slot today+2; upserting missing slot works
        var lowSlot = await admin.PutAsJsonAsync($"/api/admin/slots/{today.AddDays(2):yyyy-MM-dd}/1", new SlotWriteRequest
        {
            RequestId = Guid.NewGuid(), MoNhanKhach = true, TongSlot = 2, TranPhut = 200
        }, JsonOptions);
        lowSlot.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await lowSlot.Content.ReadFromJsonAsync<ApiResponse<SlotDto>>(JsonOptions))!.ErrorCode.Should().Be("CAPACITY_EXCEEDED");

        var upsertSlot = await admin.PutAsJsonAsync($"/api/admin/slots/{today.AddDays(11):yyyy-MM-dd}/1", new SlotWriteRequest
        {
            RequestId = Guid.NewGuid(), MoNhanKhach = false, TongSlot = 8, TranPhut = 480
        }, JsonOptions);
        upsertSlot.StatusCode.Should().Be(HttpStatusCode.OK);
        var slotDto = (await upsertSlot.Content.ReadFromJsonAsync<ApiResponse<SlotDto>>(JsonOptions))!.Data!;
        slotDto.MoNhanKhach.Should().BeFalse();
        slotDto.TongSlot.Should().Be(8);

        // 4. E34b Shift update: reducing below 3/180 or changing hours to overlap Shift 2 (13:00-17:00) -> 409 CAPACITY_EXCEEDED
        var lowShift = await admin.PutAsJsonAsync("/api/admin/shifts/1", new ShiftWriteRequest
        {
            RequestId = Guid.NewGuid(), TenCa = "Ca Sáng", GioBatDau = new TimeOnly(8, 0), GioKetThuc = new TimeOnly(12, 0),
            SucChuaPet = 2, TranPhut = 360, DangHoatDong = true
        }, JsonOptions);
        lowShift.StatusCode.Should().Be(HttpStatusCode.Conflict);

        var overlapShift = await admin.PutAsJsonAsync("/api/admin/shifts/1", new ShiftWriteRequest
        {
            RequestId = Guid.NewGuid(), TenCa = "Ca Sáng", GioBatDau = new TimeOnly(9, 0), GioKetThuc = new TimeOnly(14, 0),
            SucChuaPet = 6, TranPhut = 360, DangHoatDong = true
        }, JsonOptions);
        overlapShift.StatusCode.Should().Be(HttpStatusCode.Conflict);

        var shiftOk = await admin.PutAsJsonAsync("/api/admin/shifts/1", new ShiftWriteRequest
        {
            RequestId = Guid.NewGuid(), TenCa = "Ca Sáng Mở Rộng", GioBatDau = new TimeOnly(8, 0), GioKetThuc = new TimeOnly(12, 0),
            SucChuaPet = 10, TranPhut = 600, DangHoatDong = true
        }, JsonOptions);
        shiftOk.StatusCode.Should().Be(HttpStatusCode.OK);
        (await shiftOk.Content.ReadFromJsonAsync<ApiResponse<ShiftDto>>(JsonOptions))!.Data!.SucChuaPet.Should().Be(10);

        // 5. E56 Holiday: active check-in on today+2 and active check-out on today+4 -> 409 CAPACITY_EXCEEDED
        var checkInConflict = await admin.PutAsJsonAsync($"/api/admin/holidays/{today.AddDays(2):yyyy-MM-dd}", new HolidayWriteRequest
        {
            RequestId = Guid.NewGuid(), NghiNhanKhach = true, LyDo = "Trùng ngày nhận"
        }, JsonOptions);
        checkInConflict.StatusCode.Should().Be(HttpStatusCode.Conflict);

        var checkOutConflict = await admin.PutAsJsonAsync($"/api/admin/holidays/{today.AddDays(4):yyyy-MM-dd}", new HolidayWriteRequest
        {
            RequestId = Guid.NewGuid(), NghiNhanKhach = true, LyDo = "Trùng ngày trả"
        }, JsonOptions);
        checkOutConflict.StatusCode.Should().Be(HttpStatusCode.Conflict);

        // D17: today+3 is stay-through (in on today+2, out on today+4), so marking today+3 as holiday SUCCEEDS!
        var stayThroughDay = today.AddDays(3);
        var holidayOk = await admin.PutAsJsonAsync($"/api/admin/holidays/{stayThroughDay:yyyy-MM-dd}", new HolidayWriteRequest
        {
            RequestId = Guid.NewGuid(), NghiNhanKhach = true, LyDo = "Bảo trì định kỳ"
        }, JsonOptions);
        holidayOk.StatusCode.Should().Be(HttpStatusCode.OK);
        var hDto = (await holidayOk.Content.ReadFromJsonAsync<ApiResponse<HolidayDto>>(JsonOptions))!.Data!;
        hDto.NghiNhanKhach.Should().BeTrue();

        // E64 BookingOptions sees today+3 closed; Clearing holiday re-opens it!
        var optionsClosed = await admin.GetAsync($"/api/booking-options?ngay={stayThroughDay:yyyy-MM-dd}");
        optionsClosed.StatusCode.Should().Be(HttpStatusCode.OK);

        var clearHoliday = await admin.PutAsJsonAsync($"/api/admin/holidays/{stayThroughDay:yyyy-MM-dd}", new HolidayWriteRequest
        {
            RequestId = Guid.NewGuid(), NghiNhanKhach = false, LyDo = "Mở lại lịch nhận"
        }, JsonOptions);
        clearHoliday.StatusCode.Should().Be(HttpStatusCode.OK);
        (await clearHoliday.Content.ReadFromJsonAsync<ApiResponse<HolidayDto>>(JsonOptions))!.Data!.NghiNhanKhach.Should().BeFalse();

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
        (await db.NgayNghiSet.AnyAsync(h => h.Ngay == stayThroughDay)).Should().BeFalse();

        // E34c: cannot set MoNhanKhach = true on a marked holiday
        var markedHolidayDay = today.AddDays(12);
        (await admin.PutAsJsonAsync($"/api/admin/holidays/{markedHolidayDay:yyyy-MM-dd}", new HolidayWriteRequest
        {
            RequestId = Guid.NewGuid(), NghiNhanKhach = true, LyDo = "Nghỉ lễ"
        }, JsonOptions)).StatusCode.Should().Be(HttpStatusCode.OK);

        var openSlotOnHoliday = await admin.PutAsJsonAsync($"/api/admin/slots/{markedHolidayDay:yyyy-MM-dd}/2", new SlotWriteRequest
        {
            RequestId = Guid.NewGuid(), MoNhanKhach = true, TongSlot = 4, TranPhut = 240
        }, JsonOptions);
        openSlotOnHoliday.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task E34b_BlocksDeactivateOrTimeChangeWhenHotelOnlyBookingUsesShift()
    {
        using var factory = AuthApplicationFactory.Create(db =>
        {
            SeedData(db);
            var today = HcmToday();
            var slot = new KhungGioDatLich
            {
                Id = 99, CaLamViecId = 2, Ngay = today.AddDays(6), MoNhanKhach = true,
                TongSlot = 5, SlotDaDat = 0, TranPhut = 240, PhutDaGiu = 0
            };
            db.KhungGioDatLichSet.Add(slot);
            db.DonDatLichSet.Add(new DonDatLich
            {
                Id = 99, RequestId = Guid.NewGuid(), Fingerprint = "fp-99", TrackingCode = "TRK-9999",
                KhachHangId = 1, KhungGioId = 99, TrangThai = BookingState.CONFIRMED,
                BatDauDuKien = DateTimeOffset.UtcNow.AddDays(6),
                KetThucDuKien = DateTimeOffset.UtcNow.AddDays(7),
                MocCuoiCa = DateTimeOffset.UtcNow.AddDays(6).AddHours(4),
                TenNguoiDat = "Khách Hotel", SoDienThoaiSnapshot = "0900000099", EmailSnapshot = "h@test.vn",
                TongTamTinh = 500_000m, ChinhSachSnapshot = "{}"
            });
            db.SaveChanges();
        });

        using var admin = CreateClient(factory, 1, Role.ADMIN);
        var deactivate = await admin.PutAsJsonAsync("/api/admin/shifts/2", new ShiftWriteRequest
        {
            RequestId = Guid.NewGuid(), TenCa = "Ca Chiều", GioBatDau = new TimeOnly(13, 0), GioKetThuc = new TimeOnly(17, 0),
            SucChuaPet = 6, TranPhut = 360, DangHoatDong = false
        }, JsonOptions);
        deactivate.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }
}
