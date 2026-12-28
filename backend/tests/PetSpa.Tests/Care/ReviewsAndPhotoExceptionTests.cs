using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PetSpa.Api.Data;
using PetSpa.Api.Services.Identity;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Billing;
using PetSpa.Core.DTOs.Booking;
using PetSpa.Core.DTOs.Care;
using PetSpa.Core.Entities.Booking;
using PetSpa.Core.Entities.Identity;
using PetSpa.Core.Entities.Scheduling;
using PetSpa.Core.Enums;
using PetSpa.Tests.Infrastructure;
using Xunit;

namespace PetSpa.Tests.Care;

public class ReviewsAndPhotoExceptionTests
{
    private static string GenerateJwtFor(NhanVien nhanVien)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:SecretKey"] = AuthApplicationFactory.TestJwtSecret,
                ["Jwt:Issuer"] = "PetSpaApi",
                ["Jwt:Audience"] = "PetSpaClient",
                ["Jwt:ExpiryMinutes"] = "480"
            })
            .Build();

        return new TokenService(config).GenerateToken(nhanVien).Token;
    }

    private static readonly NhanVien AdminUser = new()
    {
        Id = 400,
        TenDangNhap = "admin_v3",
        TenNhanVien = "Quản Trị Wave 3",
        VaiTro = Role.ADMIN,
        IsActive = true
    };

    private static readonly NhanVien StaffUser = new()
    {
        Id = 401,
        TenDangNhap = "staff_v3",
        TenNhanVien = "KTV Wave 3",
        VaiTro = Role.STAFF,
        IsActive = true
    };

    private static void SeedScenario(PetSpaDbContext db, BookingState bookingState = BookingState.COMPLETED)
    {
        var now = CareTestSupport.Now;
        var hasher = new PasswordHasher<NhanVien>();

        var perms = new[]
        {
            new Quyen { MaQuyen = "REVIEW_READ", TenQuyen = "REVIEW_READ" },
            new Quyen { MaQuyen = "PHOTO_EXCEPTION_APPROVE", TenQuyen = "PHOTO_EXCEPTION_APPROVE" },
            new Quyen { MaQuyen = "CARE_UPDATE", TenQuyen = "CARE_UPDATE" }
        };
        db.QuyenSet.AddRange(perms);

        var admin = new NhanVien
        {
            Id = AdminUser.Id,
            TenDangNhap = AdminUser.TenDangNhap,
            TenNhanVien = AdminUser.TenNhanVien,
            VaiTro = Role.ADMIN,
            IsActive = true
        };
        admin.MatKhauHash = hasher.HashPassword(admin, "Password123@");

        var staff = new NhanVien
        {
            Id = StaffUser.Id,
            TenDangNhap = StaffUser.TenDangNhap,
            TenNhanVien = StaffUser.TenNhanVien,
            VaiTro = Role.STAFF,
            IsActive = true
        };
        staff.MatKhauHash = hasher.HashPassword(staff, "Password123@");
        db.NhanVienSet.AddRange(admin, staff);

        foreach (var p in perms)
        {
            db.NhanVienQuyenSet.Add(new NhanVienQuyen
            {
                NhanVienId = admin.Id,
                MaQuyen = p.MaQuyen,
                CapBoiId = admin.Id,
                CapAt = now
            });
        }
        db.NhanVienQuyenSet.Add(new NhanVienQuyen
        {
            NhanVienId = staff.Id,
            MaQuyen = "CARE_UPDATE",
            CapBoiId = admin.Id,
            CapAt = now
        });

        var shift = new CaLamViec
        {
            Id = 1, TenCa = "Ca Sáng", GioBatDau = new TimeOnly(8, 0), GioKetThuc = new TimeOnly(12, 0),
            SucChuaPet = 10, TranPhut = 240, IsActive = true
        };
        db.CaLamViecSet.Add(shift);

        var hcmZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh");
        var localDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, hcmZone).DateTime);
        db.DangKyCaSet.Add(new DangKyCa
        {
            Id = 1, NhanVienId = staff.Id, CaLamViecId = shift.Id,
            Ngay = localDate, TrangThai = ShiftRegistrationState.APPROVED
        });

        var slot = new KhungGioDatLich
        {
            Id = 1, Ngay = new DateOnly(2026, 11, 21), CaLamViecId = shift.Id,
            MoNhanKhach = true, TongSlot = 10, SlotDaDat = 1, PhutDaGiu = 60, TranPhut = 240
        };
        db.KhungGioDatLichSet.Add(slot);

        var customer = new KhachHang { Id = 1, HoTen = "Lê Thị B", SoDienThoai = "0987654321", Email = "b@example.com" };
        db.KhachHangSet.Add(customer);

        var pet = new ThuCung { Id = 1, KhachHangId = customer.Id, TenThuCung = "Bơ", LoaiPet = PetType.CHO, CanNang = 8.0m };
        db.ThuCungSet.Add(pet);

        var booking = new DonDatLich
        {
            Id = 1, RequestId = Guid.NewGuid(), Fingerprint = "seed-v3", TrackingCode = "TRK-V301",
            TrangThai = bookingState, TenNguoiDat = customer.HoTen,
            SoDienThoaiSnapshot = customer.SoDienThoai, EmailSnapshot = customer.Email,
            BatDauDuKien = now.AddHours(-2), KetThucDuKien = now.AddHours(1), MocCuoiCa = now.AddHours(2),
            TongTamTinh = 200000m, ChinhSachSnapshot = "{}", KhachHangId = customer.Id, KhungGioId = slot.Id,
            HoanTatAt = bookingState == BookingState.COMPLETED ? now.AddMinutes(-10) : null
        };
        db.DonDatLichSet.Add(booking);

        db.ChiTietDonSet.Add(new ChiTietDon
        {
            Id = 20, DonDatLichId = booking.Id, ThuCungId = pet.Id, TenPetSnapshot = pet.TenThuCung,
            CanNangKhaiBao = 8.0m, CanNangChot = 8.0m, SizeThucTe = SizeBand.M, SizeChot = SizeBand.M,
            NhanVienId = staff.Id, CheckInAt = now.AddHours(-1), CheckInBoiId = admin.Id,
            TrangThaiChamSoc = bookingState == BookingState.COMPLETED ? PetCareState.DONE : PetCareState.IN_PROGRESS
        });

        db.SaveChanges();
    }

    [Fact]
    public async Task E35_And_E36_SubmitReviewWhenCompleted_BlocksDuplicate_AndAdminListsWithPermission()
    {
        using var factory = CareTestSupport.Create(db => SeedScenario(db, BookingState.COMPLETED));
        using var client = factory.CreateClient();

        var createReq = new CreateTrackingReviewRequest(
            Guid.NewGuid(), "0987654321", "TRK-V301", 5, "Dịch vụ rất chu đáo!");

        var createRes = await client.PostAsJsonAsync("/api/tracking/reviews", createReq);
        createRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await createRes.Content.ReadFromJsonAsync<ApiResponse<ReviewDto>>();
        created!.Data!.SoSao.Should().Be(5);
        created.Data.TrackingCode.Should().Be("TRK-V301");

        // W2-E1: customer actions have no employee actor; 0 violates fk_audit_log_actor_id on PostgreSQL.
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
            var audit = db.AuditLogSet.Single(x => x.HanhDong == "TRACKING_REVIEW_CREATE");
            audit.ActorLoai.Should().Be("CUSTOMER");
            audit.ActorId.Should().BeNull();
        }

        // Second review for same booking -> 409 REVIEW_ALREADY_EXISTS
        var dupRes = await client.PostAsJsonAsync("/api/tracking/reviews", new CreateTrackingReviewRequest(
            Guid.NewGuid(), "0987654321", "TRK-V301", 4, "Gửi lại lần 2"));
        dupRes.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await dupRes.Content.ReadFromJsonAsync<ApiResponse<ReviewDto>>())!.ErrorCode.Should().Be("REVIEW_ALREADY_EXISTS");

        // Staff without REVIEW_READ -> 403
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateJwtFor(StaffUser));
        var forbiddenRes = await client.GetAsync("/api/admin/reviews");
        forbiddenRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Admin with REVIEW_READ -> 200
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateJwtFor(AdminUser));
        var listRes = await client.GetAsync("/api/admin/reviews?soSao=5");
        listRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var page = await listRes.Content.ReadFromJsonAsync<ApiResponse<PageReview>>();
        page!.Data!.TongSo.Should().Be(1);
        page.Data.Items.Single().BinhLuan.Should().Be("Dịch vụ rất chu đáo!");
    }

    [Fact]
    public async Task E52_AdminApprovesPhotoException_AndStaffMarksReadyWithoutPhoto()
    {
        using var factory = CareTestSupport.Create(db => SeedScenario(db, BookingState.IN_PROGRESS));
        using var client = factory.CreateClient();

        // Staff cannot approve photo exception -> 403
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateJwtFor(StaffUser));
        var staffApprove = await client.PostAsJsonAsync("/api/admin/booking-pets/20/photo-exception",
            new ReasonCommand { RequestId = Guid.NewGuid(), LyDo = "Staff tự duyệt" });
        staffApprove.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Admin approves photo exception -> 201 on first call, 200 on replay with same ID (C29 / FR-012)
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateJwtFor(AdminUser));
        var exceptionRequest = new ReasonCommand { RequestId = Guid.NewGuid(), LyDo = "Camera quầy đang bảo trì" };
        var adminApprove = await client.PostAsJsonAsync("/api/admin/booking-pets/20/photo-exception", exceptionRequest);
        adminApprove.StatusCode.Should().Be(HttpStatusCode.Created);
        var exceptionBody = await adminApprove.Content.ReadFromJsonAsync<ApiResponse<PhotoExceptionResultDto>>();
        var exceptionId = exceptionBody!.Data!.MaNgoaiLeAnh;
        exceptionId.Should().BeGreaterThan(0);

        var replayApprove = await client.PostAsJsonAsync("/api/admin/booking-pets/20/photo-exception", exceptionRequest);
        replayApprove.StatusCode.Should().Be(HttpStatusCode.OK);
        var replayBody = await replayApprove.Content.ReadFromJsonAsync<ApiResponse<PhotoExceptionResultDto>>();
        replayBody!.Data!.MaNgoaiLeAnh.Should().Be(exceptionId);

        // Staff transitions pet to READY without photo using MaNgoaiLeAnh -> 200
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateJwtFor(StaffUser));
        using var form = new MultipartFormDataContent();
        var payloadJson = JsonSerializer.Serialize(new
        {
            requestId = Guid.NewGuid(),
            hanhDong = "READY",
            maNgoaiLeAnh = exceptionId
        });
        form.Add(new StringContent(payloadJson), "payload");

        var readyRes = await client.PostAsync("/api/internal/booking-pets/20/care-actions", form);
        readyRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var petBody = await readyRes.Content.ReadFromJsonAsync<ApiResponse<BookingPet>>();
        petBody!.Data!.TrangThai.Should().Be("READY");
    }
}
