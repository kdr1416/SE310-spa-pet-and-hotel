using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using PetSpa.Api.Data;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Billing;
using PetSpa.Core.Entities.Billing;
using PetSpa.Core.Entities.Booking;
using PetSpa.Core.Entities.Identity;
using PetSpa.Core.Entities.Scheduling;
using PetSpa.Core.Enums;
using PetSpa.Tests.Infrastructure;

namespace PetSpa.Tests.Billing;

public sealed class AdminCatalogEndpointTests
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

    private static void SeedData(PetSpaDbContext db)
    {
        var admin = new NhanVien
        {
            Id = 1,
            TenDangNhap = "admin",
            TenNhanVien = "Admin",
            VaiTro = Role.ADMIN,
            IsActive = true
        };
        var staffNoConfig = new NhanVien
        {
            Id = 2,
            TenDangNhap = "staff",
            TenNhanVien = "Staff",
            VaiTro = Role.STAFF,
            IsActive = true
        };
        var staffWithConfig = new NhanVien
        {
            Id = 3,
            TenDangNhap = "config_staff",
            TenNhanVien = "Config Staff",
            VaiTro = Role.STAFF,
            IsActive = true
        };

        db.NhanVienSet.AddRange(admin, staffNoConfig, staffWithConfig);
        db.QuyenSet.Add(new Quyen { MaQuyen = "SYSTEM_CONFIG", TenQuyen = "Cấu hình hệ thống" });
        db.NhanVienQuyenSet.AddRange(
            new NhanVienQuyen { NhanVienId = 1, MaQuyen = "SYSTEM_CONFIG" },
            new NhanVienQuyen { NhanVienId = 3, MaQuyen = "SYSTEM_CONFIG" });

        (SizeBand Code, decimal From, decimal? To)[] bands =
            [(SizeBand.S, 0m, 5m), (SizeBand.M, 5m, 15m), (SizeBand.L, 15m, 25m), (SizeBand.XL, 25m, null)];
        for (var i = 0; i < bands.Length; i++)
        {
            db.HeSoCanNangSet.Add(new HeSoCanNang
            {
                Id = i + 1,
                MaSize = bands[i].Code,
                CanNangTu = bands[i].From,
                CanNangDen = bands[i].To
            });
        }

        var s1 = new DichVu
        {
            Id = 1,
            TenDichVu = "Tắm vệ sinh",
            LoaiDichVu = "SPA",
            ThoiLuongPhut = 60,
            YeuCauTiemChung = false,
            IsActive = true,
            MoTa = "Tắm cơ bản"
        };
        var s2 = new DichVu
        {
            Id = 2,
            TenDichVu = "Cắt móng",
            LoaiDichVu = "SPA",
            ThoiLuongPhut = 30,
            YeuCauTiemChung = false,
            IsActive = true,
            MoTa = "Cắt mài móng"
        };
        db.DichVuSet.AddRange(s1, s2);

        for (var sizeId = 1; sizeId <= 4; sizeId++)
        {
            db.BangGiaSizeSet.Add(new BangGiaSize { DichVuId = 1, SizeId = sizeId, DonGia = 100_000m * sizeId });
            db.BangGiaSizeSet.Add(new BangGiaSize { DichVuId = 2, SizeId = sizeId, DonGia = 50_000m * sizeId });
        }

        var combo1 = new Combo
        {
            Id = 1,
            TenCombo = "Combo Cơ Bản",
            IsActive = true,
            MoTa = "Tắm + Móng"
        };
        db.ComboSet.Add(combo1);
        db.ChiTietComboSet.AddRange(
            new ChiTietCombo { ComboId = 1, DichVuId = 1 },
            new ChiTietCombo { ComboId = 1, DichVuId = 2 });
        for (var sizeId = 1; sizeId <= 4; sizeId++)
        {
            db.BangGiaSizeSet.Add(new BangGiaSize { ComboId = 1, SizeId = sizeId, DonGia = 130_000m * sizeId });
        }

        // Historical booking snapshot to verify immutability when catalog changes
        db.KhachHangSet.Add(new KhachHang
        {
            Id = 1,
            HoTen = "Khách Cũ",
            SoDienThoai = "0901234567",
            Email = "old@example.com"
        });
        db.ThuCungSet.Add(new ThuCung
        {
            Id = 1,
            KhachHangId = 1,
            TenThuCung = "Milo",
            LoaiPet = PetType.CHO,
            CanNang = 4m
        });
        db.CaLamViecSet.Add(new CaLamViec
        {
            Id = 1,
            TenCa = "Sáng",
            GioBatDau = new TimeOnly(8, 0),
            GioKetThuc = new TimeOnly(12, 0),
            SucChuaPet = 10,
            TranPhut = 240,
            IsActive = true
        });
        db.KhungGioDatLichSet.Add(new KhungGioDatLich
        {
            Id = 1,
            CaLamViecId = 1,
            Ngay = new DateOnly(2036, 12, 1),
            MoNhanKhach = true,
            TongSlot = 10,
            TranPhut = 240
        });
        var oldBooking = new DonDatLich
        {
            Id = 1,
            RequestId = Guid.NewGuid(),
            Fingerprint = "hist-fp",
            TrackingCode = "TRK-HIST",
            TrangThai = BookingState.CONFIRMED,
            KhachHangId = 1,
            KhungGioId = 1,
            TenNguoiDat = "Khách Cũ",
            SoDienThoaiSnapshot = "0901234567",
            EmailSnapshot = "old@example.com",
            BatDauDuKien = DateTimeOffset.UtcNow.AddDays(5),
            KetThucDuKien = DateTimeOffset.UtcNow.AddDays(5).AddHours(2),
            MocCuoiCa = DateTimeOffset.UtcNow.AddDays(5).AddHours(4),
            TongTamTinh = 100_000m,
            ChinhSachSnapshot = "{}"
        };
        var oldPet = new ChiTietDon
        {
            Id = 1,
            DonDatLichId = 1,
            ThuCungId = 1,
            TenPetSnapshot = "Milo",
            CanNangKhaiBao = 4m,
            TrangThaiChamSoc = PetCareState.NOT_ARRIVED
        };
        oldPet.DichVuTrongDonChiTietDonItems.Add(new DichVuTrongDon
        {
            Id = 1,
            ChiTietDonId = 1,
            DichVuId = 1,
            KhungGioId = 1,
            RequestId = Guid.NewGuid(),
            TenSnapshot = "Tắm vệ sinh",
            BangGiaSizeSnapshot = "{\"S\":100000,\"M\":200000,\"L\":300000,\"XL\":400000}",
            ThoiLuongSnapshot = 60,
            TrangThai = OrderServiceState.CHO_THUC_HIEN
        });
        oldBooking.ChiTietDonDonDatLichItems.Add(oldPet);
        db.DonDatLichSet.Add(oldBooking);

        db.SaveChanges();
    }

    private static List<SizePriceInput> FourPrices(decimal basePrice) =>
    [
        new() { MaSize = "S", DonGia = basePrice },
        new() { MaSize = "M", DonGia = basePrice + 50_000m },
        new() { MaSize = "L", DonGia = basePrice + 100_000m },
        new() { MaSize = "XL", DonGia = basePrice + 150_000m }
    ];

    [Fact]
    public async Task AdminCatalogEndpoints_RequireAuthAndSystemConfigPermission()
    {
        using var factory = AuthApplicationFactory.Create(SeedData);
        using var anon = factory.CreateClient();
        using var staff = CreateClient(factory, 2, Role.STAFF);

        var serviceWrite = new ServiceWriteRequest
        {
            RequestId = Guid.NewGuid(),
            TenDichVu = "Massage",
            LoaiDichVu = "SPA",
            ThoiLuongPhut = 45,
            YeuCauTiemChung = false,
            BangGia = FourPrices(120_000m),
            DangHoatDong = true
        };
        var servicePatch = new ServicePatchRequest { RequestId = Guid.NewGuid(), TenDichVu = "X" };
        var comboWrite = new ComboWriteRequest
        {
            RequestId = Guid.NewGuid(),
            TenCombo = "Combo X",
            MaDichVu = [1],
            BangGia = FourPrices(100_000m),
            DangHoatDong = true
        };
        var comboPatch = new ComboPatchRequest { RequestId = Guid.NewGuid(), TenCombo = "Combo Y" };
        var sizeWrite = new SizeWriteRequest
        {
            RequestId = Guid.NewGuid(),
            KhoangSize =
            [
                new() { MaSize = "S", TuKg = 0m, DenKg = 5m },
                new() { MaSize = "M", TuKg = 5m, DenKg = 15m },
                new() { MaSize = "L", TuKg = 15m, DenKg = 25m },
                new() { MaSize = "XL", TuKg = 25m, DenKg = null }
            ]
        };

        (await anon.PostAsJsonAsync("/api/admin/services", serviceWrite, JsonOptions)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await anon.PatchAsJsonAsync("/api/admin/services/1", servicePatch, JsonOptions)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await anon.PostAsJsonAsync("/api/admin/combos", comboWrite, JsonOptions)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await anon.PatchAsJsonAsync("/api/admin/combos/1", comboPatch, JsonOptions)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await anon.PutAsJsonAsync("/api/admin/weight-coefficients", sizeWrite, JsonOptions)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        (await staff.PostAsJsonAsync("/api/admin/services", serviceWrite, JsonOptions)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await staff.PatchAsJsonAsync("/api/admin/services/1", servicePatch, JsonOptions)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await staff.PostAsJsonAsync("/api/admin/combos", comboWrite, JsonOptions)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await staff.PatchAsJsonAsync("/api/admin/combos/1", comboPatch, JsonOptions)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await staff.PutAsJsonAsync("/api/admin/weight-coefficients", sizeWrite, JsonOptions)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task CreateService_ValidPayload_Creates201AndIsIdempotent()
    {
        using var factory = AuthApplicationFactory.Create(SeedData);
        using var admin = CreateClient(factory, 3, Role.STAFF); // has SYSTEM_CONFIG

        var requestId = Guid.NewGuid();
        var request = new ServiceWriteRequest
        {
            RequestId = requestId,
            TenDichVu = "Sấy tạo kiểu lông",
            LoaiDichVu = "SPA",
            ThoiLuongPhut = 50,
            YeuCauTiemChung = true,
            BangGia = FourPrices(180_000m),
            MoTa = "Sấy chuyên sâu",
            DangHoatDong = true
        };

        var created = await admin.PostAsJsonAsync("/api/admin/services", request, JsonOptions);
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await created.Content.ReadFromJsonAsync<ApiResponse<CatalogServiceItemDto>>(JsonOptions);
        body!.Success.Should().BeTrue();
        body.Data!.TenDichVu.Should().Be("Sấy tạo kiểu lông");
        body.Data.YeuCauTiemChung.Should().BeTrue();
        body.Data.BangGia.Should().HaveCount(4);

        // Replay same requestId + payload -> 200 OK
        var replay = await admin.PostAsJsonAsync("/api/admin/services", request, JsonOptions);
        replay.StatusCode.Should().Be(HttpStatusCode.OK);
        var replayBody = await replay.Content.ReadFromJsonAsync<ApiResponse<CatalogServiceItemDto>>(JsonOptions);
        replayBody!.Data!.MaDichVu.Should().Be(body.Data.MaDichVu);

        // Different payload with same requestId -> 409 IDEMPOTENCY_CONFLICT
        var conflictReq = new ServiceWriteRequest
        {
            RequestId = requestId,
            TenDichVu = "Tên khác",
            LoaiDichVu = "SPA",
            ThoiLuongPhut = 50,
            YeuCauTiemChung = true,
            BangGia = FourPrices(180_000m),
            DangHoatDong = true
        };
        var conflict = await admin.PostAsJsonAsync("/api/admin/services", conflictReq, JsonOptions);
        conflict.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await conflict.Content.ReadFromJsonAsync<ApiResponse<CatalogServiceItemDto>>(JsonOptions))!.ErrorCode.Should().Be("IDEMPOTENCY_CONFLICT");

        // Appears in public GET /api/catalog
        var catalog = await admin.GetFromJsonAsync<ApiResponse<CatalogDto>>("/api/catalog", JsonOptions);
        catalog!.Data!.DichVu.Should().Contain(d => d.MaDichVu == body.Data.MaDichVu);
    }

    [Fact]
    public async Task CreateService_MissingSizeOrInvalidData_Returns400()
    {
        using var factory = AuthApplicationFactory.Create(SeedData);
        using var admin = CreateClient(factory, 1, Role.ADMIN);

        var missingSize = new ServiceWriteRequest
        {
            RequestId = Guid.NewGuid(),
            TenDichVu = "Thiếu size",
            LoaiDichVu = "SPA",
            ThoiLuongPhut = 30,
            YeuCauTiemChung = false,
            BangGia = FourPrices(100_000m).Take(3).ToList(),
            DangHoatDong = true
        };

        var response = await admin.PostAsJsonAsync("/api/admin/services", missingSize, JsonOptions);
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<object>>(JsonOptions);
        body!.ErrorCode.Should().Be("VALIDATION_FAILED");
    }

    [Fact]
    public async Task PatchService_UpdatesServiceAndPreservesOldBookingSnapshot()
    {
        using var factory = AuthApplicationFactory.Create(SeedData);
        using var admin = CreateClient(factory, 1, Role.ADMIN);

        // Empty patch -> 400
        var emptyPatch = await admin.PatchAsJsonAsync("/api/admin/services/1",
            new ServicePatchRequest { RequestId = Guid.NewGuid() }, JsonOptions);
        emptyPatch.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // Missing id -> 404
        var notFound = await admin.PatchAsJsonAsync("/api/admin/services/999",
            new ServicePatchRequest { RequestId = Guid.NewGuid(), TenDichVu = "Mới" }, JsonOptions);
        notFound.StatusCode.Should().Be(HttpStatusCode.NotFound);

        // Valid partial update changing prices and duration
        var patchReq = new ServicePatchRequest
        {
            RequestId = Guid.NewGuid(),
            TenDichVu = "Tắm vệ sinh VIP",
            ThoiLuongPhut = 90,
            BangGia = FourPrices(500_000m)
        };
        var updated = await admin.PatchAsJsonAsync("/api/admin/services/1", patchReq, JsonOptions);
        updated.StatusCode.Should().Be(HttpStatusCode.OK);
        var updatedBody = await updated.Content.ReadFromJsonAsync<ApiResponse<CatalogServiceItemDto>>(JsonOptions);
        updatedBody!.Data!.TenDichVu.Should().Be("Tắm vệ sinh VIP");
        updatedBody.Data.ThoiLuongPhut.Should().Be(90);
        updatedBody.Data.BangGia.Single(x => x.MaSize == "S").DonGia.Should().Be(500_000m);

        // Verify old booking snapshot untouched
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
        var oldBooking = await db.DonDatLichSet.Include(x => x.ChiTietDonDonDatLichItems)
            .ThenInclude(x => x.DichVuTrongDonChiTietDonItems).SingleAsync(x => x.Id == 1);
        oldBooking.TongTamTinh.Should().Be(100_000m);
        var oldLine = oldBooking.ChiTietDonDonDatLichItems.Single().DichVuTrongDonChiTietDonItems.Single();
        oldLine.TenSnapshot.Should().Be("Tắm vệ sinh");
        oldLine.ThoiLuongSnapshot.Should().Be(60);
        oldLine.BangGiaSizeSnapshot.Should().Contain("100000");
    }

    [Fact]
    public async Task CreateAndPatchCombo_ValidatesComponentsAndSupportsIdempotency()
    {
        using var factory = AuthApplicationFactory.Create(SeedData);
        using var admin = CreateClient(factory, 1, Role.ADMIN);

        // Invalid missing component service -> 400
        var invalidCreate = new ComboWriteRequest
        {
            RequestId = Guid.NewGuid(),
            TenCombo = "Combo Lỗi",
            MaDichVu = [1, 999],
            BangGia = FourPrices(200_000m),
            DangHoatDong = true
        };
        var badRes = await admin.PostAsJsonAsync("/api/admin/combos", invalidCreate, JsonOptions);
        badRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // Valid create
        var reqId = Guid.NewGuid();
        var validCreate = new ComboWriteRequest
        {
            RequestId = reqId,
            TenCombo = "Combo Thư Giãn",
            MaDichVu = [1, 2],
            BangGia = FourPrices(140_000m),
            MoTa = "Trọn gói",
            DangHoatDong = true
        };
        var createRes = await admin.PostAsJsonAsync("/api/admin/combos", validCreate, JsonOptions);
        createRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var comboBody = await createRes.Content.ReadFromJsonAsync<ApiResponse<CatalogComboDto>>(JsonOptions);
        comboBody!.Data!.ThanhPhan.Should().HaveCount(2);
        var newComboId = comboBody.Data.MaCombo;

        // Replay -> 200
        var replayRes = await admin.PostAsJsonAsync("/api/admin/combos", validCreate, JsonOptions);
        replayRes.StatusCode.Should().Be(HttpStatusCode.OK);

        // Patch combo to single component + inactive
        var patchRes = await admin.PatchAsJsonAsync($"/api/admin/combos/{newComboId}", new ComboPatchRequest
        {
            RequestId = Guid.NewGuid(),
            TenCombo = "Combo Mới",
            MaDichVu = [1],
            DangHoatDong = false
        }, JsonOptions);
        patchRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var patched = await patchRes.Content.ReadFromJsonAsync<ApiResponse<CatalogComboDto>>(JsonOptions);
        patched!.Data!.TenCombo.Should().Be("Combo Mới");
        patched.Data.ThanhPhan.Should().ContainSingle(x => x.MaDichVu == 1);
        patched.Data.DangHoatDong.Should().BeFalse();

        // Patch unknown combo -> 404
        var missingPatch = await admin.PatchAsJsonAsync("/api/admin/combos/999",
            new ComboPatchRequest { RequestId = Guid.NewGuid(), TenCombo = "A" }, JsonOptions);
        missingPatch.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task PutWeightCoefficients_ValidatesContinuityAndUpdatesCatalog()
    {
        using var factory = AuthApplicationFactory.Create(SeedData);
        using var admin = CreateClient(factory, 1, Role.ADMIN);

        // Gap between S (0..5) and M (6..15) -> 400
        var gapped = new SizeWriteRequest
        {
            RequestId = Guid.NewGuid(),
            KhoangSize =
            [
                new() { MaSize = "S", TuKg = 0m, DenKg = 5m },
                new() { MaSize = "M", TuKg = 6m, DenKg = 15m },
                new() { MaSize = "L", TuKg = 15m, DenKg = 25m },
                new() { MaSize = "XL", TuKg = 25m, DenKg = null }
            ]
        };
        var gapRes = await admin.PutAsJsonAsync("/api/admin/weight-coefficients", gapped, JsonOptions);
        gapRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // Valid contiguous update
        var validId = Guid.NewGuid();
        var validReq = new SizeWriteRequest
        {
            RequestId = validId,
            KhoangSize =
            [
                new() { MaSize = "S", TuKg = 0m, DenKg = 4m },
                new() { MaSize = "M", TuKg = 4m, DenKg = 12m },
                new() { MaSize = "L", TuKg = 12m, DenKg = 22m },
                new() { MaSize = "XL", TuKg = 22m, DenKg = null }
            ]
        };
        var okRes = await admin.PutAsJsonAsync("/api/admin/weight-coefficients", validReq, JsonOptions);
        okRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var bands = await okRes.Content.ReadFromJsonAsync<ApiResponse<IReadOnlyList<CatalogSizeBandDto>>>(JsonOptions);
        bands!.Data.Should().HaveCount(4);
        bands.Data!.Single(b => b.MaSize == "S").DenKg.Should().Be(4m);
        bands.Data!.Single(b => b.MaSize == "XL").TuKg.Should().Be(22m);

        // Replay -> 200; Conflict -> 409
        (await admin.PutAsJsonAsync("/api/admin/weight-coefficients", validReq, JsonOptions)).StatusCode.Should().Be(HttpStatusCode.OK);
        validReq.KhoangSize[0] = new() { MaSize = "S", TuKg = 0m, DenKg = 3m };
        validReq.KhoangSize[1] = new() { MaSize = "M", TuKg = 3m, DenKg = 12m };
        (await admin.PutAsJsonAsync("/api/admin/weight-coefficients", validReq, JsonOptions)).StatusCode.Should().Be(HttpStatusCode.Conflict);
    }
}
