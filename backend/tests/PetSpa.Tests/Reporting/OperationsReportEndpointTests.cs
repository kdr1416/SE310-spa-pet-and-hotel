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

public class OperationsReportEndpointTests
{
    private const string Endpoint = "/api/admin/reports/operations";

    [Fact]
    public async Task E71_Http_ChecksAuthenticationAndPermissionBeforeValidation()
    {
        using var factory = AuthApplicationFactory.Create(Seed);
        using var guest = factory.CreateClient();
        using var staff = AuthorizedClient(factory, 2);

        using var guestResponse = await guest.GetAsync(Endpoint);
        using var staffResponse = await staff.GetAsync(Endpoint + "?nhom=nam");

        guestResponse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        staffResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await AssertErrorAsync(guestResponse, "UNAUTHENTICATED");
        await AssertErrorAsync(staffResponse, "FORBIDDEN");
    }

    [Fact]
    public async Task E71_Http_ReturnsOperationsReportJsonContract()
    {
        using var factory = AuthApplicationFactory.Create(Seed);
        using var admin = AuthorizedClient(factory, 1);

        using var response = await admin.GetAsync(Endpoint + "?tuNgay=2026-11-20&denNgay=2026-11-21&nhom=ngay");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        var data = doc.RootElement.GetProperty("data");
        var tongQuan = data.GetProperty("tongQuan");

        tongQuan.GetProperty("soBooking").GetInt32().Should().Be(2);
        tongQuan.GetProperty("bookingMoi").GetProperty("public").GetInt32().Should().Be(1);
        tongQuan.GetProperty("bookingMoi").GetProperty("quay").GetInt32().Should().Be(1);
        tongQuan.GetProperty("bookingMoi").GetProperty("tong").GetInt32().Should().Be(2);
        tongQuan.GetProperty("huyTheoLoai").GetProperty("khac").GetInt32().Should().Be(1);
        tongQuan.GetProperty("soPet").GetProperty("combo").GetInt32().Should().Be(1);
        tongQuan.GetProperty("soSanhKyTruoc").GetProperty("soBooking").GetProperty("kyTruocTuNgay").GetString().Should().Be("2026-11-18");

        data.GetProperty("chuoi").GetArrayLength().Should().Be(2);
        data.GetProperty("heatmap").GetArrayLength().Should().Be(7);
    }

    private static async Task AssertErrorAsync(HttpResponseMessage response, string code)
    {
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        json.RootElement.GetProperty("errorCode").GetString().Should().Be(code);
        json.RootElement.GetProperty("traceId").GetString().Should().NotBeNullOrEmpty();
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
            new NhanVien { Id = 2, IsActive = true, VaiTro = Role.STAFF, TenNhanVien = "Kỹ thuật viên", TenDangNhap = "staff" });
        db.QuyenSet.Add(new Quyen { MaQuyen = "REPORT_READ", TenQuyen = "REPORT_READ" });
        db.NhanVienQuyenSet.Add(new NhanVienQuyen { NhanVienId = 1, MaQuyen = "REPORT_READ", CapBoiId = 1 });

        db.CaLamViecSet.Add(new CaLamViec { Id = 1, TenCa = "Ca sáng", GioBatDau = new(8, 0), GioKetThuc = new(12, 0), IsActive = true });
        db.LoaiPhongSet.Add(new LoaiPhong { Id = 1, TenPhong = "Phòng VIP", GiaMoiDem = 300_000m, SoLuongPhong = 5, IsActive = true });
        db.KhachHangSet.Add(new KhachHang { Id = 1, HoTen = "Khách test" });
        db.ThuCungSet.Add(new ThuCung { Id = 1, KhachHangId = 1, TenThuCung = "Mochi" });
        db.KhungGioDatLichSet.Add(new KhungGioDatLich
        {
            Id = 1, Ngay = new(2026, 11, 20), CaLamViecId = 1,
            TongSlot = 4, SlotDaDat = 2, TranPhut = 240, PhutDaGiu = 60, MoNhanKhach = true
        });

        var createdUtc = new DateTimeOffset(2026, 11, 20, 5, 0, 0, TimeSpan.Zero);
        db.DonDatLichSet.AddRange(
            new DonDatLich
            {
                Id = 1, KhachHangId = 1, KhungGioId = 1, TrangThai = BookingState.CONFIRMED,
                TaoBoiId = null, MocCuoiCa = createdUtc, CreatedAt = createdUtc, UpdatedAt = createdUtc, RequestId = Guid.NewGuid()
            },
            new DonDatLich
            {
                Id = 2, KhachHangId = 1, KhungGioId = 1, TrangThai = BookingState.CANCELLED, LoaiHuy = null,
                TaoBoiId = 1, MocCuoiCa = createdUtc, CreatedAt = createdUtc, UpdatedAt = createdUtc, RequestId = Guid.NewGuid()
            });

        db.ChiTietDonSet.Add(new ChiTietDon
        {
            Id = 1, DonDatLichId = 1, ThuCungId = 1, TenPetSnapshot = "ComboPet",
            TrangThaiChamSoc = PetCareState.WAITING, LoaiPhongId = 1
        });
        db.DichVuTrongDonSet.Add(new DichVuTrongDon
        {
            Id = 1, ChiTietDonId = 1, KhungGioId = 1, TrangThai = OrderServiceState.CHO_THUC_HIEN, ThoiLuongSnapshot = 45
        });

        db.SaveChanges();
    }
}
