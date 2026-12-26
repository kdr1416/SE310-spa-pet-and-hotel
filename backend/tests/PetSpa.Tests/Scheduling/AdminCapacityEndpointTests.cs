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

    private static async Task<int> AuditCountAsync(WebApplicationFactory<Program> factory, Guid requestId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
        return await db.AuditLogSet.CountAsync(a => a.RequestId == requestId);
    }

    private static async Task<PetSpa.Core.DTOs.Booking.BookingShiftOption> GetShiftOptionAsync(HttpClient client, DateOnly day, int shiftId)
    {
        var response = await client.GetAsync($"/api/booking-options?ngay={day:yyyy-MM-dd}");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = (await response.Content.ReadFromJsonAsync<ApiResponse<PetSpa.Core.DTOs.Booking.BookingOptions>>(JsonOptions))!.Data!;
        return body.Ca.Single(c => c.MaCa == shiftId);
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
        var tooLowRoomReq = Guid.NewGuid();
        var tooLowRoom = await admin.PatchAsJsonAsync("/api/admin/room-types/1",
            new { requestId = tooLowRoomReq, soLuongPhong = 1 }, JsonOptions);
        tooLowRoom.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await AuditCountAsync(factory, tooLowRoomReq)).Should().Be(0, "a rejected mutation must not write an audit row");
        (await tooLowRoom.Content.ReadFromJsonAsync<ApiResponse<CatalogRoomTypeDto>>(JsonOptions))!
            .ErrorCode.Should().Be("CAPACITY_EXCEEDED");

        var roomReqId = Guid.NewGuid();
        var roomOkPayload = new { requestId = roomReqId, giaMoiDem = 550_000m, soLuongPhong = 2 };
        var roomOk = await admin.PatchAsJsonAsync("/api/admin/room-types/1", roomOkPayload, JsonOptions);
        roomOk.StatusCode.Should().Be(HttpStatusCode.OK);
        var roomDto = (await roomOk.Content.ReadFromJsonAsync<ApiResponse<CatalogRoomTypeDto>>(JsonOptions))!.Data!;
        roomDto.SoLuongPhong.Should().Be(2);
        roomDto.GiaMoiDem.Should().Be(550_000m);

        (await AuditCountAsync(factory, roomReqId)).Should().Be(1);
        (await admin.PatchAsJsonAsync("/api/admin/room-types/1", roomOkPayload, JsonOptions)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await AuditCountAsync(factory, roomReqId)).Should().Be(1, "an idempotent replay must not add an audit row");
        (await admin.PatchAsJsonAsync("/api/admin/room-types/1", new { requestId = roomReqId, soLuongPhong = 3 }, JsonOptions))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await AuditCountAsync(factory, roomReqId)).Should().Be(1, "an idempotency conflict must not add an audit row");

        // Existing bookings keep the price snapshot taken at booking time (D-snapshot): the new 550k/night rate
        // must not leak into the confirmed stay booked at 500k/night.
        using (var snapshotScope = factory.Services.CreateScope())
        {
            var snapshotDb = snapshotScope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
            (await snapshotDb.ChiTietDonSet.Where(c => c.DonDatLichId == 10).Select(c => c.GiaPhongCamKet).ToListAsync())
                .Should().OnlyContain(price => price == 500_000m);
            (await snapshotDb.DonDatLichSet.SingleAsync(b => b.Id == 10)).TongTamTinh.Should().Be(2_000_000m);
            (await snapshotDb.LoaiPhongSet.SingleAsync(r => r.Id == 1)).GiaMoiDem.Should().Be(550_000m);
        }

        // 3. E34c Slot update: cannot set tongSlot < 3 or tranPhut < 180 on slot today+2; upserting missing slot works
        var lowSlot = await admin.PutAsJsonAsync($"/api/admin/slots/{today.AddDays(2):yyyy-MM-dd}/1", new SlotWriteRequest
        {
            RequestId = Guid.NewGuid(), MoNhanKhach = true, TongSlot = 2, TranPhut = 200
        }, JsonOptions);
        lowSlot.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await lowSlot.Content.ReadFromJsonAsync<ApiResponse<SlotDto>>(JsonOptions))!.ErrorCode.Should().Be("CAPACITY_EXCEEDED");

        var upsertSlotReq = Guid.NewGuid();
        var upsertSlotBody = new SlotWriteRequest
        {
            RequestId = upsertSlotReq, MoNhanKhach = false, TongSlot = 8, TranPhut = 480
        };
        var upsertSlot = await admin.PutAsJsonAsync($"/api/admin/slots/{today.AddDays(11):yyyy-MM-dd}/1", upsertSlotBody, JsonOptions);
        upsertSlot.StatusCode.Should().Be(HttpStatusCode.OK);
        (await AuditCountAsync(factory, upsertSlotReq)).Should().Be(1);
        (await admin.PutAsJsonAsync($"/api/admin/slots/{today.AddDays(11):yyyy-MM-dd}/1", upsertSlotBody, JsonOptions))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await AuditCountAsync(factory, upsertSlotReq)).Should().Be(1, "an idempotent replay must not add an audit row");
        var slotJson = (await upsertSlot.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        var slotDto = slotJson.Deserialize<SlotDto>(JsonOptions)!;
        slotDto.MoNhanKhach.Should().BeFalse();
        slotDto.TongSlot.Should().Be(8);
        slotJson.GetProperty("phutConLai").ValueKind.Should().Be(JsonValueKind.Null);

        // 4. E34b Shift update: reducing below 3/180 -> 409 CAPACITY_EXCEEDED (the overlap branch is covered in isolation below)
        var lowShift = await admin.PutAsJsonAsync("/api/admin/shifts/1", new ShiftWriteRequest
        {
            RequestId = Guid.NewGuid(), TenCa = "Ca Sáng", GioBatDau = new TimeOnly(8, 0), GioKetThuc = new TimeOnly(12, 0),
            SucChuaPet = 2, TranPhut = 360, DangHoatDong = true
        }, JsonOptions);
        lowShift.StatusCode.Should().Be(HttpStatusCode.Conflict);

        var shiftReq = Guid.NewGuid();
        var shiftBody = new ShiftWriteRequest
        {
            RequestId = shiftReq, TenCa = "Ca Sáng Mở Rộng", GioBatDau = new TimeOnly(8, 0), GioKetThuc = new TimeOnly(12, 0),
            SucChuaPet = 10, TranPhut = 600, DangHoatDong = true
        };
        var shiftOk = await admin.PutAsJsonAsync("/api/admin/shifts/1", shiftBody, JsonOptions);
        shiftOk.StatusCode.Should().Be(HttpStatusCode.OK);
        (await AuditCountAsync(factory, shiftReq)).Should().Be(1);
        (await admin.PutAsJsonAsync("/api/admin/shifts/1", shiftBody, JsonOptions)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await AuditCountAsync(factory, shiftReq)).Should().Be(1, "an idempotent replay must not add an audit row");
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
        (await admin.PutAsJsonAsync($"/api/admin/slots/{stayThroughDay:yyyy-MM-dd}/1", new SlotWriteRequest
        {
            RequestId = Guid.NewGuid(), MoNhanKhach = true, TongSlot = 6, TranPhut = 360
        }, JsonOptions)).StatusCode.Should().Be(HttpStatusCode.OK);

        // E64 reflects the new configuration: renamed shift 1 (E34b) with an open slot on the stay-through day.
        var optionsOpen = await GetShiftOptionAsync(admin, stayThroughDay, shiftId: 1);
        optionsOpen.TenCa.Should().Be("Ca Sáng Mở Rộng");
        optionsOpen.MaKhungGio.Should().NotBeNull();
        optionsOpen.MoNhanKhach.Should().BeTrue();

        var holidayReq = Guid.NewGuid();
        var holidayBody = new HolidayWriteRequest { RequestId = holidayReq, NghiNhanKhach = true, LyDo = "Bảo trì định kỳ" };
        var holidayOk = await admin.PutAsJsonAsync($"/api/admin/holidays/{stayThroughDay:yyyy-MM-dd}", holidayBody, JsonOptions);
        holidayOk.StatusCode.Should().Be(HttpStatusCode.OK);
        var hDto = (await holidayOk.Content.ReadFromJsonAsync<ApiResponse<HolidayDto>>(JsonOptions))!.Data!;
        hDto.NghiNhanKhach.Should().BeTrue();
        (await AuditCountAsync(factory, holidayReq)).Should().Be(1);
        (await admin.PutAsJsonAsync($"/api/admin/holidays/{stayThroughDay:yyyy-MM-dd}", holidayBody, JsonOptions))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await AuditCountAsync(factory, holidayReq)).Should().Be(1, "an idempotent replay must not add an audit row");

        // E64 sees the holiday: the slot still exists but no longer accepts customers.
        var optionsClosed = await GetShiftOptionAsync(admin, stayThroughDay, shiftId: 1);
        optionsClosed.MaKhungGio.Should().Be(optionsOpen.MaKhungGio);
        optionsClosed.MoNhanKhach.Should().BeFalse();

        // E64 also reflects E34c: the slot upserted on today+11 is closed while shift 2 has no slot that day.
        var optionsUpserted = await GetShiftOptionAsync(admin, today.AddDays(11), shiftId: 1);
        optionsUpserted.MaKhungGio.Should().NotBeNull();
        optionsUpserted.MoNhanKhach.Should().BeFalse();

        var clearReq = Guid.NewGuid();
        var clearHoliday = await admin.PutAsJsonAsync($"/api/admin/holidays/{stayThroughDay:yyyy-MM-dd}", new HolidayWriteRequest
        {
            RequestId = clearReq, NghiNhanKhach = false, LyDo = "Mở lại lịch nhận"
        }, JsonOptions);
        clearHoliday.StatusCode.Should().Be(HttpStatusCode.OK);
        (await clearHoliday.Content.ReadFromJsonAsync<ApiResponse<HolidayDto>>(JsonOptions))!.Data!.NghiNhanKhach.Should().BeFalse();
        (await AuditCountAsync(factory, clearReq)).Should().Be(1);
        (await GetShiftOptionAsync(admin, stayThroughDay, shiftId: 1)).MoNhanKhach.Should().BeTrue("clearing the holiday re-opens the slot");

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

    [Fact]
    public async Task E34b_RejectsTimeChangeOnlyBecauseItOverlapsAnApprovedShiftOfTheSameEmployee()
    {
        // No counters and no active booking on shift 1: the overlap branch is the ONLY possible reason for a 409.
        using var factory = AuthApplicationFactory.Create(db =>
        {
            SeedData(db);
            db.ChiTietDonSet.RemoveRange(db.ChiTietDonSet.Where(c => c.DonDatLichId == 10));
            db.DonDatLichSet.Remove(db.DonDatLichSet.Single(b => b.Id == 10));
            var slot = db.KhungGioDatLichSet.Single(k => k.Id == 1);
            slot.SlotDaDat = 0;
            slot.PhutDaGiu = 0;
            db.SaveChanges();
        });
        using var admin = CreateClient(factory, 1, Role.ADMIN);

        // Shift 1 08:00-12:00 -> 09:00-14:00 overlaps shift 2 (13:00-17:00) for employee #2 on today+5.
        var overlapReq = Guid.NewGuid();
        var overlap = await admin.PutAsJsonAsync("/api/admin/shifts/1", new ShiftWriteRequest
        {
            RequestId = overlapReq, TenCa = "Ca Sáng", GioBatDau = new TimeOnly(9, 0), GioKetThuc = new TimeOnly(14, 0),
            SucChuaPet = 6, TranPhut = 360, DangHoatDong = true
        }, JsonOptions);
        overlap.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var body = (await overlap.Content.ReadFromJsonAsync<ApiResponse<ShiftDto>>(JsonOptions))!;
        body.ErrorCode.Should().Be("CAPACITY_EXCEEDED");
        body.Message.Should().Contain("chồng lấn", "only the overlap guard may reject this request");
        (await AuditCountAsync(factory, overlapReq)).Should().Be(0);

        // Control: same shape of change without overlap (07:00-12:00 ends before shift 2) succeeds.
        var noOverlap = await admin.PutAsJsonAsync("/api/admin/shifts/1", new ShiftWriteRequest
        {
            RequestId = Guid.NewGuid(), TenCa = "Ca Sáng", GioBatDau = new TimeOnly(7, 0), GioKetThuc = new TimeOnly(12, 0),
            SucChuaPet = 6, TranPhut = 360, DangHoatDong = true
        }, JsonOptions);
        noOverlap.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("{not json")]
    [InlineData("[]")]
    [InlineData("{\"otpEmail\":\"yes\",\"cocHotel\":1,\"giuCho\":null}")]
    public async Task E34a_FallsBackToDefaultsWhenExtensionSettingsAreMalformed(string storedValue)
    {
        using var factory = AuthApplicationFactory.Create(db =>
        {
            SeedData(db);
            var row = db.CauHinhHeThongSet.Single(c => c.Khoa == "EXTENSION_SETTINGS");
            row.GiaTri = storedValue;
            db.SaveChanges();
        });
        using var admin = CreateClient(factory, 1, Role.ADMIN);

        var response = await admin.GetAsync("/api/admin/capacity-settings");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var data = (await response.Content.ReadFromJsonAsync<ApiResponse<CapacitySettingsDto>>(JsonOptions))!.Data!;
        data.Extension.Should().Be(new ExtensionSettingsDto(false, false, false, 3));
        data.Ca.Should().HaveCount(2, "the rest of the settings page must stay usable");
    }

    [Fact]
    public async Task E33_TreatsDecimalPricesWithDifferentScaleAsTheSameIdempotentRequest()
    {
        using var factory = AuthApplicationFactory.Create(SeedData);
        using var admin = CreateClient(factory, 1, Role.ADMIN);
        var requestId = Guid.NewGuid();

        static StringContent Raw(Guid id, string price) => new(
            $"{{\"requestId\":\"{id}\",\"giaMoiDem\":{price}}}", Encoding.UTF8, "application/json");

        (await admin.PatchAsync("/api/admin/room-types/1", Raw(requestId, "550000"))).StatusCode.Should().Be(HttpStatusCode.OK);
        var replay = await admin.PatchAsync("/api/admin/room-types/1", Raw(requestId, "550000.00"));

        replay.StatusCode.Should().Be(HttpStatusCode.OK, "5 and 5.00 are the same number, not a different payload");
        (await AuditCountAsync(factory, requestId)).Should().Be(1);
    }
}
