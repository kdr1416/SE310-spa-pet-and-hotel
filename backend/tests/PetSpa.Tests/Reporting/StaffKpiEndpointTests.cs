using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using PetSpa.Api.Data;
using PetSpa.Api.Services.Identity;
using PetSpa.Core.Entities.Billing;
using PetSpa.Core.Entities.Booking;
using PetSpa.Core.Entities.Identity;
using PetSpa.Core.Entities.Scheduling;
using PetSpa.Core.Enums;
using PetSpa.Tests.Infrastructure;
using Xunit;

namespace PetSpa.Tests.Reporting;

public class StaffKpiEndpointTests
{
    private const string Kpi = "/api/admin/reports/staff-kpi";
    private static readonly DateOnly Day = new(2026, 11, 20);
    private static readonly DateTimeOffset ShiftEnd = new(2026, 11, 20, 5, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("2035-01-01T16:59:59Z", 0)]
    [InlineData("2035-01-01T17:00:00Z", 1)]
    [InlineData("2035-01-02T16:59:59Z", 1)]
    [InlineData("2035-01-02T17:00:00Z", 0)]
    public async Task E69_UsesExactVietnameseMidnightBoundaries(string readyAt, int completed)
    {
        using var factory = AuthApplicationFactory.Create(db =>
        {
            Seed(db);
            foreach (var pet in db.ChiTietDonSet) pet.ReadyAt = null;
            db.ChiTietDonSet.Find(1)!.ReadyAt = DateTimeOffset.Parse(readyAt);
            db.SaveChanges();
        });
        using var client = AuthorizedClient(factory, 1);
        using var response = await client.GetAsync(Kpi + "?tuNgay=2035-01-02&denNgay=2035-01-02");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var row = json.RootElement.GetProperty("data").GetProperty("items").EnumerateArray().Single(x => x.GetProperty("maNhanVien").GetInt32() == 1);
        Assert.Equal(completed, row.GetProperty("soPetHoanTat").GetInt32());
        Assert.Equal(completed * 35, row.GetProperty("phutDichVu").GetInt32());
    }
    [Fact]
    public async Task E69_UsesCurrentAssigneeAndVietnameseDayForKpi()
    {
        using var factory = AuthApplicationFactory.Create(Seed);
        using var admin = AuthorizedClient(factory, 1);
        using var response = await admin.GetAsync(Kpi + "?tuNgay=2026-11-20&denNgay=2026-11-21");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        var items = document.RootElement.GetProperty("data").GetProperty("items").EnumerateArray().ToArray();
        items.Select(item => item.GetProperty("maNhanVien").GetInt32()).Should().Equal(1, 2);

        items[0].GetProperty("tenNhanVien").GetString().Should().Be("Quản trị");
        items[0].GetProperty("soCaApproved").GetInt32().Should().Be(2);
        items[0].GetProperty("soPetHoanTat").GetInt32().Should().Be(2);
        items[0].GetProperty("phutDichVu").GetInt32().Should().Be(95);
        items[0].GetProperty("petTrenCa").GetDecimal().Should().Be(1m);
        items[0].GetProperty("tyLeDungHan").GetDecimal().Should().Be(0.5m);

        items[1].GetProperty("soCaApproved").GetInt32().Should().Be(0);
        items[1].GetProperty("soPetHoanTat").GetInt32().Should().Be(1);
        items[1].GetProperty("phutDichVu").GetInt32().Should().Be(0);
        items[1].GetProperty("petTrenCa").ValueKind.Should().Be(JsonValueKind.Null);
        items[1].GetProperty("tyLeDungHan").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task E69_ReturnsClippedBucketsOnlyWhenGroupingIsRequested()
    {
        using var factory = AuthApplicationFactory.Create(Seed);
        using var admin = AuthorizedClient(factory, 1);
        const string range = "?tuNgay=2026-11-18&denNgay=2026-11-24";
        using var legacy = await admin.GetAsync(Kpi + range);
        using var grouped = await admin.GetAsync(Kpi + range + "&nhom=tuan");
        legacy.EnsureSuccessStatusCode();
        grouped.EnsureSuccessStatusCode();
        using var legacyJson = JsonDocument.Parse(await legacy.Content.ReadAsStringAsync());
        using var groupedJson = JsonDocument.Parse(await grouped.Content.ReadAsStringAsync());
        var original = legacyJson.RootElement.GetProperty("data").GetProperty("items")[0];
        var item = groupedJson.RootElement.GetProperty("data").GetProperty("items")[0];
        original.EnumerateObject().Select(property => property.Name).Should().BeEquivalentTo(
            "maNhanVien", "tenNhanVien", "soCaApproved", "soPetHoanTat", "phutDichVu", "petTrenCa", "tyLeDungHan");
        var buckets = item.GetProperty("chuoi").EnumerateArray().ToArray();
        buckets.Select(bucket => bucket.GetProperty("kyTuNgay").GetString()).Should().Equal("2026-11-18", "2026-11-23");
        buckets.Select(bucket => bucket.GetProperty("kyDenNgay").GetString()).Should().Equal("2026-11-22", "2026-11-24");
        buckets.Sum(bucket => bucket.GetProperty("soPetHoanTat").GetInt32()).Should().Be(item.GetProperty("soPetHoanTat").GetInt32());
        buckets.Sum(bucket => bucket.GetProperty("soCaApproved").GetInt32()).Should().Be(item.GetProperty("soCaApproved").GetInt32());
        buckets[1].GetProperty("petTrenCa").ValueKind.Should().Be(JsonValueKind.Null);
        item.GetProperty("diemDanhGiaTb").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task E69_ChecksAuthenticationAndPermissionBeforeDateValidation()
    {
        using var factory = AuthApplicationFactory.Create(Seed);
        using var guest = factory.CreateClient();
        using var staff = AuthorizedClient(factory, 2);
        using var guestResponse = await guest.GetAsync(Kpi);
        using var staffResponse = await staff.GetAsync(Kpi);

        guestResponse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        staffResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await AssertErrorAsync(guestResponse, "UNAUTHENTICATED");
        await AssertErrorAsync(staffResponse, "FORBIDDEN");
    }

    [Theory]
    [InlineData("?denNgay=2026-11-20", "VALIDATION_FAILED", "tuNgay")]
    [InlineData("?tuNgay=2026-11-20", "VALIDATION_FAILED", "denNgay")]
    [InlineData("?tuNgay=2026-13-01&denNgay=2026-11-20", "VALIDATION_FAILED", "tuNgay")]
    [InlineData("?tuNgay=2026-1-01&denNgay=2026-11-20", "VALIDATION_FAILED", "tuNgay")]
    [InlineData("?tuNgay=2026-11-22&denNgay=2026-11-21", "INVALID_DATE_RANGE", "denNgay")]
    [InlineData("?tuNgay=1999-12-31&denNgay=2000-01-01", "INVALID_DATE_RANGE", "tuNgay")]
    [InlineData("?tuNgay=2026-07-01&denNgay=2026-10-01", "INVALID_DATE_RANGE", "denNgay")]
    public async Task E69_ReturnsContractErrorForInvalidDates(string query, string code, string field)
    {
        using var factory = AuthApplicationFactory.Create(Seed);
        using var admin = AuthorizedClient(factory, 1);
        using var response = await admin.GetAsync(Kpi + query);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        await AssertErrorAsync(response, code, field);
    }

    [Theory]
    [InlineData("nhom=", "2026-01-02", HttpStatusCode.BadRequest)]
    [InlineData("nhom=nam", "2026-01-02", HttpStatusCode.BadRequest)]
    [InlineData("nhom=tuan", "2027-01-01", HttpStatusCode.OK)]
    [InlineData("nhom=thang", "2027-01-02", HttpStatusCode.BadRequest)]
    public async Task E69_ValidatesExplicitGroupingAndGroupedRange(string grouping, string to, HttpStatusCode status)
    {
        using var factory = AuthApplicationFactory.Create(Seed);
        using var admin = AuthorizedClient(factory, 1);
        using var response = await admin.GetAsync(Kpi + $"?tuNgay=2026-01-01&denNgay={to}&{grouping}");
        Assert.Equal(status, response.StatusCode);
    }

    [Theory]
    [InlineData("2026-07-01", "2026-09-30")]
    [InlineData("2030-01-01", "2030-01-01")]
    [InlineData("9999-12-31", "9999-12-31")]
    public async Task E69_AcceptsInclusiveRangeAndEmptyPeriods(string from, string to)
    {
        using var factory = AuthApplicationFactory.Create(Seed);
        using var admin = AuthorizedClient(factory, 1);
        using var response = await admin.GetAsync(Kpi + $"?tuNgay={from}&denNgay={to}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        var rows = json.RootElement.GetProperty("data").GetProperty("items").EnumerateArray();
        rows.Should().OnlyContain(row => row.GetProperty("soCaApproved").GetInt32() == 0
            && row.GetProperty("soPetHoanTat").GetInt32() == 0);
    }

    [Fact]
    public async Task E27_ReportsOnlyAssignedNonCancelledPetsForTheEmployeeAndShift()
    {
        using var factory = AuthApplicationFactory.Create(Seed);
        using var admin = AuthorizedClient(factory, 1);
        using var response = await admin.GetAsync("/api/internal/work-schedule?tuNgay=2026-11-20&denNgay=2026-11-21&maNhanVien=1");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        var counts = json.RootElement.GetProperty("data").EnumerateArray()
            .Select(row => row.GetProperty("soPetDuocGan").GetInt32());
        counts.Should().Equal(2, 1);
    }

    private static async Task AssertErrorAsync(HttpResponseMessage response, string code, string? field = null)
    {
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        var root = json.RootElement;
        root.GetProperty("errorCode").GetString().Should().Be(code);
        root.GetProperty("traceId").GetString().Should().NotBeNullOrEmpty();
        if (field is not null)
            root.GetProperty("errors")[0].GetProperty("field").GetString().Should().Be(field);
    }

    private static HttpClient AuthorizedClient(WebApplicationFactory<Program> factory, int employeeId)
    {
        var client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        var employee = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>().NhanVienSet.Find(employeeId)!;
        var token = scope.ServiceProvider.GetRequiredService<ITokenService>().GenerateToken(employee).Token;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static void Seed(PetSpaDbContext db)
    {
        db.NhanVienSet.AddRange(
            new NhanVien { Id = 1, IsActive = true, VaiTro = Role.ADMIN, TenNhanVien = "Quản trị", TenDangNhap = "admin" },
            new NhanVien { Id = 2, IsActive = true, VaiTro = Role.STAFF, TenNhanVien = "Kỹ thuật viên", TenDangNhap = "staff" },
            new NhanVien { Id = 3, IsActive = false, VaiTro = Role.STAFF, TenNhanVien = "Đã khóa", TenDangNhap = "inactive" });
        db.QuyenSet.AddRange(
            new Quyen { MaQuyen = "REPORT_READ", TenQuyen = "REPORT_READ" },
            new Quyen { MaQuyen = "SCHEDULE_REGISTER", TenQuyen = "SCHEDULE_REGISTER" });
        db.NhanVienQuyenSet.AddRange(
            new NhanVienQuyen { NhanVienId = 1, MaQuyen = "REPORT_READ", CapBoiId = 1 },
            new NhanVienQuyen { NhanVienId = 1, MaQuyen = "SCHEDULE_REGISTER", CapBoiId = 1 });

        db.CaLamViecSet.Add(new CaLamViec { Id = 1, TenCa = "Ca sáng", GioBatDau = new(8, 0), GioKetThuc = new(12, 0) });
        db.DotDangKyCaSet.Add(new DotDangKyCa { Id = 1, TuNgay = Day, DenNgay = Day.AddDays(1), TaoBoiId = 1 });
        db.DangKyCaSet.AddRange(
            new DangKyCa { Id = 1, DotId = 1, NhanVienId = 1, Ngay = Day, CaLamViecId = 1, TrangThai = ShiftRegistrationState.APPROVED },
            new DangKyCa { Id = 2, DotId = 1, NhanVienId = 1, Ngay = Day.AddDays(1), CaLamViecId = 1, TrangThai = ShiftRegistrationState.APPROVED },
            new DangKyCa { Id = 3, DotId = 1, NhanVienId = 2, Ngay = Day, CaLamViecId = 1, TrangThai = ShiftRegistrationState.PENDING },
            new DangKyCa { Id = 4, DotId = 1, NhanVienId = 1, Ngay = Day.AddDays(-1), CaLamViecId = 1, TrangThai = ShiftRegistrationState.APPROVED });

        db.KhachHangSet.Add(new KhachHang { Id = 1, HoTen = "Khách test" });
        db.ThuCungSet.Add(new ThuCung { Id = 1, KhachHangId = 1, TenThuCung = "Mochi" });
        db.KhungGioDatLichSet.AddRange(
            new KhungGioDatLich { Id = 1, Ngay = Day, CaLamViecId = 1 },
            new KhungGioDatLich { Id = 2, Ngay = Day.AddDays(1), CaLamViecId = 1 });
        db.DonDatLichSet.AddRange(
            new DonDatLich { Id = 1, KhachHangId = 1, KhungGioId = 1, MocCuoiCa = ShiftEnd, RequestId = Guid.NewGuid() },
            new DonDatLich { Id = 2, KhachHangId = 1, KhungGioId = 2, MocCuoiCa = ShiftEnd.AddDays(1), RequestId = Guid.NewGuid() });

        db.ChiTietDonSet.AddRange(
            Pet(1, 1, 1, PetCareState.DONE, ShiftEnd),
            Pet(2, 1, 1, PetCareState.READY, ShiftEnd.AddMinutes(1)),
            Pet(3, 2, 1, PetCareState.READY, ShiftEnd),
            Pet(4, 3, 1, PetCareState.READY, ShiftEnd),
            Pet(5, 1, 2, PetCareState.READY, new DateTimeOffset(2026, 11, 21, 17, 30, 0, TimeSpan.Zero)),
            Pet(6, 1, 1, PetCareState.CANCELLED, null));
        db.DichVuTrongDonSet.AddRange(
            new DichVuTrongDon { Id = 1, ChiTietDonId = 1, KhungGioId = 1, ThoiLuongSnapshot = 35 },
            new DichVuTrongDon { Id = 2, ChiTietDonId = 2, KhungGioId = 1, ThoiLuongSnapshot = 60 },
            new DichVuTrongDon { Id = 3, ChiTietDonId = 4, KhungGioId = 1, ThoiLuongSnapshot = 90 },
            new DichVuTrongDon { Id = 4, ChiTietDonId = 5, KhungGioId = 2, ThoiLuongSnapshot = 120 });
        db.SaveChanges();
    }

    private static ChiTietDon Pet(int id, int employeeId, int bookingId, PetCareState state, DateTimeOffset? readyAt) =>
        new()
        {
            Id = id, DonDatLichId = bookingId, ThuCungId = 1, TenPetSnapshot = "Mochi",
            NhanVienId = employeeId, TrangThaiChamSoc = state, ReadyAt = readyAt
        };
}
