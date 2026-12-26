using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.IdentityModel.Tokens;
using PetSpa.Api.Data;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Scheduling;
using PetSpa.Core.Entities.Billing;
using PetSpa.Core.Entities.Booking;
using PetSpa.Core.Entities.Identity;
using PetSpa.Core.Entities.Scheduling;
using PetSpa.Core.Enums;
using PetSpa.Tests.Infrastructure;

namespace PetSpa.Tests.Scheduling;

// S3-C4a E34d: GET /api/admin/slots?tuNgay&denNgay lists existing slots for SYSTEM_CONFIG holders.
public sealed class AdminSlotsReadEndpointTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly DateOnly D = new(2027, 1, 10);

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
        db.NhanVienSet.AddRange(
            new NhanVien { Id = 1, TenDangNhap = "admin", TenNhanVien = "Admin", VaiTro = Role.ADMIN, IsActive = true },
            new NhanVien { Id = 2, TenDangNhap = "staff", TenNhanVien = "Staff", VaiTro = Role.STAFF, IsActive = true });
        db.QuyenSet.Add(new Quyen { MaQuyen = "SYSTEM_CONFIG", TenQuyen = "SYSTEM_CONFIG" });
        db.NhanVienQuyenSet.Add(new NhanVienQuyen { NhanVienId = 1, MaQuyen = "SYSTEM_CONFIG" });

        // Shift 1 starts later than shift 2, so ordering must follow gioBatDau, not id.
        db.CaLamViecSet.AddRange(
            new CaLamViec
            {
                Id = 1, TenCa = "Ca Chiều", GioBatDau = new TimeOnly(13, 0), GioKetThuc = new TimeOnly(17, 0),
                SucChuaPet = 6, TranPhut = 360, IsActive = true
            },
            new CaLamViec
            {
                Id = 2, TenCa = "Ca Sáng", GioBatDau = new TimeOnly(8, 0), GioKetThuc = new TimeOnly(12, 0),
                SucChuaPet = 6, TranPhut = 360, IsActive = true
            });

        db.KhungGioDatLichSet.AddRange(
            new KhungGioDatLich
            {
                Id = 10, CaLamViecId = 1, Ngay = D.AddDays(2), MoNhanKhach = false,
                TongSlot = 6, SlotDaDat = 0, TranPhut = 360, PhutDaGiu = 0
            },
            new KhungGioDatLich
            {
                Id = 11, CaLamViecId = 1, Ngay = D, MoNhanKhach = true,
                TongSlot = 6, SlotDaDat = 3, TranPhut = 360, PhutDaGiu = 90
            },
            new KhungGioDatLich
            {
                Id = 12, CaLamViecId = 2, Ngay = D, MoNhanKhach = true,
                TongSlot = 5, SlotDaDat = 0, TranPhut = 300, PhutDaGiu = 0
            },
            new KhungGioDatLich
            {
                Id = 13, CaLamViecId = 2, Ngay = D.AddDays(40), MoNhanKhach = true,
                TongSlot = 6, SlotDaDat = 0, TranPhut = 360, PhutDaGiu = 0
            });
        db.SaveChanges();
    }

    private static string Day(DateOnly day) => day.ToString("yyyy-MM-dd");

    [Fact]
    public async Task GetSlots_ReturnsMinutesLimitedByApprovedStaff()
    {
        using var factory = AuthApplicationFactory.Create(db =>
        {
            SeedData(db);
            db.QuyenSet.Add(new Quyen { MaQuyen = "CARE_UPDATE", TenQuyen = "Chăm sóc" });
            foreach (var id in new[] { 3, 4, 5, 6 })
            {
                db.NhanVienSet.Add(new NhanVien { Id = id, TenDangNhap = $"ktv{id}", TenNhanVien = $"KTV {id}",
                    VaiTro = Role.STAFF, IsActive = id != 6 });
                db.NhanVienQuyenSet.Add(new NhanVienQuyen { NhanVienId = id, MaQuyen = "CARE_UPDATE" });
            }
            db.CaLamViecSet.Single(c => c.Id == 1).IsActive = false;
            void AddSlot(int day, int shift, params int[] staff)
            {
                db.KhungGioDatLichSet.Add(new KhungGioDatLich
                {
                    Id = 100 + day, Ngay = D.AddDays(day), CaLamViecId = shift, MoNhanKhach = day != 4,
                    TongSlot = 5, SlotDaDat = day == 7 ? 5 : 1, TranPhut = 600, PhutDaGiu = 120
                });
                foreach (var id in staff)
                    db.DangKyCaSet.Add(new DangKyCa { Ngay = D.AddDays(day), CaLamViecId = shift,
                        NhanVienId = id, TrangThai = ShiftRegistrationState.APPROVED });
            }
            AddSlot(1, 2, 3);
            AddSlot(2, 2);
            AddSlot(3, 2, 3, 4, 5);
            AddSlot(4, 2, 3); // closed slot
            AddSlot(5, 1, 3); // inactive shift
            AddSlot(6, 2, 3);
            db.NgayNghiSet.Add(new NgayNghi { Ngay = D.AddDays(6), LyDo = "Nghỉ", TaoBoiId = 1 });
            AddSlot(7, 2, 3); // seats full
            AddSlot(8, 2, 2, 6); // missing permission and inactive staff
            AddSlot(9, 2, 3);
            db.DonDatLichSet.Add(new DonDatLich
            {
                RequestId = Guid.NewGuid(), KhungGioId = 109, TrangThai = BookingState.PENDING,
                TienCocDonDatLich = new TienCoc { HetHanAt = DateTimeOffset.UnixEpoch, TrangThaiYeuCau = DepositRequestState.CHO_THU },
                ChiTietDonDonDatLichItems = [new ChiTietDon
                {
                    TenPetSnapshot = "Milo", DichVuTrongDonChiTietDonItems = [new DichVuTrongDon
                    {
                        RequestId = Guid.NewGuid(), KhungGioId = 109, TenSnapshot = "Tắm", ThoiLuongSnapshot = 60
                    }]
                }]
            });
            db.SaveChanges();
        });
        using var admin = CreateClient(factory, 1, Role.ADMIN);
        var response = await admin.GetAsync($"/api/admin/slots?tuNgay={Day(D.AddDays(1))}&denNgay={Day(D.AddDays(9))}");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var slots = body.GetProperty("data").EnumerateArray().ToDictionary(s => s.GetProperty("maKhungGio").GetInt32());
        int Minutes(int day) => slots[100 + day].GetProperty("phutConLai").GetInt32();
        Minutes(1).Should().Be(120);
        Minutes(2).Should().Be(0);
        Minutes(3).Should().Be(480);
        Minutes(4).Should().Be(0);
        Minutes(5).Should().Be(0);
        Minutes(6).Should().Be(0);
        Minutes(7).Should().Be(120);
        Minutes(8).Should().Be(0);
        Minutes(9).Should().Be(180, "60 of the 120 held minutes have expired");
    }

    [Fact]
    public async Task Anonymous_Returns401()
    {
        using var factory = AuthApplicationFactory.Create(SeedData);
        using var anon = factory.CreateClient();

        var response = await anon.GetAsync($"/api/admin/slots?tuNgay={Day(D)}&denNgay={Day(D)}");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task StaffWithoutSystemConfig_Returns403()
    {
        using var factory = AuthApplicationFactory.Create(SeedData);
        using var staff = CreateClient(factory, 2, Role.STAFF);

        // No query at all: the grant is checked before the query is validated.
        var response = await staff.GetAsync("/api/admin/slots");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object>>(JsonOptions);
        body!.ErrorCode.Should().Be("FORBIDDEN");
    }

    public static TheoryData<string, string, string> InvalidQueries => new()
    {
        { $"denNgay={Day(D)}", "VALIDATION_FAILED", "tuNgay" },
        { $"tuNgay=&denNgay={Day(D)}", "VALIDATION_FAILED", "tuNgay" },
        { $"tuNgay=2027/01/10&denNgay={Day(D)}", "VALIDATION_FAILED", "tuNgay" },
        { $"tuNgay={Day(D)}", "VALIDATION_FAILED", "denNgay" },
        { $"tuNgay={Day(D)}&denNgay=10-01-2027", "VALIDATION_FAILED", "denNgay" },
        { $"tuNgay={Day(D)}&denNgay={Day(D.AddDays(-1))}", "INVALID_DATE_RANGE", "denNgay" },
        { $"tuNgay={Day(D)}&denNgay={Day(D.AddDays(31))}", "INVALID_DATE_RANGE", "denNgay" },
    };

    [Theory]
    [MemberData(nameof(InvalidQueries))]
    public async Task InvalidQuery_Returns400(string query, string errorCode, string field)
    {
        using var factory = AuthApplicationFactory.Create(SeedData);
        using var admin = CreateClient(factory, 1, Role.ADMIN);

        var response = await admin.GetAsync($"/api/admin/slots?{query}");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = (await response.Content.ReadFromJsonAsync<ApiResponse<object>>(JsonOptions))!;
        body.ErrorCode.Should().Be(errorCode);
        body.Errors!.Select(e => e.Field).Should().Equal(field);
    }

    [Fact]
    public async Task ThirtyOneDays_Returns200()
    {
        using var factory = AuthApplicationFactory.Create(SeedData);
        using var admin = CreateClient(factory, 1, Role.ADMIN);

        var response = await admin.GetAsync($"/api/admin/slots?tuNgay={Day(D)}&denNgay={Day(D.AddDays(30))}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = (await response.Content.ReadFromJsonAsync<ApiResponse<List<SlotDto>>>(JsonOptions))!;
        body.Data!.Select(s => s.MaKhungGio).Should().Equal(12, 11, 10);
    }

    [Fact]
    public async Task ReturnsExistingSlotsOrderedWithCounters()
    {
        using var factory = AuthApplicationFactory.Create(SeedData);
        using var admin = CreateClient(factory, 1, Role.ADMIN);

        var response = await admin.GetAsync($"/api/admin/slots?tuNgay={Day(D)}&denNgay={Day(D.AddDays(2))}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var slots = (await response.Content.ReadFromJsonAsync<ApiResponse<List<SlotDto>>>(JsonOptions))!.Data!;
        slots.Select(s => (s.Ngay, s.MaCa)).Should().Equal((D, 2), (D, 1), (D.AddDays(2), 1));
        slots.Should().NotContain(s => s.Ngay == D.AddDays(1));

        var busy = slots.Single(s => s.MaKhungGio == 11);
        busy.SlotDaDat.Should().Be(3);
        busy.PhutDaGiu.Should().Be(90);
        busy.TongSlot.Should().Be(6);
        busy.TranPhut.Should().Be(360);
        busy.MoNhanKhach.Should().BeTrue();
        slots.Single(s => s.MaKhungGio == 10).MoNhanKhach.Should().BeFalse();
    }
}
