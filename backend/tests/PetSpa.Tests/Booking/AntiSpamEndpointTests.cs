using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using PetSpa.Api.Data;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Availability;
using PetSpa.Core.DTOs.Booking;
using PetSpa.Core.Entities.Billing;
using PetSpa.Core.Entities.Booking;
using PetSpa.Core.Entities.Identity;
using PetSpa.Core.Entities.Scheduling;
using PetSpa.Core.Enums;
using PetSpa.Tests.Infrastructure;

namespace PetSpa.Tests.Booking;

public sealed class AntiSpamEndpointTests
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

    private static HttpClient CreateStaffClient(WebApplicationFactory<Program> factory, int id, Role role)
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
        var staff = new NhanVien { Id = 2, TenDangNhap = "staff", TenNhanVien = "Staff", VaiTro = Role.STAFF, IsActive = true };
        db.NhanVienSet.Add(staff);
        db.QuyenSet.Add(new Quyen { MaQuyen = "BOOKING_CREATE", TenQuyen = "BOOKING_CREATE" });
        db.NhanVienQuyenSet.Add(new NhanVienQuyen { NhanVienId = 2, MaQuyen = "BOOKING_CREATE" });
        db.QuyenSet.Add(new Quyen { MaQuyen = "CARE_UPDATE", TenQuyen = "CARE_UPDATE" });
        db.NhanVienQuyenSet.Add(new NhanVienQuyen { NhanVienId = 2, MaQuyen = "CARE_UPDATE" });

        db.CauHinhHeThongSet.Add(new CauHinhHeThong
        {
            Khoa = "EXTENSION_SETTINGS",
            GiaTri = "{\"otpEmail\":false,\"cocHotel\":false,\"giuCho\":false}",
            PhienBan = 1,
            SuaBoiId = 2
        });

        (SizeBand Code, decimal From, decimal? To)[] bands =
            [(SizeBand.S, 0m, 5m), (SizeBand.M, 5m, 15m), (SizeBand.L, 15m, 25m), (SizeBand.XL, 25m, null)];
        for (var i = 0; i < bands.Length; i++)
            db.HeSoCanNangSet.Add(new HeSoCanNang { Id = i + 1, MaSize = bands[i].Code, CanNangTu = bands[i].From, CanNangDen = bands[i].To });

        // One 240-minute shift must accommodate all 11 successful bookings in the IP limit test.
        db.DichVuSet.Add(new DichVu { Id = 1, TenDichVu = "Tắm Spa", LoaiDichVu = "SPA", ThoiLuongPhut = 15, IsActive = true });
        for (var i = 1; i <= 4; i++)
            db.BangGiaSizeSet.Add(new BangGiaSize { DichVuId = 1, SizeId = i, DonGia = 100_000m * i });

        var shift = new CaLamViec
        {
            Id = 1, TenCa = "Sáng", GioBatDau = new TimeOnly(8, 0), GioKetThuc = new TimeOnly(12, 0),
            SucChuaPet = 30, TranPhut = 1800, IsActive = true
        };
        db.CaLamViecSet.Add(shift);
        db.DangKyCaSet.Add(new DangKyCa { Id = 1, NhanVienId = 2, CaLamViecId = 1, Ngay = today.AddDays(3), TrangThai = ShiftRegistrationState.APPROVED });
        db.KhungGioDatLichSet.Add(new KhungGioDatLich
        {
            Id = 1, CaLamViecId = 1, Ngay = today.AddDays(3), MoNhanKhach = true, TongSlot = 30, TranPhut = 1800
        });
        db.SaveChanges();
    }

    private static BookingCreate BuildPayload(string phone, DateOnly today, Guid? requestId = null) => new(
        RequestId: requestId ?? Guid.NewGuid(),
        LienHe: new Contact("Khách Spam Check", phone, "spam@test.vn"),
        MaKhungGio: 1,
        NgayTra: today.AddDays(3),
        ThuCung:
        [
            new PetSelection(
                CanNangKhaiBao: 4m,
                DichVu: [new ServiceSelection { MaDichVu = 1, MaKhungGio = 1 }],
                TenThuCung: "Cún",
                LoaiPet: "CHO")
        ]);

    [Fact]
    public async Task PublicBooking_EnforcesMaxThreePendingPerPhone_WhileInternalAndReplayBypass()
    {
        using var factory = AuthApplicationFactory.Create(SeedData);
        using var publicClient = factory.CreateClient();
        using var staff = CreateStaffClient(factory, 2, Role.STAFF);
        var today = HcmToday();
        const string phone = "0901112233";

        // 1..3 PENDING via E04 succeed
        Guid thirdRequestId = Guid.Empty;
        for (var i = 0; i < 3; i++)
        {
            var reqId = Guid.NewGuid();
            if (i == 2) thirdRequestId = reqId;
            var res = await publicClient.PostAsJsonAsync("/api/bookings", BuildPayload(phone, today, reqId), JsonOptions);
            res.StatusCode.Should().Be(HttpStatusCode.Created);
        }

        // Idempotent replay of 3rd request still returns 200 OK
        var replay = await publicClient.PostAsJsonAsync("/api/bookings", BuildPayload(phone, today, thirdRequestId), JsonOptions);
        replay.StatusCode.Should().Be(HttpStatusCode.OK);

        // 4th PENDING via E04 -> 429 TOO_MANY_PENDING without consuming capacity
        var fourthPublic = await publicClient.PostAsJsonAsync("/api/bookings", BuildPayload(phone, today), JsonOptions);
        fourthPublic.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        var fourthJson = JsonNode.Parse(await fourthPublic.Content.ReadAsStringAsync())!;
        fourthJson["errorCode"]!.GetValue<string>().Should().Be("TOO_MANY_PENDING");

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
            (await db.KhungGioDatLichSet.SingleAsync(s => s.Id == 1)).SlotDaDat.Should().Be(3);
        }

        // E05 Internal is exempt from the 3-PENDING limit -> 201 Created
        var fourthInternal = await staff.PostAsJsonAsync("/api/internal/bookings", BuildPayload(phone, today), JsonOptions);
        fourthInternal.StatusCode.Should().Be(HttpStatusCode.Created);

        // Once one PENDING transitions to CONFIRMED (no longer PENDING? Wait: internal added 4th PENDING, so move 2 to CONFIRMED so 2 PENDING remain)
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
            var pending = await db.DonDatLichSet.Where(b => b.SoDienThoaiSnapshot == phone && b.TrangThai == BookingState.PENDING)
                .Take(2).ToListAsync();
            foreach (var b in pending) b.TrangThai = BookingState.CONFIRMED;
            await db.SaveChangesAsync();
        }

        var afterConfirm = await publicClient.PostAsJsonAsync("/api/bookings", BuildPayload(phone, today), JsonOptions);
        afterConfirm.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task PublicBookingAndResend_EnforcePerIpRateLimitsWhenEnabled_AndBypassInTestingByDefault()
    {
        // Testing environment has RateLimiting:Enabled = false by default -> >10 E04 & >5 E50 calls are NOT rejected with 429 RATE_LIMITED
        using (var defaultFactory = AuthApplicationFactory.Create(SeedData))
        {
            for (var i = 0; i < 6; i++)
            {
                var resendCtx = await SendJsonAsync(defaultFactory, "198.51.100.9", "/api/tracking/resend",
                    new TrackingResend { SoDienThoai = "0909998888", Email = "nobody@test.vn" });
                resendCtx.Response.StatusCode.Should().Be(StatusCodes.Status202Accepted);
            }
        }

        // With RateLimiting:Enabled = true -> E04 allows 10/IP then 429 RATE_LIMITED; E50 allows 5/IP then 429 RATE_LIMITED
        using var enabledFactory = AuthApplicationFactory.Create(SeedData).WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, cfg) => cfg.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["RateLimiting:Enabled"] = "true"
            })));

        var today = HcmToday();
        for (var i = 0; i < 10; i++)
        {
            // Different phones so 3-PENDING/phone does not trip before IP limit
            var phone = $"09000000{i:D2}";
            var ctx = await SendJsonAsync(enabledFactory, "198.51.100.10", "/api/bookings", BuildPayload(phone, today));
            ctx.Response.StatusCode.Should().Be(StatusCodes.Status201Created);
        }

        var booking11 = await SendJsonAsync(enabledFactory, "198.51.100.10", "/api/bookings", BuildPayload("0900000099", today));
        booking11.Response.StatusCode.Should().Be(StatusCodes.Status429TooManyRequests);
        int.Parse(booking11.Response.Headers["Retry-After"].ToString()).Should().BeInRange(1, 3600);
        var b11Json = await JsonNode.ParseAsync(booking11.Response.Body);
        b11Json!["errorCode"]!.GetValue<string>().Should().Be("RATE_LIMITED");

        // Different IP is still allowed
        var otherIpBooking = await SendJsonAsync(enabledFactory, "198.51.100.11", "/api/bookings", BuildPayload("0900000098", today));
        otherIpBooking.Response.StatusCode.Should().Be(StatusCodes.Status201Created);

        // E50 Tracking resend: 5/IP allowed, 6th -> 429 RATE_LIMITED
        for (var i = 0; i < 5; i++)
        {
            var ctx = await SendJsonAsync(enabledFactory, "198.51.100.20", "/api/tracking/resend",
                new TrackingResend { SoDienThoai = "0909998888", Email = "nobody@test.vn" });
            ctx.Response.StatusCode.Should().Be(StatusCodes.Status202Accepted);
        }

        var resend6 = await SendJsonAsync(enabledFactory, "198.51.100.20", "/api/tracking/resend",
            new TrackingResend { SoDienThoai = "0909998888", Email = "nobody@test.vn" });
        resend6.Response.StatusCode.Should().Be(StatusCodes.Status429TooManyRequests);
        int.Parse(resend6.Response.Headers["Retry-After"].ToString()).Should().BeInRange(1, 3600);
        var r6Json = await JsonNode.ParseAsync(resend6.Response.Body);
        r6Json!["errorCode"]!.GetValue<string>().Should().Be("RATE_LIMITED");

        var otherIpResend = await SendJsonAsync(enabledFactory, "198.51.100.21", "/api/tracking/resend",
            new TrackingResend { SoDienThoai = "0909998888", Email = "nobody@test.vn" });
        otherIpResend.Response.StatusCode.Should().Be(StatusCodes.Status202Accepted);
    }

    private static async Task<(HttpContext Context, HttpResponse Response)>
        SendJsonAsync<T>(WebApplicationFactory<Program> factory, string ip, string path, T payload)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(payload, JsonOptions);
        var ctx = await factory.Server.SendAsync(httpContext =>
        {
            httpContext.Connection.RemoteIpAddress = IPAddress.Parse(ip);
            httpContext.Request.Scheme = "https";
            httpContext.Request.Method = "POST";
            httpContext.Request.Path = path;
            httpContext.Request.ContentType = "application/json";
            httpContext.Request.Body = new MemoryStream(bytes);
        });
        return (ctx, ctx.Response);
    }
}
