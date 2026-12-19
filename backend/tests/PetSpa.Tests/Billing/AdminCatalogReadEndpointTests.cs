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
using PetSpa.Core.DTOs.Billing;
using PetSpa.Core.Entities.Billing;
using PetSpa.Core.Entities.Identity;
using PetSpa.Core.Enums;
using PetSpa.Tests.Infrastructure;

namespace PetSpa.Tests.Billing;

// S3-C4a E30r: GET /api/admin/catalog returns inactive catalog items for SYSTEM_CONFIG holders.
public sealed class AdminCatalogReadEndpointTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static HttpClient CreateClient(WebApplicationFactory<Program> factory, int employeeId, Role role)
    {
        var descriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity([
                new Claim("id", employeeId.ToString()),
                new Claim("username", $"user_{employeeId}"),
                new Claim("role", role.ToString())
            ]),
            Expires = DateTime.UtcNow.AddHours(1),
            Issuer = "PetSpaApi",
            Audience = "PetSpaClient",
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(AuthApplicationFactory.TestJwtSecret)),
                SecurityAlgorithms.HmacSha256Signature)
        };
        var handler = new JwtSecurityTokenHandler();
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", handler.WriteToken(handler.CreateToken(descriptor)));
        return client;
    }

    private static void SeedData(PetSpaDbContext db)
    {
        db.NhanVienSet.AddRange(
            new NhanVien { Id = 1, TenDangNhap = "admin", TenNhanVien = "Admin", VaiTro = Role.ADMIN, IsActive = true },
            new NhanVien { Id = 2, TenDangNhap = "staff", TenNhanVien = "Staff", VaiTro = Role.STAFF, IsActive = true });
        db.QuyenSet.Add(new Quyen { MaQuyen = "SYSTEM_CONFIG", TenQuyen = "Cấu hình hệ thống" });
        db.NhanVienQuyenSet.Add(new NhanVienQuyen { NhanVienId = 1, MaQuyen = "SYSTEM_CONFIG" });

        (SizeBand Code, decimal From, decimal? To)[] bands =
            [(SizeBand.S, 0m, 5m), (SizeBand.M, 5m, 15m), (SizeBand.L, 15m, 25m), (SizeBand.XL, 25m, null)];
        for (var i = 0; i < bands.Length; i++)
            db.HeSoCanNangSet.Add(new HeSoCanNang { Id = i + 1, MaSize = bands[i].Code, CanNangTu = bands[i].From, CanNangDen = bands[i].To });

        db.DichVuSet.AddRange(
            new DichVu { Id = 1, TenDichVu = "Tắm", LoaiDichVu = "SPA", ThoiLuongPhut = 60, IsActive = true },
            new DichVu { Id = 2, TenDichVu = "Cắt tỉa cũ", LoaiDichVu = "SPA", ThoiLuongPhut = 90, IsActive = false });
        db.ComboSet.AddRange(
            new Combo { Id = 1, TenCombo = "Combo legacy", IsActive = true },
            new Combo { Id = 2, TenCombo = "Combo đã tắt", IsActive = false });
        db.ChiTietComboSet.AddRange(
            new ChiTietCombo { ComboId = 1, DichVuId = 1 },
            new ChiTietCombo { ComboId = 1, DichVuId = 2 },
            new ChiTietCombo { ComboId = 2, DichVuId = 1 });
        for (var sizeId = 1; sizeId <= 4; sizeId++)
        {
            db.BangGiaSizeSet.Add(new BangGiaSize { DichVuId = 1, SizeId = sizeId, DonGia = 100_000m * sizeId });
            db.BangGiaSizeSet.Add(new BangGiaSize { DichVuId = 2, SizeId = sizeId, DonGia = 80_000m * sizeId });
            db.BangGiaSizeSet.Add(new BangGiaSize { ComboId = 1, SizeId = sizeId, DonGia = 150_000m * sizeId });
            db.BangGiaSizeSet.Add(new BangGiaSize { ComboId = 2, SizeId = sizeId, DonGia = 90_000m * sizeId });
        }

        db.LoaiPhongSet.AddRange(
            new LoaiPhong { Id = 1, TenPhong = "Phòng thường", GiaMoiDem = 200_000m, SoLuongPhong = 5, IsActive = true },
            new LoaiPhong { Id = 2, TenPhong = "Phòng VIP cũ", GiaMoiDem = 400_000m, SoLuongPhong = 0, IsActive = false });
        db.SaveChanges();
    }

    private static async Task<ApiResponse<CatalogDto>> ReadAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ApiResponse<CatalogDto>>(JsonOptions))!;

    [Fact]
    public async Task Anonymous_Returns401()
    {
        using var factory = AuthApplicationFactory.Create(SeedData);
        using var anon = factory.CreateClient();

        var response = await anon.GetAsync("/api/admin/catalog");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task StaffWithoutSystemConfig_Returns403_Forbidden()
    {
        using var factory = AuthApplicationFactory.Create(SeedData);
        using var staff = CreateClient(factory, 2, Role.STAFF);

        var response = await staff.GetAsync("/api/admin/catalog");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ReadAsync(response)).ErrorCode.Should().Be("FORBIDDEN");
    }

    [Fact]
    public async Task Admin_ReturnsInactiveServicesCombosAndRooms()
    {
        using var factory = AuthApplicationFactory.Create(SeedData);
        using var admin = CreateClient(factory, 1, Role.ADMIN);

        var response = await admin.GetAsync("/api/admin/catalog");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var catalog = (await ReadAsync(response)).Data!;
        catalog.DichVu.Select(s => s.MaDichVu).Should().Equal(1, 2);
        catalog.DichVu.Should().Contain(s => s.MaDichVu == 2 && !s.DangHoatDong);
        catalog.Combo.Select(c => c.MaCombo).Should().Equal(1, 2);
        catalog.Combo.Should().Contain(c => c.MaCombo == 2 && !c.DangHoatDong);
        catalog.LoaiPhong.Select(r => r.MaLoaiPhong).Should().Equal(1, 2);
        catalog.LoaiPhong.Should().Contain(r => r.MaLoaiPhong == 2 && !r.DangHoatDong);
        catalog.KhoangSize.Should().HaveCount(4);
        catalog.DichVu.Should().OnlyContain(s => s.BangGia.Count == 4);
    }

    [Fact]
    public async Task Admin_DepositPolicy_MatchesPublicCatalog()
    {
        using var factory = AuthApplicationFactory.Create(db =>
        {
            SeedData(db);
            db.CauHinhHeThongSet.Add(new PetSpa.Core.Entities.Scheduling.CauHinhHeThong
            {
                Khoa = "EXTENSION_SETTINGS", GiaTri = "{\"cocHotel\":true,\"giuCho\":true}", PhienBan = 1,
                SuaBoiId = 1, CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow
            });
            db.SaveChanges();
        });
        using var admin = CreateClient(factory, 1, Role.ADMIN);
        using var anon = factory.CreateClient();

        var adminPolicy = (await ReadAsync(await admin.GetAsync("/api/admin/catalog"))).Data!.ChinhSachCoc;
        var publicPolicy = (await ReadAsync(await anon.GetAsync("/api/catalog"))).Data!.ChinhSachCoc;

        adminPolicy.YeuCauCocHotel.Should().BeTrue();
        adminPolicy.TyLe.Should().Be(0.30m);
        publicPolicy.Should().BeEquivalentTo(adminPolicy);
    }

    [Fact]
    public async Task Admin_LegacyComboKeepsInactiveComponent()
    {
        using var factory = AuthApplicationFactory.Create(SeedData);
        using var admin = CreateClient(factory, 1, Role.ADMIN);

        var catalog = (await ReadAsync(await admin.GetAsync("/api/admin/catalog"))).Data!;

        var legacy = catalog.Combo.Single(c => c.MaCombo == 1);
        legacy.ThanhPhan.Select(s => s.MaDichVu).Should().BeEquivalentTo([1, 2]);
        legacy.ThanhPhan.Single(s => s.MaDichVu == 2).DangHoatDong.Should().BeFalse();
    }

    [Fact]
    public async Task PublicCatalog_StillActiveOnly()
    {
        using var factory = AuthApplicationFactory.Create(SeedData);
        using var anon = factory.CreateClient();

        var response = await anon.GetAsync("/api/catalog");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var catalog = (await ReadAsync(response)).Data!;
        catalog.DichVu.Select(s => s.MaDichVu).Should().Equal(1);
        catalog.Combo.Select(c => c.MaCombo).Should().Equal(1);
        catalog.LoaiPhong.Select(r => r.MaLoaiPhong).Should().Equal(1);
    }
}
