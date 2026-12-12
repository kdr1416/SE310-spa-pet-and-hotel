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
}
