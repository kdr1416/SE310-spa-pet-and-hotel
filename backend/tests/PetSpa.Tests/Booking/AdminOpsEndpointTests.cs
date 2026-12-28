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
using PetSpa.Api.Services.Storage;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Booking;
using PetSpa.Core.DTOs.Care;
using PetSpa.Core.DTOs.Scheduling;
using PetSpa.Core.Entities.Billing;
using PetSpa.Core.Entities.Booking;
using PetSpa.Core.Entities.Care;
using PetSpa.Core.Entities.Identity;
using PetSpa.Core.Entities.Scheduling;
using PetSpa.Core.Enums;
using PetSpa.Tests.Infrastructure;

namespace PetSpa.Tests.Booking;

public sealed class AdminOpsEndpointTests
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
        var cashier = new NhanVien { Id = 2, TenDangNhap = "cashier", TenNhanVien = "Thu ngân", VaiTro = Role.STAFF, IsActive = true };
        var careStaff = new NhanVien { Id = 3, TenDangNhap = "care1", TenNhanVien = "KTV", VaiTro = Role.STAFF, IsActive = true };
        db.NhanVienSet.AddRange(admin, cashier, careStaff);

        foreach (var perm in new[] { "SYSTEM_CONFIG", "INVOICE_COLLECT", "CHECKIN_PERFORM", "CARE_UPDATE" })
            db.QuyenSet.Add(new Quyen { MaQuyen = perm, TenQuyen = perm });

        foreach (var perm in new[] { "SYSTEM_CONFIG", "INVOICE_COLLECT", "CHECKIN_PERFORM", "CARE_UPDATE" })
            db.NhanVienQuyenSet.Add(new NhanVienQuyen { NhanVienId = 1, MaQuyen = perm });

        db.NhanVienQuyenSet.AddRange(
            new NhanVienQuyen { NhanVienId = 2, MaQuyen = "INVOICE_COLLECT" },
            new NhanVienQuyen { NhanVienId = 3, MaQuyen = "CHECKIN_PERFORM" },
            new NhanVienQuyen { NhanVienId = 3, MaQuyen = "CARE_UPDATE" });

        db.CauHinhHeThongSet.AddRange(
            new CauHinhHeThong
            {
                Khoa = "EXTENSION_SETTINGS",
                GiaTri = "{\"otpEmail\":false,\"cocHotel\":false,\"giuCho\":false}",
                PhienBan = 1,
                SuaBoiId = 1
            },
            new CauHinhHeThong
            {
                Khoa = "FUR_CONDITIONS",
                GiaTri = "[{\"ma\":\"BINH_THUONG\",\"ten\":\"Bình thường\",\"dangHoatDong\":true,\"choPhepPhuPhiGoRoi\":false}]",
                PhienBan = 1,
                SuaBoiId = 1
            });

        (SizeBand Code, decimal From, decimal? To)[] bands =
            [(SizeBand.S, 0m, 5m), (SizeBand.M, 5m, 15m), (SizeBand.L, 15m, 25m), (SizeBand.XL, 25m, null)];
        for (var i = 0; i < bands.Length; i++)
            db.HeSoCanNangSet.Add(new HeSoCanNang { Id = i + 1, MaSize = bands[i].Code, CanNangTu = bands[i].From, CanNangDen = bands[i].To });

        var svcVaccine = new DichVu { Id = 1, TenDichVu = "Tắm chuẩn", LoaiDichVu = "SPA", ThoiLuongPhut = 60, YeuCauTiemChung = true, IsActive = true };
        var svcNoVaccine = new DichVu { Id = 2, TenDichVu = "Cắt tỉa", LoaiDichVu = "SPA", ThoiLuongPhut = 45, YeuCauTiemChung = false, IsActive = true };
        db.DichVuSet.AddRange(svcVaccine, svcNoVaccine);

        var shift = new CaLamViec
        {
            Id = 1, TenCa = "Cả ngày", GioBatDau = new TimeOnly(0, 0), GioKetThuc = new TimeOnly(23, 59),
            SucChuaPet = 10, TranPhut = 240, IsActive = true
        };
        db.CaLamViecSet.Add(shift);
        db.DangKyCaSet.Add(new DangKyCa { Id = 1, NhanVienId = 3, CaLamViecId = 1, Ngay = today, TrangThai = ShiftRegistrationState.APPROVED });

        var slot = new KhungGioDatLich { Id = 1, CaLamViecId = 1, Ngay = today, MoNhanKhach = true, TongSlot = 10, TranPhut = 240 };
        db.KhungGioDatLichSet.Add(slot);

        var customer = new KhachHang { Id = 1, HoTen = "Nguyễn A", SoDienThoai = "0901234567", Email = "a@petspa.vn" };
        db.KhachHangSet.Add(customer);
        var pet1 = new ThuCung { Id = 1, KhachHangId = 1, TenThuCung = "Bông", LoaiPet = PetType.CHO, CanNang = 4m };
        var pet2 = new ThuCung { Id = 2, KhachHangId = 1, TenThuCung = "Mít", LoaiPet = PetType.MEO, CanNang = 3m };
        db.ThuCungSet.AddRange(pet1, pet2);

        // Booking 1: CONFIRMED, before check-in, vaccination required = true in snapshot
        var b1 = new DonDatLich
        {
            Id = 1,
            RequestId = Guid.NewGuid(),
            Fingerprint = "fp-1",
            TrackingCode = "TRK-0001",
            KhachHangId = 1,
            KhungGioId = 1,
            TrangThai = BookingState.CONFIRMED,
            BatDauDuKien = now.AddMinutes(-15),
            KetThucDuKien = now.AddHours(3),
            MocCuoiCa = now.AddHours(4),
            TenNguoiDat = "Nguyễn A",
            SoDienThoaiSnapshot = "0901234567",
            EmailSnapshot = "a@petspa.vn",
            EmailDelivery = "SENT",
            TongTamTinh = 200_000m,
            ChinhSachSnapshot = JsonSerializer.Serialize(new
            {
                ghiChu = "Khách quen",
                thuCung = new[]
                {
                    new { maChiTietDon = 1, yeuCauTiemChung = true, sizeCamKet = "S" }
                }
            }, JsonOptions)
        };
        var pd1 = new ChiTietDon
        {
            Id = 1, DonDatLichId = 1, ThuCungId = 1, TenPetSnapshot = "Bông",
            CanNangKhaiBao = 4m, TrangThaiChamSoc = PetCareState.NOT_ARRIVED
        };
        var os1 = new DichVuTrongDon
        {
            Id = 1, ChiTietDonId = 1, DichVuId = 1, KhungGioId = 1, TenSnapshot = "Tắm chuẩn",
            BangGiaSizeSnapshot = "{\"S\":200000,\"M\":250000,\"L\":300000,\"XL\":350000}",
            ThoiLuongSnapshot = 60, TrangThai = OrderServiceState.CHO_THUC_HIEN
        };

        // Booking 2: IN_PROGRESS with PAID invoice (ready for late-fee-waiver E59)
        var b2 = new DonDatLich
        {
            Id = 2,
            RequestId = Guid.NewGuid(),
            Fingerprint = "fp-2",
            TrackingCode = "TRK-0002",
            KhachHangId = 1,
            KhungGioId = 1,
            TrangThai = BookingState.IN_PROGRESS,
            BatDauDuKien = now.AddHours(-2),
            KetThucDuKien = now.AddHours(-1),
            MocCuoiCa = now.AddHours(1),
            TenNguoiDat = "Nguyễn A",
            SoDienThoaiSnapshot = "0901234567",
            EmailSnapshot = "a@petspa.vn",
            EmailDelivery = "SENT",
            TongTamTinh = 300_000m,
            ChinhSachSnapshot = "{}"
        };
        var pd2 = new ChiTietDon
        {
            Id = 2, DonDatLichId = 2, ThuCungId = 2, TenPetSnapshot = "Mít",
            CanNangKhaiBao = 3m, CanNangChot = 3.2m, SizeThucTe = SizeBand.S, SizeChot = SizeBand.S,
            TrangThaiChamSoc = PetCareState.READY, CheckInAt = now.AddHours(-2), ReadyAt = now.AddMinutes(-30),
            NhanVienId = 3
        };
        var os2 = new DichVuTrongDon
        {
            Id = 2, ChiTietDonId = 2, DichVuId = 2, KhungGioId = 1, TenSnapshot = "Cắt tỉa",
            BangGiaSizeSnapshot = "{\"S\":300000,\"M\":350000,\"L\":400000,\"XL\":450000}",
            ThoiLuongSnapshot = 45, TrangThai = OrderServiceState.HOAN_TAT, SizeChot = SizeBand.S, GiaChot = 300_000m
        };
        var inv2 = new HoaDon
        {
            Id = 1, DonDatLichId = 2, MaHoaDon = "HD-0001", TrangThai = InvoiceState.PAID,
            CreatedAt = now.AddMinutes(-20), PaidAt = now.AddMinutes(-15), TaoBoiId = 2, ThuBoiId = 2,
            TongTien = 300_000m, CocKhauTru = 0m, ConPhaiTra = 0m,
            KhachSnapshot = "{\"hoTen\":\"Nguyễn A\",\"soDienThoai\":\"0901234567\",\"email\":\"a@petspa.vn\"}"
        };

        // Booking 3: COMPLETED
        var b3 = new DonDatLich
        {
            Id = 3,
            RequestId = Guid.NewGuid(),
            Fingerprint = "fp-3",
            TrackingCode = "TRK-0003",
            KhachHangId = 1,
            KhungGioId = 1,
            TrangThai = BookingState.COMPLETED,
            BatDauDuKien = now.AddHours(-4),
            KetThucDuKien = now.AddHours(-3),
            MocCuoiCa = now.AddHours(-2),
            TenNguoiDat = "Nguyễn A",
            SoDienThoaiSnapshot = "0901234567",
            EmailSnapshot = "a@petspa.vn",
            EmailDelivery = "SENT",
            TongTamTinh = 200_000m,
            ChinhSachSnapshot = "{}"
        };
        var pd3 = new ChiTietDon
        {
            Id = 3, DonDatLichId = 3, ThuCungId = 1, TenPetSnapshot = "Bông",
            CanNangKhaiBao = 4m, TrangThaiChamSoc = PetCareState.DONE
        };
        var os3 = new DichVuTrongDon
        {
            Id = 3, ChiTietDonId = 3, DichVuId = 1, KhungGioId = 1, TenSnapshot = "Tắm chuẩn",
            BangGiaSizeSnapshot = "{\"S\":200000,\"M\":250000,\"L\":300000,\"XL\":350000}",
            ThoiLuongSnapshot = 60, TrangThai = OrderServiceState.HOAN_TAT
        };

        db.DonDatLichSet.AddRange(b1, b2, b3);
        db.ChiTietDonSet.AddRange(pd1, pd2, pd3);
        db.DichVuTrongDonSet.AddRange(os1, os2, os3);
        db.HoaDonSet.Add(inv2);
        db.SaveChanges();
    }

    // -------------------------------------------------------------------------
    // E57: PUT /api/admin/extension-settings
    // -------------------------------------------------------------------------

    [Fact]
    public async Task E57_RequiresSystemConfigAndEnforcesCocHotelRequiresGiuCho()
    {
        using var factory = AuthApplicationFactory.Create(SeedData);
        using var anon = factory.CreateClient();
        using var cashier = CreateClient(factory, 2, Role.STAFF);
        using var admin = CreateClient(factory, 1, Role.ADMIN);

        var body = new { requestId = Guid.NewGuid(), otpEmail = true, cocHotel = true, giuCho = true };

        var unauth = await anon.PutAsJsonAsync("/api/admin/extension-settings", body);
        unauth.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var forbidden = await cashier.PutAsJsonAsync("/api/admin/extension-settings", body);
        forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var invalid = await admin.PutAsJsonAsync("/api/admin/extension-settings",
            new { requestId = Guid.NewGuid(), otpEmail = false, cocHotel = true, giuCho = false });
        invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var invalidEnv = await invalid.Content.ReadFromJsonAsync<ApiResponse<ExtensionSettingsDto>>(JsonOptions);
        invalidEnv!.ErrorCode.Should().Be("VALIDATION_FAILED");
    }

    [Fact]
    public async Task E57_UpdatesVersionAndSupportsIdempotentReplayAndConflict()
    {
        using var factory = AuthApplicationFactory.Create(SeedData);
        using var admin = CreateClient(factory, 1, Role.ADMIN);

        var requestId = Guid.NewGuid();
        var payload = new { requestId, otpEmail = true, cocHotel = true, giuCho = true };

        var first = await admin.PutAsJsonAsync("/api/admin/extension-settings", payload);
        first.StatusCode.Should().Be(HttpStatusCode.OK);
        var firstEnv = await first.Content.ReadFromJsonAsync<ApiResponse<ExtensionSettingsDto>>(JsonOptions);
        firstEnv!.Success.Should().BeTrue();
        firstEnv.Data!.OtpEmail.Should().BeTrue();
        firstEnv.Data.CocHotel.Should().BeTrue();
        firstEnv.Data.GiuCho.Should().BeTrue();
        firstEnv.Data.PhienBan.Should().Be(2);

        var replay = await admin.PutAsJsonAsync("/api/admin/extension-settings", payload);
        replay.StatusCode.Should().Be(HttpStatusCode.OK);
        var replayEnv = await replay.Content.ReadFromJsonAsync<ApiResponse<ExtensionSettingsDto>>(JsonOptions);
        replayEnv!.Data!.PhienBan.Should().Be(2);

        var conflict = await admin.PutAsJsonAsync("/api/admin/extension-settings",
            new { requestId, otpEmail = false, cocHotel = false, giuCho = false });
        conflict.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var conflictEnv = await conflict.Content.ReadFromJsonAsync<ApiResponse<ExtensionSettingsDto>>(JsonOptions);
        conflictEnv!.ErrorCode.Should().Be("IDEMPOTENCY_CONFLICT");

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
        var audit = await db.AuditLogSet.SingleAsync(a => a.HanhDong == "EXTENSION_SETTINGS_UPDATE" && a.RequestId == requestId);
        audit.ActorId.Should().Be(1);
    }

    // -------------------------------------------------------------------------
    // E63: PUT /api/admin/fur-conditions
    // -------------------------------------------------------------------------

    [Fact]
    public async Task E63_ValidatesInputAndUpdatesConfigVisibleThroughE62()
    {
        using var factory = AuthApplicationFactory.Create(SeedData);
        using var admin = CreateClient(factory, 1, Role.ADMIN);
        using var careStaff = CreateClient(factory, 3, Role.STAFF);

        var forbidden = await careStaff.PutAsJsonAsync("/api/admin/fur-conditions", new
        {
            requestId = Guid.NewGuid(),
            items = new[] { new { ma = "BINH_THUONG", ten = "Bình thường", dangHoatDong = true, choPhepPhuPhiGoRoi = false } }
        });
        forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var dupCode = await admin.PutAsJsonAsync("/api/admin/fur-conditions", new
        {
            requestId = Guid.NewGuid(),
            items = new[]
            {
                new { ma = "ROI", ten = "Rối 1", dangHoatDong = true, choPhepPhuPhiGoRoi = true },
                new { ma = "roi", ten = "Rối 2", dangHoatDong = true, choPhepPhuPhiGoRoi = false }
            }
        });
        dupCode.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var allInactive = await admin.PutAsJsonAsync("/api/admin/fur-conditions", new
        {
            requestId = Guid.NewGuid(),
            items = new[]
            {
                new { ma = "BINH_THUONG", ten = "Bình thường", dangHoatDong = false, choPhepPhuPhiGoRoi = false }
            }
        });
        allInactive.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var reqId = Guid.NewGuid();
        var validPayload = new
        {
            requestId = reqId,
            items = new[]
            {
                new { ma = "BINH_THUONG", ten = "Bình thường", dangHoatDong = true, choPhepPhuPhiGoRoi = false },
                new { ma = "ROI_DAC_BIET", ten = "Rối đặc biệt", dangHoatDong = true, choPhepPhuPhiGoRoi = true },
                new { ma = "CU_DA_AN", ten = "Đã ẩn", dangHoatDong = false, choPhepPhuPhiGoRoi = false }
            }
        };

        var updated = await admin.PutAsJsonAsync("/api/admin/fur-conditions", validPayload);
        updated.StatusCode.Should().Be(HttpStatusCode.OK);
        var updatedEnv = await updated.Content.ReadFromJsonAsync<ApiResponse<List<FurConditionItem>>>(JsonOptions);
        updatedEnv!.Data.Should().HaveCount(3);

        var replay = await admin.PutAsJsonAsync("/api/admin/fur-conditions", validPayload);
        replay.StatusCode.Should().Be(HttpStatusCode.OK);

        var e62 = await careStaff.GetAsync("/api/internal/fur-conditions");
        e62.StatusCode.Should().Be(HttpStatusCode.OK);
        var e62Env = await e62.Content.ReadFromJsonAsync<ApiResponse<List<FurConditionItem>>>(JsonOptions);
        e62Env!.Data!.Select(x => x.Ma).Should().BeEquivalentTo(["BINH_THUONG", "ROI_DAC_BIET"]);
    }

    // -------------------------------------------------------------------------
    // E58: POST /api/admin/bookings/{id}/vaccination-policy
    // -------------------------------------------------------------------------

    [Fact]
    public async Task E58_ValidatesNotificationAndState_UpdatesSnapshotWithoutMutatingPriceOrInvoice()
    {
        using var factory = AuthApplicationFactory.Create(SeedData);
        using var admin = CreateClient(factory, 1, Role.ADMIN);
        using var cashier = CreateClient(factory, 2, Role.STAFF);

        var forbidden = await cashier.PostAsJsonAsync("/api/admin/bookings/1/vaccination-policy", new
        {
            requestId = Guid.NewGuid(),
            maDichVuTrongDon = new[] { 1 },
            yeuCau = false,
            lyDo = "Đã miễn",
            xacNhanDaThongBao = true
        });
        forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var notNotified = await admin.PostAsJsonAsync("/api/admin/bookings/1/vaccination-policy", new
        {
            requestId = Guid.NewGuid(),
            maDichVuTrongDon = new[] { 1 },
            yeuCau = false,
            lyDo = "Chưa báo khách",
            xacNhanDaThongBao = false
        });
        notNotified.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var completed = await admin.PostAsJsonAsync("/api/admin/bookings/3/vaccination-policy", new
        {
            requestId = Guid.NewGuid(),
            maDichVuTrongDon = new[] { 3 },
            yeuCau = false,
            lyDo = "Đơn đã xong",
            xacNhanDaThongBao = true
        });
        completed.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var completedEnv = await completed.Content.ReadFromJsonAsync<ApiResponse<BookingResponse>>(JsonOptions);
        completedEnv!.ErrorCode.Should().Be("INVALID_TRANSITION");

        var wrongService = await admin.PostAsJsonAsync("/api/admin/bookings/1/vaccination-policy", new
        {
            requestId = Guid.NewGuid(),
            maDichVuTrongDon = new[] { 999 },
            yeuCau = false,
            lyDo = "Sai id",
            xacNhanDaThongBao = true
        });
        wrongService.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var requestId = Guid.NewGuid();
        var overrideBody = new
        {
            requestId,
            maDichVuTrongDon = new[] { 1 },
            yeuCau = false,
            lyDo = "Khách gửi thú y xác nhận miễn tiêm theo M2-08",
            xacNhanDaThongBao = true
        };

        var ok = await admin.PostAsJsonAsync("/api/admin/bookings/1/vaccination-policy", overrideBody);
        ok.StatusCode.Should().Be(HttpStatusCode.OK);
        var okEnv = await ok.Content.ReadFromJsonAsync<ApiResponse<BookingResponse>>(JsonOptions);
        okEnv!.Data!.MaDon.Should().Be(1);
        okEnv.Data.TongTamTinh.Should().Be(200_000m);

        var replay = await admin.PostAsJsonAsync("/api/admin/bookings/1/vaccination-policy", overrideBody);
        replay.StatusCode.Should().Be(HttpStatusCode.OK);

        var conflict = await admin.PostAsJsonAsync("/api/admin/bookings/1/vaccination-policy", new
        {
            requestId,
            maDichVuTrongDon = new[] { 1 },
            yeuCau = true,
            lyDo = "Đổi ý",
            xacNhanDaThongBao = true
        });
        conflict.StatusCode.Should().Be(HttpStatusCode.Conflict);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
        var booking = await db.DonDatLichSet.SingleAsync(b => b.Id == 1);
        booking.TongTamTinh.Should().Be(200_000m);
        using var snapshot = JsonDocument.Parse(booking.ChinhSachSnapshot);
        snapshot.RootElement.GetProperty("ghiChu").GetString().Should().Be("Khách quen");
        var petEntry = snapshot.RootElement.GetProperty("thuCung").EnumerateArray().Single();
        petEntry.GetProperty("yeuCauTiemChung").GetBoolean().Should().BeFalse();
        petEntry.GetProperty("sizeCamKet").GetString().Should().Be("S");

        var audit = await db.AuditLogSet.SingleAsync(a => a.HanhDong == "BOOKING_VACCINATION_OVERRIDE" && a.RequestId == requestId);
        audit.LyDo.Should().Be("Khách gửi thú y xác nhận miễn tiêm theo M2-08");
    }

    // -------------------------------------------------------------------------
    // E59: POST /api/internal/bookings/{id}/late-fee-waiver
    // -------------------------------------------------------------------------

    [Fact]
    public async Task E59_RequiresPaidInvoiceAndInvoiceCollect_RecordsAuditWithoutExtraInvoiceOrFee()
    {
        using var factory = AuthApplicationFactory.Create(SeedData);
        using var careStaff = CreateClient(factory, 3, Role.STAFF);
        using var cashier = CreateClient(factory, 2, Role.STAFF);

        var forbidden = await careStaff.PostAsJsonAsync("/api/internal/bookings/2/late-fee-waiver", new
        {
            requestId = Guid.NewGuid(),
            soTienDuKien = 50_000m,
            lyDo = "Khách kẹt xe"
        });
        forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var unpaidBooking = await cashier.PostAsJsonAsync("/api/internal/bookings/1/late-fee-waiver", new
        {
            requestId = Guid.NewGuid(),
            soTienDuKien = 50_000m,
            lyDo = "Chưa PAID"
        });
        unpaidBooking.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var unpaidEnv = await unpaidBooking.Content.ReadFromJsonAsync<ApiResponse<Acknowledged>>(JsonOptions);
        unpaidEnv!.ErrorCode.Should().Be("INVALID_TRANSITION");

        var notFound = await cashier.PostAsJsonAsync("/api/internal/bookings/999/late-fee-waiver", new
        {
            requestId = Guid.NewGuid(),
            soTienDuKien = 50_000m,
            lyDo = "Không tồn tại"
        });
        notFound.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var requestId = Guid.NewGuid();
        var waiverBody = new
        {
            requestId,
            soTienDuKien = 50_000m,
            lyDo = "Miễn phụ phí đón trễ sau khi hóa đơn đã PAID theo M2-03"
        };

        var created = await cashier.PostAsJsonAsync("/api/internal/bookings/2/late-fee-waiver", waiverBody);
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var createdEnv = await created.Content.ReadFromJsonAsync<ApiResponse<Acknowledged>>(JsonOptions);
        createdEnv!.Success.Should().BeTrue();
        createdEnv.Data!.DaTiepNhan.Should().BeTrue();

        var replay = await cashier.PostAsJsonAsync("/api/internal/bookings/2/late-fee-waiver", waiverBody);
        replay.StatusCode.Should().Be(HttpStatusCode.OK);

        var conflict = await cashier.PostAsJsonAsync("/api/internal/bookings/2/late-fee-waiver", new
        {
            requestId,
            soTienDuKien = 60_000m,
            lyDo = "Khác số tiền"
        });
        conflict.StatusCode.Should().Be(HttpStatusCode.Conflict);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
        (await db.HoaDonSet.CountAsync(h => h.DonDatLichId == 2)).Should().Be(1);
        (await db.PhuPhiSet.CountAsync(p => p.DonDatLichId == 2)).Should().Be(0);
        var audit = await db.AuditLogSet.SingleAsync(a => a.HanhDong == "LATE_FEE_WAIVER" && a.RequestId == requestId);
        audit.DoiTuongId.Should().Be(2);
        audit.LyDo.Should().Be("Miễn phụ phí đón trễ sau khi hóa đơn đã PAID theo M2-03");
    }

    [Fact]
    public async Task E58_AllowsCheckinWithoutVaccinationProofAfterOverride()
    {
        using var baseFactory = AuthApplicationFactory.Create(SeedData);
        using var factory = baseFactory.WithWebHostBuilder(b => b.ConfigureServices(s =>
        {
            s.AddSingleton<IFileStorageService>(new StubFileStorageService());
        }));

        using var admin = CreateClient(factory, 1, Role.ADMIN);
        using var staff = CreateClient(factory, 3, Role.STAFF);

        MultipartFormDataContent BuildCheckinForm(Guid reqId)
        {
            var payload = new
            {
                requestId = reqId,
                canNangThucTe = 4m,
                tinhTrangLong = new[] { "BINH_THUONG" },
                maNhanVien = 3,
                ghiChuSucKhoe = "Ổn định",
                quyetDinhGia = "SIZE_THUC_TE",
                xacNhanKhach = true
            };
            var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52 };
            var form = new MultipartFormDataContent();
            form.Add(new StringContent(JsonSerializer.Serialize(payload, JsonOptions), Encoding.UTF8, "application/json"), "payload");
            var image = new ByteArrayContent(png);
            image.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            form.Add(image, "anhTiepNhan", "checkin.png");
            return form;
        }

        // Before override: requires vaccination proof -> 400 VALIDATION_FAILED
        using (var formBefore = BuildCheckinForm(Guid.NewGuid()))
        {
            var blocked = await staff.PostAsync("/api/internal/booking-pets/1/check-in", formBefore);
            blocked.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        // Apply E58 override yeuCau = false
        var overrideRes = await admin.PostAsJsonAsync("/api/admin/bookings/1/vaccination-policy", new
        {
            requestId = Guid.NewGuid(),
            maDichVuTrongDon = new[] { 1 },
            yeuCau = false,
            lyDo = "Admin miễn kiểm tra tiêm",
            xacNhanDaThongBao = true
        });
        overrideRes.StatusCode.Should().Be(HttpStatusCode.OK);

        // After override: check-in without vaccination proof succeeds
        using (var formAfter = BuildCheckinForm(Guid.NewGuid()))
        {
            var ok = await staff.PostAsync("/api/internal/booking-pets/1/check-in", formAfter);
            ok.StatusCode.Should().Be(HttpStatusCode.OK);
        }
    }

    [Fact]
    public async Task E58_DoesNotReadLiveCatalogForUnselectedService_AndE59BlocksWhenAllPetsDone()
    {
        using var factory = AuthApplicationFactory.Create(db =>
        {
            SeedData(db);

            // Booking 4: 2 services on pet 1, snapshot yeuCauTiemChung = false, while live DichVu #1 has YeuCauTiemChung = true.
            var now = DateTimeOffset.UtcNow;
            var b4 = new DonDatLich
            {
                Id = 4, RequestId = Guid.NewGuid(), Fingerprint = "fp-4", TrackingCode = "TRK-0004",
                KhachHangId = 1, KhungGioId = 1, TrangThai = BookingState.CONFIRMED,
                BatDauDuKien = now.AddMinutes(-15), KetThucDuKien = now.AddHours(3), MocCuoiCa = now.AddHours(4),
                TenNguoiDat = "Nguyễn A", SoDienThoaiSnapshot = "0901234567", EmailSnapshot = "a@petspa.vn",
                EmailDelivery = "SENT", TongTamTinh = 300_000m,
                ChinhSachSnapshot = JsonSerializer.Serialize(new
                {
                    ghiChu = "Old snapshot",
                    thuCung = new[] { new { maChiTietDon = 4, yeuCauTiemChung = false, sizeCamKet = "S" } }
                }, JsonOptions)
            };
            var pd4 = new ChiTietDon
            {
                Id = 4, DonDatLichId = 4, ThuCungId = 1, TenPetSnapshot = "Bông",
                CanNangKhaiBao = 4m, TrangThaiChamSoc = PetCareState.NOT_ARRIVED
            };
            var os4a = new DichVuTrongDon
            {
                Id = 4, ChiTietDonId = 4, DichVuId = 1, KhungGioId = 1, TenSnapshot = "Tắm chuẩn",
                BangGiaSizeSnapshot = "{\"S\":200000,\"M\":250000,\"L\":300000,\"XL\":350000}",
                ThoiLuongSnapshot = 60, TrangThai = OrderServiceState.CHO_THUC_HIEN
            };
            var os4b = new DichVuTrongDon
            {
                Id = 5, ChiTietDonId = 4, DichVuId = 2, KhungGioId = 1, TenSnapshot = "Cắt tỉa",
                BangGiaSizeSnapshot = "{\"S\":100000,\"M\":150000,\"L\":200000,\"XL\":250000}",
                ThoiLuongSnapshot = 45, TrangThai = OrderServiceState.CHO_THUC_HIEN
            };
            db.DonDatLichSet.Add(b4);
            db.ChiTietDonSet.Add(pd4);
            db.DichVuTrongDonSet.AddRange(os4a, os4b);

            // Booking 5: IN_PROGRESS + PAID invoice, but only pet is DONE -> E59 must reject 409.
            var b5 = new DonDatLich
            {
                Id = 5, RequestId = Guid.NewGuid(), Fingerprint = "fp-5", TrackingCode = "TRK-0005",
                KhachHangId = 1, KhungGioId = 1, TrangThai = BookingState.IN_PROGRESS,
                BatDauDuKien = now.AddHours(-2), KetThucDuKien = now.AddHours(-1), MocCuoiCa = now.AddHours(1),
                TenNguoiDat = "Nguyễn A", SoDienThoaiSnapshot = "0901234567", EmailSnapshot = "a@petspa.vn",
                EmailDelivery = "SENT", TongTamTinh = 300_000m, ChinhSachSnapshot = "{}"
            };
            db.DonDatLichSet.Add(b5);
            db.ChiTietDonSet.Add(new ChiTietDon
            {
                Id = 5, DonDatLichId = 5, ThuCungId = 2, TenPetSnapshot = "Mít",
                CanNangKhaiBao = 3m, TrangThaiChamSoc = PetCareState.DONE
            });
            db.HoaDonSet.Add(new HoaDon
            {
                Id = 2, DonDatLichId = 5, MaHoaDon = "HD-0005", TrangThai = InvoiceState.PAID,
                CreatedAt = now.AddMinutes(-20), PaidAt = now.AddMinutes(-15), TaoBoiId = 2, ThuBoiId = 2,
                TongTien = 300_000m, CocKhauTru = 0m, ConPhaiTra = 0m, KhachSnapshot = "{}"
            });
            db.SaveChanges();
        });

        using var admin = CreateClient(factory, 1, Role.ADMIN);
        using var cashier = CreateClient(factory, 2, Role.STAFF);

        var res = await admin.PostAsJsonAsync("/api/admin/bookings/4/vaccination-policy", new
        {
            requestId = Guid.NewGuid(),
            maDichVuTrongDon = new[] { 5 },
            yeuCau = false,
            lyDo = "Chỉ đổi dịch vụ 5",
            xacNhanDaThongBao = true
        });
        res.StatusCode.Should().Be(HttpStatusCode.OK);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
            var saved = await db.DonDatLichSet.SingleAsync(b => b.Id == 4);
            using var doc = JsonDocument.Parse(saved.ChinhSachSnapshot);
            doc.RootElement.GetProperty("thuCung").EnumerateArray().Single()
                .GetProperty("yeuCauTiemChung").GetBoolean().Should().BeFalse();
        }

        var waiverDone = await cashier.PostAsJsonAsync("/api/internal/bookings/5/late-fee-waiver", new
        {
            requestId = Guid.NewGuid(),
            soTienDuKien = 50_000m,
            lyDo = "Pet đã DONE hết"
        });
        waiverDone.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    // -------------------------------------------------------------------------
    // E58: baseline (yeuCauTiemChungGoc) stays immutable across overrides
    // -------------------------------------------------------------------------

    private static void SeedTwoServiceBooking(PetSpaDbContext db, int id, bool baseline)
    {
        var now = DateTimeOffset.UtcNow;
        db.DonDatLichSet.Add(new DonDatLich
        {
            Id = id, RequestId = Guid.NewGuid(), Fingerprint = $"fp-{id}", TrackingCode = $"TRK-{id:0000}",
            KhachHangId = 1, KhungGioId = 1, TrangThai = BookingState.CONFIRMED,
            BatDauDuKien = now.AddMinutes(-15), KetThucDuKien = now.AddHours(3), MocCuoiCa = now.AddHours(4),
            TenNguoiDat = "Nguyễn A", SoDienThoaiSnapshot = "0901234567", EmailSnapshot = "a@petspa.vn",
            EmailDelivery = "SENT", TongTamTinh = 300_000m,
            ChinhSachSnapshot = JsonSerializer.Serialize(new
            {
                ghiChu = "Baseline test",
                thuCung = new[] { new { maChiTietDon = id, yeuCauTiemChung = baseline, sizeCamKet = "S" } }
            }, JsonOptions)
        });
        db.ChiTietDonSet.Add(new ChiTietDon
        {
            Id = id, DonDatLichId = id, ThuCungId = 1, TenPetSnapshot = "Bông",
            CanNangKhaiBao = 4m, TrangThaiChamSoc = PetCareState.NOT_ARRIVED
        });
        // Service line ids: id*10 (A) and id*10+1 (B)
        db.DichVuTrongDonSet.AddRange(
            new DichVuTrongDon
            {
                Id = id * 10, ChiTietDonId = id, DichVuId = 1, KhungGioId = 1, TenSnapshot = "Tắm chuẩn",
                BangGiaSizeSnapshot = "{\"S\":200000,\"M\":250000,\"L\":300000,\"XL\":350000}",
                ThoiLuongSnapshot = 60, TrangThai = OrderServiceState.CHO_THUC_HIEN
            },
            new DichVuTrongDon
            {
                Id = id * 10 + 1, ChiTietDonId = id, DichVuId = 2, KhungGioId = 1, TenSnapshot = "Cắt tỉa",
                BangGiaSizeSnapshot = "{\"S\":100000,\"M\":150000,\"L\":200000,\"XL\":250000}",
                ThoiLuongSnapshot = 45, TrangThai = OrderServiceState.CHO_THUC_HIEN
            });
    }

    private static async Task<HttpResponseMessage> PostVaccinationOverrideAsync(
        HttpClient admin, int bookingId, int[] lineIds, bool yeuCau, Guid? requestId = null) =>
        await admin.PostAsJsonAsync($"/api/admin/bookings/{bookingId}/vaccination-policy", new
        {
            requestId = requestId ?? Guid.NewGuid(),
            maDichVuTrongDon = lineIds,
            yeuCau,
            lyDo = "Test baseline",
            xacNhanDaThongBao = true
        });

    private static async Task<bool> ReadPetFlagAsync(IServiceProvider services, int bookingId)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
        var saved = await db.DonDatLichSet.AsNoTracking().SingleAsync(b => b.Id == bookingId);
        using var doc = JsonDocument.Parse(saved.ChinhSachSnapshot);
        return doc.RootElement.GetProperty("thuCung").EnumerateArray().Single()
            .GetProperty("yeuCauTiemChung").GetBoolean();
    }

    [Fact]
    public async Task E58_ToggleSingleServiceOnThenOff_ReturnsToBaselineFalse()
    {
        using var factory = AuthApplicationFactory.Create(db => { SeedData(db); SeedTwoServiceBooking(db, 6, baseline: false); db.SaveChanges(); });
        using var admin = CreateClient(factory, 1, Role.ADMIN);

        (await PostVaccinationOverrideAsync(admin, 6, new[] { 60 }, true)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadPetFlagAsync(factory.Services, 6)).Should().BeTrue();

        // Service B untouched: the pet must go back to its immutable baseline (false), not stay true.
        (await PostVaccinationOverrideAsync(admin, 6, new[] { 60 }, false)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadPetFlagAsync(factory.Services, 6)).Should().BeFalse();
    }

    [Fact]
    public async Task E58_BaselineTrue_StaysTrueUntilEveryActiveServiceIsExempted_AndCanReturn()
    {
        using var factory = AuthApplicationFactory.Create(db => { SeedData(db); SeedTwoServiceBooking(db, 6, baseline: true); db.SaveChanges(); });
        using var admin = CreateClient(factory, 1, Role.ADMIN);

        (await PostVaccinationOverrideAsync(admin, 6, new[] { 60 }, false)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadPetFlagAsync(factory.Services, 6)).Should().BeTrue();   // B still follows baseline
        (await PostVaccinationOverrideAsync(admin, 6, new[] { 61 }, false)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadPetFlagAsync(factory.Services, 6)).Should().BeFalse();  // all active lines exempted
        (await PostVaccinationOverrideAsync(admin, 6, new[] { 60 }, true)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadPetFlagAsync(factory.Services, 6)).Should().BeTrue();
        (await PostVaccinationOverrideAsync(admin, 6, new[] { 60 }, false)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadPetFlagAsync(factory.Services, 6)).Should().BeFalse();
    }

    [Fact]
    public async Task E58_Replay_ReturnsOk_NoSecondAudit_AndDifferentPayloadConflicts_KeepsPriceAndInvoice()
    {
        using var factory = AuthApplicationFactory.Create(db => { SeedData(db); SeedTwoServiceBooking(db, 6, baseline: false); db.SaveChanges(); });
        using var admin = CreateClient(factory, 1, Role.ADMIN);
        var requestId = Guid.NewGuid();

        (await PostVaccinationOverrideAsync(admin, 6, new[] { 60 }, true, requestId)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await PostVaccinationOverrideAsync(admin, 6, new[] { 60 }, true, requestId)).StatusCode.Should().Be(HttpStatusCode.OK);
        var conflict = await PostVaccinationOverrideAsync(admin, 6, new[] { 60 }, false, requestId);
        conflict.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ReadPetFlagAsync(factory.Services, 6)).Should().BeTrue();

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
        (await db.AuditLogSet.CountAsync(a => a.HanhDong == "BOOKING_VACCINATION_OVERRIDE" && a.RequestId == requestId)).Should().Be(1);
        (await db.DonDatLichSet.SingleAsync(b => b.Id == 6)).TongTamTinh.Should().Be(300_000m);
        (await db.HoaDonSet.CountAsync(h => h.DonDatLichId == 6)).Should().Be(0);
    }

    // -------------------------------------------------------------------------
    // E59: cancelled pet still held at the spa blocks "all handed over"
    // -------------------------------------------------------------------------

    private static void SeedPaidBookingWithPets(PetSpaDbContext db, int id, PetCareState otherPet, PetCareState cancelledPet, bool cancelledCheckedIn, bool cancelledReturned)
    {
        var now = DateTimeOffset.UtcNow;
        db.DonDatLichSet.Add(new DonDatLich
        {
            Id = id, RequestId = Guid.NewGuid(), Fingerprint = $"fp-{id}", TrackingCode = $"TRK-{id:0000}",
            KhachHangId = 1, KhungGioId = 1, TrangThai = BookingState.IN_PROGRESS,
            BatDauDuKien = now.AddHours(-2), KetThucDuKien = now.AddHours(-1), MocCuoiCa = now.AddHours(1),
            TenNguoiDat = "Nguyễn A", SoDienThoaiSnapshot = "0901234567", EmailSnapshot = "a@petspa.vn",
            EmailDelivery = "SENT", TongTamTinh = 300_000m, ChinhSachSnapshot = "{}"
        });
        db.ChiTietDonSet.AddRange(
            new ChiTietDon { Id = id * 10, DonDatLichId = id, ThuCungId = 1, TenPetSnapshot = "Bông", CanNangKhaiBao = 4m, TrangThaiChamSoc = otherPet },
            new ChiTietDon
            {
                Id = id * 10 + 1, DonDatLichId = id, ThuCungId = 2, TenPetSnapshot = "Mít", CanNangKhaiBao = 3m,
                TrangThaiChamSoc = cancelledPet,
                CheckInAt = cancelledCheckedIn ? now.AddHours(-2) : null,
                TraLaiAt = cancelledReturned ? now.AddMinutes(-30) : null
            });
        db.HoaDonSet.Add(new HoaDon
        {
            Id = 100 + id, DonDatLichId = id, MaHoaDon = $"HD-{id:0000}", TrangThai = InvoiceState.PAID,
            CreatedAt = now.AddMinutes(-20), PaidAt = now.AddMinutes(-15), TaoBoiId = 2, ThuBoiId = 2,
            TongTien = 300_000m, CocKhauTru = 0m, ConPhaiTra = 0m, KhachSnapshot = "{}"
        });
    }

    [Fact]
    public async Task E59_CancelledPetStillHeldAtSpa_AllowsWaiver_ReplaySafe_AndOneAudit()
    {
        using var factory = AuthApplicationFactory.Create(db =>
        {
            SeedData(db);
            // 7: cancelled after check-in, not returned -> still held -> waiver allowed
            SeedPaidBookingWithPets(db, 7, PetCareState.DONE, PetCareState.CANCELLED, cancelledCheckedIn: true, cancelledReturned: false);
            // 8: cancelled and already returned -> nothing pending -> 409
            SeedPaidBookingWithPets(db, 8, PetCareState.DONE, PetCareState.CANCELLED, cancelledCheckedIn: true, cancelledReturned: true);
            // 9: cancelled before intake (never arrived) -> nothing pending -> 409
            SeedPaidBookingWithPets(db, 9, PetCareState.DONE, PetCareState.CANCELLED, cancelledCheckedIn: false, cancelledReturned: true);
            db.SaveChanges();
        });
        using var cashier = CreateClient(factory, 2, Role.STAFF);
        var requestId = Guid.NewGuid();
        var body = new { requestId, soTienDuKien = 50_000m, lyDo = "Pet hủy vẫn còn ở spa" };

        (await cashier.PostAsJsonAsync("/api/internal/bookings/7/late-fee-waiver", body)).StatusCode.Should().Be(HttpStatusCode.Created);
        (await cashier.PostAsJsonAsync("/api/internal/bookings/7/late-fee-waiver", body)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await cashier.PostAsJsonAsync("/api/internal/bookings/7/late-fee-waiver", new { requestId, soTienDuKien = 60_000m, lyDo = "Khác" }))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);

        foreach (var id in new[] { 8, 9 })
        {
            var res = await cashier.PostAsJsonAsync($"/api/internal/bookings/{id}/late-fee-waiver",
                new { requestId = Guid.NewGuid(), soTienDuKien = 50_000m, lyDo = "Không còn pet chờ trả" });
            res.StatusCode.Should().Be(HttpStatusCode.Conflict, $"booking {id}");
        }

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
        (await db.AuditLogSet.CountAsync(a => a.HanhDong == "LATE_FEE_WAIVER" && a.RequestId == requestId)).Should().Be(1);
        (await db.HoaDonSet.CountAsync(h => h.DonDatLichId == 7)).Should().Be(1);
        (await db.PhuPhiSet.CountAsync(p => p.DonDatLichId == 7)).Should().Be(0);
    }

    private sealed class StubFileStorageService : IFileStorageService
    {
        public Task<string> UploadPhotoAsync(byte[] content, CancellationToken cancellationToken = default) =>
            Task.FromResult("checkin/test.png");

        public Task DeleteAsync(string objectPath, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<Uri> CreateReadUrlAsync(string objectPath, CancellationToken cancellationToken = default) =>
            Task.FromResult(new Uri("https://example.test/checkin/test.png"));
    }
}
