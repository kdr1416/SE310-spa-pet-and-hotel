using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using PetSpa.Api.Data;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Availability;
using PetSpa.Core.DTOs.Billing;
using PetSpa.Core.DTOs.Booking;
using PetSpa.Core.DTOs.Care;
using PetSpa.Core.Entities.Billing;
using PetSpa.Core.Entities.Booking;
using PetSpa.Core.Entities.Identity;
using PetSpa.Core.Entities.Scheduling;
using PetSpa.Core.Enums;
using PetSpa.Tests.Infrastructure;

namespace PetSpa.Tests.Booking;

public sealed class CustomerRiskEndpointTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    private static string CreateToken(int employeeId, Role role)
    {
        var handler = new JwtSecurityTokenHandler();
        var key = Encoding.UTF8.GetBytes(AuthApplicationFactory.TestJwtSecret);
        var claims = new List<Claim>
        {
            new("id", employeeId.ToString()),
            new("username", $"user_{employeeId}"),
            new("role", role.ToString())
        };
        var descriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Expires = DateTime.UtcNow.AddHours(1),
            Issuer = "PetSpaApi",
            Audience = "PetSpaClient",
            SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(key), SecurityAlgorithms.HmacSha256Signature)
        };
        return handler.WriteToken(handler.CreateToken(descriptor));
    }

    private static HttpClient CreateClient(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory, int employeeId, Role role)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken(employeeId, role));
        return client;
    }

    private static DateOnly HcmToday() =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(
            DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh")).DateTime);

    private static void SeedData(PetSpaDbContext db)
    {
        var today = HcmToday();
        var now = DateTimeOffset.UtcNow;

        var admin = new NhanVien { Id = 1, TenDangNhap = "admin", TenNhanVien = "Admin", VaiTro = Role.ADMIN, IsActive = true };
        var staff = new NhanVien { Id = 2, TenDangNhap = "staff", TenNhanVien = "Staff", VaiTro = Role.STAFF, IsActive = true };
        db.NhanVienSet.AddRange(admin, staff);

        foreach (var perm in new[] { "CUSTOMER_RISK_MANAGE", "CUSTOMER_LOOKUP", "BOOKING_CREATE", "BOOKING_APPROVE", "CARE_UPDATE" })
            db.QuyenSet.Add(new Quyen { MaQuyen = perm, TenQuyen = perm });

        foreach (var perm in new[] { "CUSTOMER_RISK_MANAGE", "CUSTOMER_LOOKUP", "BOOKING_CREATE", "BOOKING_APPROVE", "CARE_UPDATE" })
            db.NhanVienQuyenSet.Add(new NhanVienQuyen { NhanVienId = 1, MaQuyen = perm });

        db.NhanVienQuyenSet.AddRange(
            new NhanVienQuyen { NhanVienId = 2, MaQuyen = "CUSTOMER_LOOKUP" },
            new NhanVienQuyen { NhanVienId = 2, MaQuyen = "BOOKING_CREATE" },
            new NhanVienQuyen { NhanVienId = 2, MaQuyen = "BOOKING_APPROVE" },
            new NhanVienQuyen { NhanVienId = 2, MaQuyen = "CARE_UPDATE" });

        db.CauHinhHeThongSet.AddRange(
            new CauHinhHeThong { Khoa = "CUSTOMER_RISK_THRESHOLD", GiaTri = "2", PhienBan = 1, SuaBoiId = 1 },
            new CauHinhHeThong { Khoa = "EXTENSION_SETTINGS", GiaTri = "{\"otpEmail\":false,\"cocHotel\":false,\"giuCho\":false}", PhienBan = 1, SuaBoiId = 1 });

        (SizeBand Code, decimal From, decimal? To)[] bands =
            [(SizeBand.S, 0m, 5m), (SizeBand.M, 5m, 15m), (SizeBand.L, 15m, 25m), (SizeBand.XL, 25m, null)];
        for (var i = 0; i < bands.Length; i++)
            db.HeSoCanNangSet.Add(new HeSoCanNang { Id = i + 1, MaSize = bands[i].Code, CanNangTu = bands[i].From, CanNangDen = bands[i].To });

        db.DichVuSet.Add(new DichVu { Id = 1, TenDichVu = "Tắm Spa", LoaiDichVu = "SPA", ThoiLuongPhut = 60, IsActive = true });
        for (var i = 1; i <= 4; i++)
            db.BangGiaSizeSet.Add(new BangGiaSize { DichVuId = 1, SizeId = i, DonGia = 100_000m * i });

        var shift = new CaLamViec
        {
            Id = 1, TenCa = "Sáng", GioBatDau = new TimeOnly(8, 0), GioKetThuc = new TimeOnly(12, 0),
            SucChuaPet = 10, TranPhut = 240, IsActive = true
        };
        db.CaLamViecSet.Add(shift);
        db.DangKyCaSet.Add(new DangKyCa { Id = 1, NhanVienId = 1, CaLamViecId = 1, Ngay = today.AddDays(3), TrangThai = ShiftRegistrationState.APPROVED });

        var slotRecent1 = new KhungGioDatLich { Id = 1, CaLamViecId = 1, Ngay = today.AddDays(-10), MoNhanKhach = true, TongSlot = 10, TranPhut = 240 };
        var slotRecent89 = new KhungGioDatLich { Id = 2, CaLamViecId = 1, Ngay = today.AddDays(-89), MoNhanKhach = true, TongSlot = 10, TranPhut = 240 };
        var slotOld91 = new KhungGioDatLich { Id = 3, CaLamViecId = 1, Ngay = today.AddDays(-91), MoNhanKhach = true, TongSlot = 10, TranPhut = 240 };
        var slotFuture = new KhungGioDatLich { Id = 4, CaLamViecId = 1, Ngay = today.AddDays(3), MoNhanKhach = true, TongSlot = 10, TranPhut = 240 };
        db.KhungGioDatLichSet.AddRange(slotRecent1, slotRecent89, slotOld91, slotFuture);

        // Customers:
        // 1: NONE, 2 NO_SHOW within 90d -> SUGGESTED
        // 2: NONE, 1 NO_SHOW (89d) + 1 late cancel (23h before shift) -> SUGGESTED
        // 3: NONE, 1 NO_SHOW (91d) + 1 early cancel (25h before shift) -> clean (neither)
        // 4: WARNING, 3 NO_SHOW -> FLAGGED only
        // 5: BLOCKED -> FLAGGED only, blocked on E04
        // 6: WARNING (no past cancelled) -> FLAGGED, allowed on E04
        db.KhachHangSet.AddRange(
            new KhachHang { Id = 1, HoTen = "Khách A", SoDienThoai = "0901111111", Email = "a@test.vn", MucCanhBao = CustomerRiskLevel.NONE },
            new KhachHang { Id = 2, HoTen = "Khách B", SoDienThoai = "0902222222", Email = "b@test.vn", MucCanhBao = CustomerRiskLevel.NONE },
            new KhachHang { Id = 3, HoTen = "Khách C", SoDienThoai = "0903333333", Email = "c@test.vn", MucCanhBao = CustomerRiskLevel.NONE },
            new KhachHang
            {
                Id = 4, HoTen = "Khách D", SoDienThoai = "0904444444", Email = "d@test.vn",
                MucCanhBao = CustomerRiskLevel.WARNING, LyDoCanhBao = "Hay vắng hẹn", CanhBaoBoiId = 1, CanhBaoAt = now.AddDays(-1)
            },
            new KhachHang
            {
                Id = 5, HoTen = "Khách E", SoDienThoai = "0905555555", Email = "e@test.vn",
                MucCanhBao = CustomerRiskLevel.BLOCKED, LyDoCanhBao = "Bùng kèo 3 lần", CanhBaoBoiId = 1, CanhBaoAt = now.AddDays(-2)
            },
            new KhachHang
            {
                Id = 6, HoTen = "Khách F", SoDienThoai = "0906666666", Email = "f@test.vn",
                MucCanhBao = CustomerRiskLevel.WARNING, LyDoCanhBao = "Hủy sát giờ", CanhBaoBoiId = 1, CanhBaoAt = now.AddDays(-1)
            });

        db.ThuCungSet.Add(new ThuCung { Id = 1, KhachHangId = 4, TenThuCung = "Bông", LoaiPet = PetType.CHO, CanNang = 4m });

        var idCounter = 1;
        DonDatLich CancelledBooking(int customerId, int slotId, CancellationType type, DateTimeOffset start, DateTimeOffset cancelledAt) =>
            new()
            {
                Id = idCounter,
                RequestId = Guid.NewGuid(),
                Fingerprint = $"fp-{idCounter}",
                TrackingCode = $"TRK-{idCounter++:D4}",
                KhachHangId = customerId,
                KhungGioId = slotId,
                TrangThai = BookingState.CANCELLED,
                LoaiHuy = type,
                LyDoHuy = "Test",
                TenNguoiDat = "Test",
                SoDienThoaiSnapshot = "0900000000",
                EmailSnapshot = "t@test.vn",
                BatDauDuKien = start,
                KetThucDuKien = start.AddHours(2),
                MocCuoiCa = start.AddHours(4),
                HuyAt = cancelledAt,
                TongTamTinh = 100_000m,
                ChinhSachSnapshot = "{}"
            };

        db.DonDatLichSet.AddRange(
            // Cust 1: 2 NO_SHOW within 90d
            CancelledBooking(1, 1, CancellationType.NO_SHOW, now.AddDays(-10), now.AddDays(-10).AddHours(5)),
            CancelledBooking(1, 1, CancellationType.NO_SHOW, now.AddDays(-5), now.AddDays(-5).AddHours(5)),
            // Cust 2: 1 NO_SHOW (89d) + 1 CUSTOMER_CANCELLED (23h before start)
            CancelledBooking(2, 2, CancellationType.NO_SHOW, now.AddDays(-89), now.AddDays(-89).AddHours(5)),
            CancelledBooking(2, 1, CancellationType.CUSTOMER_CANCELLED, now.AddDays(-3), now.AddDays(-3).AddHours(-23)),
            // Cust 3: 1 NO_SHOW (91d) + 1 CUSTOMER_CANCELLED (25h before start)
            CancelledBooking(3, 3, CancellationType.NO_SHOW, now.AddDays(-91), now.AddDays(-91).AddHours(5)),
            CancelledBooking(3, 1, CancellationType.CUSTOMER_CANCELLED, now.AddDays(-2), now.AddDays(-2).AddHours(-25)),
            // Cust 4: 3 NO_SHOW
            CancelledBooking(4, 1, CancellationType.NO_SHOW, now.AddDays(-10), now.AddDays(-10).AddHours(5)),
            CancelledBooking(4, 1, CancellationType.NO_SHOW, now.AddDays(-8), now.AddDays(-8).AddHours(5)),
            CancelledBooking(4, 1, CancellationType.NO_SHOW, now.AddDays(-6), now.AddDays(-6).AddHours(5)));

        // Active IN_PROGRESS booking for Cust 4 (WARNING) and Cust 3 (NONE) for E10a/E10b/E38 projection tests
        var bWarning = new DonDatLich
        {
            Id = 20, RequestId = Guid.NewGuid(), Fingerprint = "fp-20", TrackingCode = "TRK-CARE",
            KhachHangId = 4, KhungGioId = 4, TrangThai = BookingState.IN_PROGRESS,
            TenNguoiDat = "Khách D", SoDienThoaiSnapshot = "0904444444", EmailSnapshot = "d@test.vn",
            BatDauDuKien = now.AddDays(3), KetThucDuKien = now.AddDays(3).AddHours(2), MocCuoiCa = now.AddDays(3).AddHours(4),
            TongTamTinh = 100_000m, ChinhSachSnapshot = "{}"
        };
        bWarning.ChiTietDonDonDatLichItems.Add(new ChiTietDon
        {
            Id = 20, DonDatLichId = 20, ThuCungId = 1, TenPetSnapshot = "Bông",
            CanNangKhaiBao = 4m, TrangThaiChamSoc = PetCareState.WAITING, NhanVienId = 2
        });
        db.DonDatLichSet.Add(bWarning);

        db.SaveChanges();
    }

    [Fact]
    public async Task AdminRiskEndpoints_EnforceAuthPermissionAndValidation()
    {
        using var factory = AuthApplicationFactory.Create(SeedData);
        using var anon = factory.CreateClient();
        using var staff = CreateClient(factory, 2, Role.STAFF);
        using var admin = CreateClient(factory, 1, Role.ADMIN);

        (await anon.GetAsync("/api/admin/customers/risk")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await anon.PutAsJsonAsync("/api/admin/customers/1/risk-flag",
            new CustomerRiskFlagUpdateRequest { RequestId = Guid.NewGuid(), Muc = "WARNING", LyDo = "Test" }, JsonOptions))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // Staff lacks CUSTOMER_RISK_MANAGE -> 403 even with invalid query params
        (await staff.GetAsync("/api/admin/customers/risk?loai=INVALID&page=0")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await staff.PutAsJsonAsync("/api/admin/customers/1/risk-flag",
            new CustomerRiskFlagUpdateRequest { RequestId = Guid.NewGuid(), Muc = "WARNING", LyDo = "Test" }, JsonOptions))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Admin with invalid query -> 400 VALIDATION_FAILED
        var badQuery = await admin.GetAsync("/api/admin/customers/risk?loai=BAD&page=0&size=200");
        badQuery.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var badJson = await badQuery.Content.ReadFromJsonAsync<ApiResponse<object>>(JsonOptions);
        badJson!.ErrorCode.Should().Be("VALIDATION_FAILED");
        badJson.Errors!.Select(e => e.Field).Should().Contain(["loai", "page", "size"]);

        // Empty lyDo even when clearing -> 400
        var emptyReason = await admin.PutAsJsonAsync("/api/admin/customers/4/risk-flag",
            new CustomerRiskFlagUpdateRequest { RequestId = Guid.NewGuid(), Muc = "NONE", LyDo = "   " }, JsonOptions);
        emptyReason.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // Non-existent customer -> 404
        var notFound = await admin.PutAsJsonAsync("/api/admin/customers/999/risk-flag",
            new CustomerRiskFlagUpdateRequest { RequestId = Guid.NewGuid(), Muc = "WARNING", LyDo = "Lý do" }, JsonOptions);
        notFound.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ListRiskCustomers_ReturnsFlaggedAndSuggestedAccurately()
    {
        using var factory = AuthApplicationFactory.Create(SeedData);
        using var admin = CreateClient(factory, 1, Role.ADMIN);

        // FLAGGED: Cust 4 (WARNING), Cust 5 (BLOCKED), Cust 6 (WARNING) sorted by MaKhachHang
        var flaggedRes = await admin.GetAsync("/api/admin/customers/risk?loai=FLAGGED&page=1&size=20");
        flaggedRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var flagged = (await flaggedRes.Content.ReadFromJsonAsync<ApiResponse<PageCustomerRiskItem>>(JsonOptions))!.Data!;
        flagged.TongSo.Should().Be(3);
        flagged.Items.Select(x => x.MaKhachHang).Should().Equal(4, 5, 6);
        flagged.Items[0].SoDienThoai.Should().Be("090****444");
        flagged.Items[0].SoNoShow90.Should().Be(3);

        // SUGGESTED: Cust 1 (2 NO_SHOW) and Cust 2 (1 NO_SHOW 89d + 1 cancel 23h). Cust 3 (91d/25h) excluded. Cust 4-6 flagged excluded.
        var suggestedRes = await admin.GetAsync("/api/admin/customers/risk?loai=SUGGESTED&page=1&size=20");
        suggestedRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var suggested = (await suggestedRes.Content.ReadFromJsonAsync<ApiResponse<PageCustomerRiskItem>>(JsonOptions))!.Data!;
        suggested.TongSo.Should().Be(2);
        suggested.Items.Select(x => x.MaKhachHang).Should().Equal(1, 2);
        suggested.Items[0].SoNoShow90.Should().Be(2);
        suggested.Items[0].SoHuyMuon90.Should().Be(0);
        suggested.Items[1].SoNoShow90.Should().Be(1);
        suggested.Items[1].SoHuyMuon90.Should().Be(1);
        suggested.Items[1].SoDienThoai.Should().Be("090****222");
    }

    [Fact]
    public async Task UpdateRiskFlag_WritesAuditIsIdempotentAndRetainsClearMetadata()
    {
        using var factory = AuthApplicationFactory.Create(SeedData);
        using var admin = CreateClient(factory, 1, Role.ADMIN);

        var reqId = Guid.NewGuid();
        var setWarning = new CustomerRiskFlagUpdateRequest { RequestId = reqId, Muc = "WARNING", LyDo = "Nhắc nhở vắng hẹn" };
        var res1 = await admin.PutAsJsonAsync("/api/admin/customers/1/risk-flag", setWarning, JsonOptions);
        res1.StatusCode.Should().Be(HttpStatusCode.OK);
        var item1 = (await res1.Content.ReadFromJsonAsync<ApiResponse<CustomerRiskItemDto>>(JsonOptions))!.Data!;
        item1.Muc.Should().Be("WARNING");
        item1.LyDo.Should().Be("Nhắc nhở vắng hẹn");
        item1.CanhBaoAt.Should().NotBeNull();
        item1.SoDienThoai.Should().Be("090****111");

        // Replay same requestId -> 200 without new audit row
        var resReplay = await admin.PutAsJsonAsync("/api/admin/customers/1/risk-flag", setWarning, JsonOptions);
        resReplay.StatusCode.Should().Be(HttpStatusCode.OK);

        // Conflict -> 409
        var conflict = await admin.PutAsJsonAsync("/api/admin/customers/1/risk-flag",
            new CustomerRiskFlagUpdateRequest { RequestId = reqId, Muc = "BLOCKED", LyDo = "Khác" }, JsonOptions);
        conflict.StatusCode.Should().Be(HttpStatusCode.Conflict);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
            var audits = await db.AuditLogSet.Where(a => a.HanhDong == "CUSTOMER_RISK_SET" && a.DoiTuongId == 1).ToListAsync();
            audits.Should().ContainSingle();
            audits[0].Truoc.Should().Contain("NONE");
            var sauJson = JsonNode.Parse(audits[0].Sau!)!;
            sauJson["muc"]!.GetValue<string>().Should().Be("WARNING");
            sauJson["lyDo"]!.GetValue<string>().Should().Be("Nhắc nhở vắng hẹn");
        }

        // Clear back to NONE -> keeps lyDo and canhBaoAt in admin item, while lookup shows canhBao: null
        var clearRes = await admin.PutAsJsonAsync("/api/admin/customers/1/risk-flag",
            new CustomerRiskFlagUpdateRequest { RequestId = Guid.NewGuid(), Muc = "NONE", LyDo = "Đã xác nhận lại" }, JsonOptions);
        clearRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var cleared = (await clearRes.Content.ReadFromJsonAsync<ApiResponse<CustomerRiskItemDto>>(JsonOptions))!.Data!;
        cleared.Muc.Should().Be("NONE");
        cleared.LyDo.Should().Be("Đã xác nhận lại");
        cleared.CanhBaoAt.Should().NotBeNull();
    }

    [Fact]
    public async Task BookingAndInternalProjections_EnforceBlockedAndKeepPublicResponsesClean()
    {
        using var factory = AuthApplicationFactory.Create(SeedData);
        using var publicClient = factory.CreateClient();
        using var staff = CreateClient(factory, 2, Role.STAFF);
        var today = HcmToday();

        BookingCreate BuildPayload(string phone, string email) => new(
            RequestId: Guid.NewGuid(),
            LienHe: new Contact("Khách Test", phone, email),
            MaKhungGio: 4,
            NgayTra: today.AddDays(3),
            ThuCung:
            [
                new PetSelection(
                    CanNangKhaiBao: 4m,
                    DichVu: [new ServiceSelection { MaDichVu = 1, MaKhungGio = 4 }],
                    TenThuCung: "Cún",
                    LoaiPet: "CHO")
            ]);

        // 1. E04 Public for BLOCKED customer (0905555555) -> 403 BOOKING_NOT_ALLOWED with generic message
        var blockedPublic = await publicClient.PostAsJsonAsync("/api/bookings", BuildPayload("0905555555", "e@test.vn"), JsonOptions);
        blockedPublic.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var blockedRaw = await blockedPublic.Content.ReadAsStringAsync();
        blockedRaw.Should().Contain("BOOKING_NOT_ALLOWED").And.Contain("Vui lòng liên hệ quầy để đặt lịch");
        blockedRaw.Should().NotContain("BLOCKED").And.NotContain("Bùng kèo");

        // Slot capacity was NOT consumed
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
            (await db.KhungGioDatLichSet.SingleAsync(x => x.Id == 4)).SlotDaDat.Should().Be(0);
        }

        // 2. E05 Internal for BLOCKED customer -> 201 Created + data.canhBao.muc == BLOCKED
        var blockedInternal = await staff.PostAsJsonAsync("/api/internal/bookings", BuildPayload("0905555555", "e@test.vn"), JsonOptions);
        blockedInternal.StatusCode.Should().Be(HttpStatusCode.Created);
        var blockedInternalJson = JsonNode.Parse(await blockedInternal.Content.ReadAsStringAsync())!;
        blockedInternalJson["data"]!["canhBao"]!["muc"]!.GetValue<string>().Should().Be("BLOCKED");
        blockedInternalJson["data"]!["canhBao"]!["lyDo"]!.GetValue<string>().Should().Be("Bùng kèo 3 lần");

        // 3. E04 Public for WARNING customer (0906666666) -> 201 Created, NO canhBao property anywhere!
        var warnPublic = await publicClient.PostAsJsonAsync("/api/bookings", BuildPayload("0906666666", "f@test.vn"), JsonOptions);
        warnPublic.StatusCode.Should().Be(HttpStatusCode.Created);
        var warnRaw = await warnPublic.Content.ReadAsStringAsync();
        warnRaw.Should().NotContain("canhBao").And.NotContain("Hủy sát giờ");
        var trackingCode = JsonNode.Parse(warnRaw)!["data"]!["trackingCode"]!.GetValue<string>();

        // 4. E08 Tracking lookup & E09 Tracking cancel -> NO canhBao property anywhere!
        var trackLookup = await publicClient.PostAsJsonAsync("/api/tracking/lookup",
            new TrackingPair("0906666666", trackingCode), JsonOptions);
        trackLookup.StatusCode.Should().Be(HttpStatusCode.OK);
        (await trackLookup.Content.ReadAsStringAsync()).Should().NotContain("canhBao");

        var trackCancel = await publicClient.PostAsJsonAsync("/api/tracking/cancel",
            new TrackingCancel { SoDienThoai = "0906666666", TrackingCode = trackingCode, RequestId = Guid.NewGuid(), LyDo = "Khách bận" }, JsonOptions);
        trackCancel.StatusCode.Should().Be(HttpStatusCode.OK);
        (await trackCancel.Content.ReadAsStringAsync()).Should().NotContain("canhBao");

        // 5. E06 Customer Lookup -> WARNING has canhBao object; NONE has explicit canhBao: null
        var lookupWarn = await staff.GetAsync("/api/internal/customers/lookup?soDienThoai=0904444444");
        lookupWarn.StatusCode.Should().Be(HttpStatusCode.OK);
        var lookupWarnJson = JsonNode.Parse(await lookupWarn.Content.ReadAsStringAsync())!;
        lookupWarnJson["data"]![0]!["canhBao"]!["muc"]!.GetValue<string>().Should().Be("WARNING");

        var lookupNone = await staff.GetAsync("/api/internal/customers/lookup?soDienThoai=0903333333");
        lookupNone.StatusCode.Should().Be(HttpStatusCode.OK);
        var lookupNoneObj = JsonNode.Parse(await lookupNone.Content.ReadAsStringAsync())!["data"]![0]!.AsObject();
        lookupNoneObj.ContainsKey("canhBao").Should().BeTrue();
        lookupNoneObj["canhBao"].Should().BeNull();

        // 6. E10a, E10b, E38 -> return canhBao for WARNING booking #20
        var e10aJson = JsonNode.Parse(await (await staff.GetAsync("/api/internal/bookings?trangThai=IN_PROGRESS")).Content.ReadAsStringAsync())!;
        e10aJson["data"]!["items"]![0]!["canhBao"]!["muc"]!.GetValue<string>().Should().Be("WARNING");

        var e10bJson = JsonNode.Parse(await (await staff.GetAsync("/api/internal/bookings/20")).Content.ReadAsStringAsync())!;
        e10bJson["data"]!["canhBao"]!["muc"]!.GetValue<string>().Should().Be("WARNING");

        var e38Json = JsonNode.Parse(await (await staff.GetAsync("/api/internal/care-tasks")).Content.ReadAsStringAsync())!;
        e38Json["data"]!["items"]![0]!["canhBao"]!["muc"]!.GetValue<string>().Should().Be("WARNING");
    }

    [Fact]
    public async Task PhoneRiskGrouping_ResolvesWarningAcrossDuplicatePhoneRows_AndIncludesMocCuoiCa()
    {
        using var factory = AuthApplicationFactory.Create(SeedData);
        using var publicClient = factory.CreateClient();
        using var staff = CreateClient(factory, 2, Role.STAFF);
        var today = HcmToday();

        // Cust 6 (0906666666) is WARNING. Public E04 with same phone & different name/email creates a new NONE KhachHang row.
        var publicPayload = new BookingCreate(
            RequestId: Guid.NewGuid(),
            LienHe: new Contact("Khách Trùng SĐT", "0906666666", "dup@test.vn"),
            MaKhungGio: 4,
            NgayTra: today.AddDays(3),
            ThuCung:
            [
                new PetSelection(
                    CanNangKhaiBao: 4m,
                    DichVu: [new ServiceSelection { MaDichVu = 1, MaKhungGio = 4 }],
                    TenThuCung: "Cún Trùng",
                    LoaiPet: "CHO")
            ]);

        var createdPublic = await publicClient.PostAsJsonAsync("/api/bookings", publicPayload, JsonOptions);
        createdPublic.StatusCode.Should().Be(HttpStatusCode.Created);
        var createdPublicNode = JsonNode.Parse(await createdPublic.Content.ReadAsStringAsync())!;
        var newBookingId = createdPublicNode["data"]!["maDon"]!.GetValue<int>();

        // Move new booking to IN_PROGRESS + WAITING pet so E38 returns it
        int newPetId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
            var booking = await db.DonDatLichSet.Include(b => b.ChiTietDonDonDatLichItems).SingleAsync(b => b.Id == newBookingId);
            booking.TrangThai = BookingState.IN_PROGRESS;
            var pet = booking.ChiTietDonDonDatLichItems.Single();
            pet.TrangThaiChamSoc = PetCareState.WAITING;
            pet.NhanVienId = 2;
            newPetId = pet.Id;
            await db.SaveChangesAsync();
        }

        // E06: both KhachHang rows for 0906666666 must return canhBao.muc == WARNING
        var lookupJson = JsonNode.Parse(await (await staff.GetAsync("/api/internal/customers/lookup?soDienThoai=0906666666")).Content.ReadAsStringAsync())!;
        var lookupItems = lookupJson["data"]!.AsArray();
        lookupItems.Count.Should().Be(2);
        lookupItems.All(x => x!["canhBao"]?["muc"]?.GetValue<string>() == "WARNING").Should().BeTrue();

        // E10a: new booking must have canhBao.muc == WARNING and non-null mocCuoiCa
        var e10aJson = JsonNode.Parse(await (await staff.GetAsync("/api/internal/bookings?trangThai=IN_PROGRESS")).Content.ReadAsStringAsync())!;
        var e10aItem = e10aJson["data"]!["items"]!.AsArray().Single(x => x!["maDon"]!.GetValue<int>() == newBookingId)!;
        e10aItem["canhBao"]?["muc"]?.GetValue<string>().Should().Be("WARNING");
        e10aItem["mocCuoiCa"].Should().NotBeNull();

        // E10b: detail must have canhBao.muc == WARNING and non-null mocCuoiCa
        var e10bJson = JsonNode.Parse(await (await staff.GetAsync($"/api/internal/bookings/{newBookingId}")).Content.ReadAsStringAsync())!;
        e10bJson["data"]!["canhBao"]?["muc"]?.GetValue<string>().Should().Be("WARNING");
        e10bJson["data"]!["mocCuoiCa"].Should().NotBeNull();

        // E38: care task for new booking must have canhBao.muc == WARNING
        var e38Json = JsonNode.Parse(await (await staff.GetAsync("/api/internal/care-tasks")).Content.ReadAsStringAsync())!;
        var e38Item = e38Json["data"]!["items"]!.AsArray().Single(x => x!["maChiTietDon"]!.GetValue<int>() == newPetId)!;
        e38Item["canhBao"]?["muc"]?.GetValue<string>().Should().Be("WARNING");

        // E05: internal create (and replay) must include mocCuoiCa and resolve WARNING
        var internalReq = publicPayload with { RequestId = Guid.NewGuid() };
        var e05Res = await staff.PostAsJsonAsync("/api/internal/bookings", internalReq, JsonOptions);
        e05Res.StatusCode.Should().Be(HttpStatusCode.Created);
        var e05Json = JsonNode.Parse(await e05Res.Content.ReadAsStringAsync())!;
        e05Json["data"]!["canhBao"]?["muc"]?.GetValue<string>().Should().Be("WARNING");
        e05Json["data"]!["mocCuoiCa"].Should().NotBeNull();

        var e05Replay = await staff.PostAsJsonAsync("/api/internal/bookings", internalReq, JsonOptions);
        e05Replay.StatusCode.Should().Be(HttpStatusCode.OK);
        var e05ReplayJson = JsonNode.Parse(await e05Replay.Content.ReadAsStringAsync())!;
        e05ReplayJson["data"]!["canhBao"]?["muc"]?.GetValue<string>().Should().Be("WARNING");
        e05ReplayJson["data"]!["mocCuoiCa"].Should().NotBeNull();
    }

    [Fact]
    public async Task AdminWithoutCustomerLookupPermissionRow_CanCallE06AndE07()
    {
        using var factory = AuthApplicationFactory.Create(db =>
        {
            SeedData(db);
            // Add an ADMIN account WITHOUT any CUSTOMER_LOOKUP row in NhanVienQuyen (Production-like)
            db.NhanVienSet.Add(new NhanVien { Id = 99, TenDangNhap = "prod_admin", TenNhanVien = "Prod Admin", VaiTro = Role.ADMIN, IsActive = true });
            db.SaveChanges();
        });
        using var prodAdmin = CreateClient(factory, 99, Role.ADMIN);

        var e06 = await prodAdmin.GetAsync("/api/internal/customers/lookup?soDienThoai=0904444444");
        e06.StatusCode.Should().Be(HttpStatusCode.OK);

        var e07 = await prodAdmin.PatchAsJsonAsync("/api/internal/pets/1",
            new PetEdit { RequestId = Guid.NewGuid(), TenThuCung = "Bông Mới" },
            JsonOptions);
        e07.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task E67_GroupsFlaggedAndSuggestedByPhone_HandlesBlankPhone_AndRespectsCanhBaoAtHasValue()
    {
        using var factory = AuthApplicationFactory.Create(db =>
        {
            SeedData(db);
            var now = DateTimeOffset.UtcNow;

            // Duplicate flagged phone 0904444444: Cust 4 (WARNING) + Cust 14 (BLOCKED) -> FLAGGED shows 1 row (BLOCKED, Id 14)
            db.KhachHangSet.Add(new KhachHang
            {
                Id = 14, HoTen = "Khách D Trùng", SoDienThoai = "0904444444", Email = "d2@test.vn",
                MucCanhBao = CustomerRiskLevel.BLOCKED, LyDoCanhBao = "Chặn trùng SĐT", CanhBaoBoiId = 1, CanhBaoAt = now
            });

            // Duplicate suggested phone 0907777777: 2 NONE rows (Id 15, Id 16), each has 1 NO_SHOW -> total 2 -> SUGGESTED representative Id 15
            db.KhachHangSet.AddRange(
                new KhachHang { Id = 15, HoTen = "Gợi Ý 1", SoDienThoai = "0907777777", Email = "g1@test.vn", MucCanhBao = CustomerRiskLevel.NONE },
                new KhachHang { Id = 16, HoTen = "Gợi Ý 2", SoDienThoai = "0907777777", Email = "g2@test.vn", MucCanhBao = CustomerRiskLevel.NONE });

            // Mixed phone 0908888888: Id 17 (WARNING, CanhBaoAt = null) + Id 18 (NONE with 2 NO_SHOW) -> must appear ONLY in FLAGGED, NOT in SUGGESTED
            db.KhachHangSet.AddRange(
                new KhachHang { Id = 17, HoTen = "Mixed Warn", SoDienThoai = "0908888888", Email = "m1@test.vn", MucCanhBao = CustomerRiskLevel.WARNING, LyDoCanhBao = "Cũ", CanhBaoAt = null },
                new KhachHang { Id = 18, HoTen = "Mixed None", SoDienThoai = "0908888888", Email = "m2@test.vn", MucCanhBao = CustomerRiskLevel.NONE });

            // Two blank-phone flagged customers must NOT be merged together
            db.KhachHangSet.AddRange(
                new KhachHang { Id = 19, HoTen = "Blank 1", SoDienThoai = "", Email = "b1@test.vn", MucCanhBao = CustomerRiskLevel.WARNING, LyDoCanhBao = "Blank 1", CanhBaoAt = now },
                new KhachHang { Id = 20, HoTen = "Blank 2", SoDienThoai = "   ", Email = "b2@test.vn", MucCanhBao = CustomerRiskLevel.WARNING, LyDoCanhBao = "Blank 2", CanhBaoAt = now });

            DonDatLich NoShow(int id, int khId, string phone) => new()
            {
                Id = id, RequestId = Guid.NewGuid(), Fingerprint = $"fp-{id}", TrackingCode = $"NS-{id:D5}",
                KhachHangId = khId, KhungGioId = 1, TrangThai = BookingState.CANCELLED, LoaiHuy = CancellationType.NO_SHOW,
                LyDoHuy = "Khách không liên hệ", TenNguoiDat = "Test", SoDienThoaiSnapshot = phone, EmailSnapshot = "t@test.vn",
                BatDauDuKien = now.AddDays(-5), KetThucDuKien = now.AddDays(-5).AddHours(2), MocCuoiCa = now.AddDays(-5).AddHours(4),
                HuyAt = now.AddDays(-5).AddHours(5), TongTamTinh = 100_000m, ChinhSachSnapshot = "{}"
            };
            db.DonDatLichSet.AddRange(
                NoShow(101, 15, "0907777777"),
                NoShow(102, 16, "0907777777"),
                NoShow(103, 18, "0908888888"),
                NoShow(104, 18, "0908888888"));
            db.SaveChanges();
        });
        using var admin = CreateClient(factory, 1, Role.ADMIN);

        var flaggedRes = await admin.GetAsync("/api/admin/customers/risk?loai=FLAGGED&page=1&size=20");
        flaggedRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var flagged = (await flaggedRes.Content.ReadFromJsonAsync<ApiResponse<PageCustomerRiskItem>>(JsonOptions))!.Data!;
        // Unique groups: 0905555555 (5), 0906666666 (6), 0904444444 (14 BLOCKED beats 4 WARNING), 0908888888 (17), blank 19, blank 20 -> 6 total
        flagged.TongSo.Should().Be(6);
        flagged.Items.Select(x => x.MaKhachHang).Should().Equal(5, 6, 14, 17, 19, 20);
        flagged.Items.Single(x => x.MaKhachHang == 14).SoNoShow90.Should().Be(3);

        // Out-of-range page returns empty items with preserved tongSo
        var emptyPageRes = await admin.GetAsync("/api/admin/customers/risk?loai=FLAGGED&page=9&size=20");
        var emptyPage = (await emptyPageRes.Content.ReadFromJsonAsync<ApiResponse<PageCustomerRiskItem>>(JsonOptions))!.Data!;
        emptyPage.TongSo.Should().Be(6);
        emptyPage.Items.Should().BeEmpty();

        var suggestedRes = await admin.GetAsync("/api/admin/customers/risk?loai=SUGGESTED&page=1&size=20");
        suggestedRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var suggested = (await suggestedRes.Content.ReadFromJsonAsync<ApiResponse<PageCustomerRiskItem>>(JsonOptions))!.Data!;
        // Cust 1, Cust 2, and 0907777777 (rep Id 15, soNoShow90 == 2). 0908888888 (Id 18) MUST be excluded because Id 17 is WARNING.
        suggested.TongSo.Should().Be(3);
        suggested.Items.Select(x => x.MaKhachHang).Should().Equal(1, 2, 15);
        suggested.Items.Single(x => x.MaKhachHang == 15).SoNoShow90.Should().Be(2);
    }

    [Fact]
    public async Task E68_SyncsAllRowsWithSamePhone_ValidatesEmptyRequestId_AndReplaysAfterSoftDelete()
    {
        using var factory = AuthApplicationFactory.Create(db =>
        {
            SeedData(db);
            // Sibling NONE row for Cust 5 (BLOCKED, 0905555555)
            db.KhachHangSet.Add(new KhachHang
            {
                Id = 25, HoTen = "Khách E Mới", SoDienThoai = "0905555555", Email = "e2@test.vn",
                MucCanhBao = CustomerRiskLevel.NONE
            });
            db.SaveChanges();
        });
        using var admin = CreateClient(factory, 1, Role.ADMIN);

        // customerId <= 0 -> 404 NOT_FOUND
        var zeroId = await admin.PutAsJsonAsync("/api/admin/customers/0/risk-flag",
            new CustomerRiskFlagUpdateRequest { RequestId = Guid.NewGuid(), Muc = "WARNING", LyDo = "Test" }, JsonOptions);
        zeroId.StatusCode.Should().Be(HttpStatusCode.NotFound);

        // RequestId == Guid.Empty -> 400 VALIDATION_FAILED
        var emptyReq = await admin.PutAsJsonAsync("/api/admin/customers/25/risk-flag",
            new CustomerRiskFlagUpdateRequest { RequestId = Guid.Empty, Muc = "WARNING", LyDo = "Test" }, JsonOptions);
        emptyReq.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // Clear via sibling kh_id = 25 (NONE) -> syncs BOTH Cust 5 (BLOCKED) and Cust 25 (NONE) to NONE, writes 1 AuditLog with Truoc.muc == BLOCKED
        var clearReq = new CustomerRiskFlagUpdateRequest { RequestId = Guid.NewGuid(), Muc = "NONE", LyDo = "Gỡ đồng bộ SĐT" };
        var res = await admin.PutAsJsonAsync("/api/admin/customers/25/risk-flag", clearReq, JsonOptions);
        res.StatusCode.Should().Be(HttpStatusCode.OK);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
            var rows = await db.KhachHangSet.Where(k => k.SoDienThoai == "0905555555").OrderBy(k => k.Id).ToListAsync();
            rows.Should().HaveCount(2);
            rows.All(k => k.MucCanhBao == CustomerRiskLevel.NONE && k.LyDoCanhBao == "Gỡ đồng bộ SĐT").Should().BeTrue();

            var audits = await db.AuditLogSet.Where(a => a.HanhDong == "CUSTOMER_RISK_SET" && a.RequestId == clearReq.RequestId).ToListAsync();
            audits.Should().ContainSingle();
            JsonNode.Parse(audits[0].Truoc!)!["muc"]!.GetValue<string>().Should().Be("BLOCKED");
            JsonNode.Parse(audits[0].Sau!)!["muc"]!.GetValue<string>().Should().Be("NONE");

            // Soft-delete kh_id = 25, then replay same requestId -> must still return 200 OK without adding another AuditLog
            rows.Single(k => k.Id == 25).DeletedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
        }

        var replayAfterDelete = await admin.PutAsJsonAsync("/api/admin/customers/25/risk-flag", clearReq, JsonOptions);
        replayAfterDelete.StatusCode.Should().Be(HttpStatusCode.OK);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
            (await db.AuditLogSet.CountAsync(a => a.HanhDong == "CUSTOMER_RISK_SET" && a.RequestId == clearReq.RequestId)).Should().Be(1);
        }
    }
}
