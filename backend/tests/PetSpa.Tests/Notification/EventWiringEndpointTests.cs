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
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using PetSpa.Api.Data;
using PetSpa.Api.Services.Notification;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Availability;
using PetSpa.Core.DTOs.Billing;
using PetSpa.Core.DTOs.Booking;
using PetSpa.Core.DTOs.Care;
using PetSpa.Core.DTOs.Notification;
using PetSpa.Core.Entities.Billing;
using PetSpa.Core.Entities.Booking;
using PetSpa.Core.Entities.Identity;
using PetSpa.Core.Entities.Scheduling;
using PetSpa.Core.Enums;
using PetSpa.Tests.Infrastructure;

namespace PetSpa.Tests.Notification;

public sealed class EventWiringEndpointTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private sealed class CountingDeadSmtpSender : IOutboxEmailSender
    {
        public int Calls { get; private set; }

        public Task SendAsync(string recipient, RenderedEmail email, CancellationToken cancellationToken = default)
        {
            Calls++;
            throw new InvalidOperationException("SMTP is unreachable.");
        }
    }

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
        var now = DateTimeOffset.UtcNow;

        var admin = new NhanVien { Id = 1, TenDangNhap = "admin", TenNhanVien = "Admin", VaiTro = Role.ADMIN, IsActive = true };
        var staff = new NhanVien { Id = 2, TenDangNhap = "staff", TenNhanVien = "Staff", VaiTro = Role.STAFF, IsActive = true };
        db.NhanVienSet.AddRange(admin, staff);

        var perms = new[]
        {
            "BOOKING_CREATE", "BOOKING_APPROVE", "BOOKING_RESCHEDULE",
            "INVOICE_CREATE", "DEPOSIT_REFUND", "CARE_UPDATE", "PET_CANCEL_LINE"
        };
        foreach (var perm in perms)
        {
            db.QuyenSet.Add(new Quyen { MaQuyen = perm, TenQuyen = perm });
            db.NhanVienQuyenSet.Add(new NhanVienQuyen { NhanVienId = 1, MaQuyen = perm });
            db.NhanVienQuyenSet.Add(new NhanVienQuyen { NhanVienId = 2, MaQuyen = perm });
        }

        db.CauHinhHeThongSet.Add(new CauHinhHeThong
        {
            Khoa = "EXTENSION_SETTINGS",
            GiaTri = "{\"otpEmail\":false,\"cocHotel\":false,\"giuCho\":false}",
            PhienBan = 1,
            SuaBoiId = 1
        });

        (SizeBand Code, decimal From, decimal? To)[] bands =
            [(SizeBand.S, 0m, 5m), (SizeBand.M, 5m, 15m), (SizeBand.L, 15m, 25m), (SizeBand.XL, 25m, null)];
        for (var i = 0; i < bands.Length; i++)
            db.HeSoCanNangSet.Add(new HeSoCanNang { Id = i + 1, MaSize = bands[i].Code, CanNangTu = bands[i].From, CanNangDen = bands[i].To });

        db.DichVuSet.AddRange(
            new DichVu { Id = 1, TenDichVu = "Tắm Spa", LoaiDichVu = "SPA", ThoiLuongPhut = 60, IsActive = true },
            new DichVu { Id = 2, TenDichVu = "Cắt móng", LoaiDichVu = "SPA", ThoiLuongPhut = 30, IsActive = true });
        for (var i = 1; i <= 4; i++)
        {
            db.BangGiaSizeSet.Add(new BangGiaSize { DichVuId = 1, SizeId = i, DonGia = 100_000m * i });
            db.BangGiaSizeSet.Add(new BangGiaSize { DichVuId = 2, SizeId = i, DonGia = 50_000m * i });
        }

        var shift1 = new CaLamViec
        {
            Id = 1, TenCa = "Sáng", GioBatDau = new TimeOnly(8, 0), GioKetThuc = new TimeOnly(12, 0),
            SucChuaPet = 20, TranPhut = 1200, IsActive = true
        };
        var shift2 = new CaLamViec
        {
            Id = 2, TenCa = "Chiều", GioBatDau = new TimeOnly(13, 0), GioKetThuc = new TimeOnly(17, 0),
            SucChuaPet = 20, TranPhut = 1200, IsActive = true
        };
        db.CaLamViecSet.AddRange(shift1, shift2);

        db.DangKyCaSet.AddRange(
            new DangKyCa { Id = 1, NhanVienId = 1, CaLamViecId = 1, Ngay = today.AddDays(2), TrangThai = ShiftRegistrationState.APPROVED },
            new DangKyCa { Id = 2, NhanVienId = 1, CaLamViecId = 2, Ngay = today.AddDays(3), TrangThai = ShiftRegistrationState.APPROVED },
            new DangKyCa { Id = 3, NhanVienId = 1, CaLamViecId = 1, Ngay = today, TrangThai = ShiftRegistrationState.APPROVED });

        db.KhungGioDatLichSet.AddRange(
            new KhungGioDatLich { Id = 1, CaLamViecId = 1, Ngay = today.AddDays(2), MoNhanKhach = true, TongSlot = 20, TranPhut = 1200 },
            new KhungGioDatLich { Id = 2, CaLamViecId = 2, Ngay = today.AddDays(3), MoNhanKhach = true, TongSlot = 20, TranPhut = 1200 },
            new KhungGioDatLich { Id = 3, CaLamViecId = 1, Ngay = today, MoNhanKhach = true, TongSlot = 20, TranPhut = 1200 });

        var cust = new KhachHang { Id = 1, HoTen = "Khách Outbox", SoDienThoai = "0908889999", Email = "outbox@test.vn" };
        db.KhachHangSet.Add(cust);
        db.ThuCungSet.Add(new ThuCung { Id = 1, KhachHangId = 1, TenThuCung = "Milo", LoaiPet = PetType.CHO, CanNang = 4m });

        // Completed booking #50 for AC1.3 rollback test + refund #51
        var completedBooking = new DonDatLich
        {
            Id = 50, RequestId = Guid.NewGuid(), Fingerprint = "fp-50", TrackingCode = "TRK-5000",
            KhachHangId = 1, KhungGioId = 3, TrangThai = BookingState.COMPLETED,
            TenNguoiDat = "Khách Outbox", SoDienThoaiSnapshot = "0908889999", EmailSnapshot = "outbox@test.vn",
            BatDauDuKien = now.AddDays(-1), KetThucDuKien = now.AddDays(-1).AddHours(2), MocCuoiCa = now.AddDays(-1).AddHours(4),
            TongTamTinh = 100_000m, EmailDelivery = "SENT"
        };
        db.DonDatLichSet.Add(completedBooking);

        // Cancelled booking #51 with CHO_HOAN refund #10 for E45 test
        var refundBooking = new DonDatLich
        {
            Id = 51, RequestId = Guid.NewGuid(), Fingerprint = "fp-51", TrackingCode = "TRK-5100",
            KhachHangId = 1, KhungGioId = 3, TrangThai = BookingState.CANCELLED, LoaiHuy = CancellationType.CUSTOMER_CANCELLED,
            LyDoHuy = "Khách hủy", HuyAt = now.AddHours(-1),
            TenNguoiDat = "Khách Outbox", SoDienThoaiSnapshot = "0908889999", EmailSnapshot = "outbox@test.vn",
            BatDauDuKien = now.AddDays(2), KetThucDuKien = now.AddDays(2).AddHours(2), MocCuoiCa = now.AddDays(2).AddHours(4),
            TongTamTinh = 100_000m, EmailDelivery = "SENT"
        };
        var deposit = new TienCoc
        {
            Id = 10, DonDatLichId = 51, CoSoTinhSnapshot = 100_000m, TyLe = 0.5m, SoTienYeuCau = 50_000m,
            HetHanAt = now.AddHours(1), TrangThaiYeuCau = DepositRequestState.DA_DAP_UNG
        };
        deposit.GiaoDichThuTienCocItems.Add(new GiaoDichThu
        {
            Id = 10, TienCocId = 10, RequestId = Guid.NewGuid(), SoTien = 50_000m, PhuongThuc = PaymentMethod.BANK_TRANSFER,
            GiaoDichAt = now.AddHours(-2), XacNhanAt = now.AddHours(-2), XacNhanBoiId = 1
        });
        deposit.HoanCocTienCocItems.Add(new HoanCoc
        {
            Id = 10, TienCocId = 10, RequestId = Guid.NewGuid(), SoTien = 50_000m, TrangThai = RefundState.CHO_HOAN,
            LyDo = "Hoàn cọc hủy sớm", TaoBoiId = 1
        });
        refundBooking.TienCocDonDatLich = deposit;
        db.DonDatLichSet.Add(refundBooking);

        // IN_PROGRESS booking #52 for E20, E21, E22a/b/c, E47 (SERVICES_CHANGED coalescing)
        var careBooking = new DonDatLich
        {
            Id = 52, RequestId = Guid.NewGuid(), Fingerprint = "fp-52", TrackingCode = "TRK-5200",
            KhachHangId = 1, KhungGioId = 3, TrangThai = BookingState.IN_PROGRESS,
            TenNguoiDat = "Khách Outbox", SoDienThoaiSnapshot = "0908889999", EmailSnapshot = "outbox@test.vn",
            BatDauDuKien = now, KetThucDuKien = now.AddHours(2), MocCuoiCa = now.AddHours(4),
            TongTamTinh = 100_000m, EmailDelivery = "SENT"
        };
        careBooking.ChiTietDonDonDatLichItems.Add(new ChiTietDon
        {
            Id = 520, DonDatLichId = 52, ThuCungId = 1, TenPetSnapshot = "Milo", CanNangKhaiBao = 4m,
            SizeChot = SizeBand.S, TrangThaiChamSoc = PetCareState.IN_PROGRESS, NhanVienId = 1, CheckInAt = now.AddMinutes(-15),
            DichVuTrongDonChiTietDonItems =
            [
                new DichVuTrongDon
                {
                    Id = 5200, ChiTietDonId = 520, DichVuId = 1, KhungGioId = 3, TenSnapshot = "Tắm Spa",
                    ThoiLuongSnapshot = 60, TrangThai = OrderServiceState.CHO_THUC_HIEN, SizeChot = SizeBand.S, GiaChot = 100_000m,
                    BangGiaSizeSnapshot = "{\"S\":100000}"
                }
            ]
        });
        careBooking.ChiTietDonDonDatLichItems.Add(new ChiTietDon
        {
            Id = 521, DonDatLichId = 52, ThuCungId = 1, TenPetSnapshot = "Milo 2", CanNangKhaiBao = 4m,
            SizeChot = SizeBand.S, TrangThaiChamSoc = PetCareState.WAITING, NhanVienId = 1,
            DichVuTrongDonChiTietDonItems =
            [
                new DichVuTrongDon
                {
                    Id = 5210, ChiTietDonId = 521, DichVuId = 1, KhungGioId = 3, TenSnapshot = "Tắm Spa",
                    ThoiLuongSnapshot = 60, TrangThai = OrderServiceState.CHO_THUC_HIEN, SizeChot = SizeBand.S, GiaChot = 100_000m,
                    BangGiaSizeSnapshot = "{\"S\":100000}"
                }
            ]
        });
        db.DonDatLichSet.Add(careBooking);

        // Booking #53 with empty EmailSnapshot for AC1.2 missing-email test & #54 for E12 STAFF_REJECTED
        db.DonDatLichSet.AddRange(
            new DonDatLich
            {
                Id = 53, RequestId = Guid.NewGuid(), Fingerprint = "fp-53", TrackingCode = "TRK-5300",
                KhachHangId = 1, KhungGioId = 3, TrangThai = BookingState.PENDING,
                TenNguoiDat = "No Email", SoDienThoaiSnapshot = "0908889999", EmailSnapshot = "",
                BatDauDuKien = now.AddDays(1), KetThucDuKien = now.AddDays(1).AddHours(2), MocCuoiCa = now.AddDays(1).AddHours(4),
                TongTamTinh = 100_000m
            },
            new DonDatLich
            {
                Id = 54, RequestId = Guid.NewGuid(), Fingerprint = "fp-54", TrackingCode = "TRK-5400",
                KhachHangId = 1, KhungGioId = 3, TrangThai = BookingState.PENDING,
                TenNguoiDat = "Khách E12", SoDienThoaiSnapshot = "0908889999", EmailSnapshot = "e12@test.vn",
                BatDauDuKien = now.AddDays(1), KetThucDuKien = now.AddDays(1).AddHours(2), MocCuoiCa = now.AddDays(1).AddHours(4),
                TongTamTinh = 100_000m
            });

        db.SaveChanges();
    }

    [Fact]
    public async Task BookingLifecycle_EnqueuesOutboxEventsInTransaction_SetsQueued_AndNeverCallsSmtp()
    {
        var deadSmtp = new CountingDeadSmtpSender();
        using var factory = AuthApplicationFactory.Create(SeedData).WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.Replace(ServiceDescriptor.Singleton<IOutboxEmailSender>(deadSmtp))));
        using var publicClient = factory.CreateClient();
        using var admin = CreateStaffClient(factory, 1, Role.ADMIN);
        var today = HcmToday();

        // AC1.10: E04 with dead SMTP returns 201 + QUEUED without calling SMTP
        var createPayload = new BookingCreate(
            RequestId: Guid.NewGuid(),
            LienHe: new Contact("Khách Outbox", "0908889999", "outbox@test.vn"),
            MaKhungGio: 1,
            NgayTra: today.AddDays(2),
            ThuCung: [new PetSelection(4m, [new ServiceSelection { MaDichVu = 1, MaKhungGio = 1 }], TenThuCung: "Cún", LoaiPet: "CHO")]);

        var e04Res = await publicClient.PostAsJsonAsync("/api/bookings", createPayload, JsonOptions);
        e04Res.StatusCode.Should().Be(HttpStatusCode.Created);
        var e04Json = JsonNode.Parse(await e04Res.Content.ReadAsStringAsync())!["data"]!;
        e04Json["emailDelivery"]!.GetValue<string>().Should().Be("QUEUED");
        var bookingId = e04Json["maDon"]!.GetValue<int>();
        var trackingCode = e04Json["trackingCode"]!.GetValue<string>();
        deadSmtp.Calls.Should().Be(0);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
            var createdOutbox = await db.EmailOutboxSet.SingleAsync(x => x.DonDatLichId == bookingId && x.Loai == "BOOKING_CREATED");
            createdOutbox.NguoiNhan.Should().Be("outbox@test.vn");
            createdOutbox.DedupeKey.Should().Be($"BOOKING_CREATED:{bookingId}");
            createdOutbox.TrangThai.Should().Be(EmailOutboxStatus.PENDING);
        }

        // E11 Confirm -> BOOKING_CONFIRMED
        var confirmRes = await admin.PostAsJsonAsync($"/api/internal/bookings/{bookingId}/confirm",
            new BookingCommand(Guid.NewGuid()), JsonOptions);
        confirmRes.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonNode.Parse(await confirmRes.Content.ReadAsStringAsync())!["data"]!["emailDelivery"]!.GetValue<string>().Should().Be("QUEUED");

        // AC1.1: E13 Reschedule -> BOOKING_RESCHEDULED with old & new schedule; replay keeps 1 row; failed E13 enqueues 0
        var rescheduleReqId = Guid.NewGuid();
        var reschedReq = new RescheduleRequest { RequestId = rescheduleReqId, MaKhungGio = 2, NgayTra = today.AddDays(3), LyDo = "Khách đổi lịch" };
        var e13Res = await admin.PostAsJsonAsync($"/api/internal/bookings/{bookingId}/reschedule", reschedReq, JsonOptions);
        e13Res.StatusCode.Should().Be(HttpStatusCode.OK);
        var e13Replay = await admin.PostAsJsonAsync($"/api/internal/bookings/{bookingId}/reschedule", reschedReq, JsonOptions);
        e13Replay.StatusCode.Should().Be(HttpStatusCode.OK);

        var e13Fail = await admin.PostAsJsonAsync("/api/internal/bookings/50/reschedule",
            new RescheduleRequest { RequestId = Guid.NewGuid(), MaKhungGio = 2, NgayTra = today.AddDays(3), LyDo = "Invalid" }, JsonOptions);
        e13Fail.StatusCode.Should().Be(HttpStatusCode.Conflict);

        // AC1.3: E09 on COMPLETED #50 fails 409 -> 0 outbox rows
        var e09Fail = await publicClient.PostAsJsonAsync("/api/tracking/cancel",
            new TrackingCancel { SoDienThoai = "0908889999", TrackingCode = "TRK-5000", RequestId = Guid.NewGuid(), LyDo = "Hủy muộn" }, JsonOptions);
        e09Fail.StatusCode.Should().Be(HttpStatusCode.Conflict);

        // E09 valid cancel -> BOOKING_CANCELLED
        var e09Ok = await publicClient.PostAsJsonAsync("/api/tracking/cancel",
            new TrackingCancel { SoDienThoai = "0908889999", TrackingCode = trackingCode, RequestId = Guid.NewGuid(), LyDo = "Khách hủy" }, JsonOptions);
        e09Ok.StatusCode.Should().Be(HttpStatusCode.OK);

        // E45 Refund confirm on #51 -> REFUND_CONFIRMED
        var e45Res = await admin.PostAsJsonAsync("/api/admin/refunds/10/confirm",
            new RefundConfirm
            {
                RequestId = Guid.NewGuid(),
                HoanAt = DateTimeOffset.UtcNow,
                PhuongThuc = "CASH",
                ThamChieu = "REF-10"
            }, JsonOptions);
        e45Res.StatusCode.Should().Be(HttpStatusCode.OK, await e45Res.Content.ReadAsStringAsync());

        // Missing email (#53) on E11 confirm -> 0 outbox rows (AC1.2)
        var noEmailConfirm = await admin.PostAsJsonAsync("/api/internal/bookings/53/confirm",
            new BookingCommand(Guid.NewGuid()), JsonOptions);
        noEmailConfirm.StatusCode.Should().Be(HttpStatusCode.OK);

        // E12 cancel (#54) -> 1 BOOKING_CANCELLED row
        var e12Res = await admin.PostAsJsonAsync("/api/internal/bookings/54/cancel",
            new CancelBooking(Guid.NewGuid(), "STAFF_REJECTED", "Quá tải ca sáng"), JsonOptions);
        e12Res.StatusCode.Should().Be(HttpStatusCode.OK);

        // E50 Tracking resend -> TRACKING_RESEND with donDatLichId = null and booking #52's EmailDelivery untouched
        string? booking52EmailDeliveryBefore;
        using (var preScope = factory.Services.CreateScope())
        {
            var preDb = preScope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
            booking52EmailDeliveryBefore = (await preDb.DonDatLichSet.AsNoTracking().SingleAsync(x => x.Id == 52)).EmailDelivery;
        }
        booking52EmailDeliveryBefore.Should().Be("SENT");

        var e50Res = await publicClient.PostAsJsonAsync("/api/tracking/resend",
            new TrackingResend { SoDienThoai = "0908889999", Email = "outbox@test.vn" }, JsonOptions);
        e50Res.StatusCode.Should().Be(HttpStatusCode.Accepted);

        deadSmtp.Calls.Should().Be(0);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
            var allOutbox = await db.EmailOutboxSet.OrderBy(x => x.Id).ToListAsync();

            allOutbox.Should().ContainSingle(x => x.DonDatLichId == bookingId && x.Loai == "BOOKING_CREATED");
            allOutbox.Should().ContainSingle(x => x.DonDatLichId == bookingId && x.Loai == "BOOKING_CONFIRMED");
            var reschedRow = allOutbox.Should().ContainSingle(x => x.DonDatLichId == bookingId && x.Loai == "BOOKING_RESCHEDULED").Subject;
            var payload = JsonSerializer.Deserialize<EmailOutboxPayload>(reschedRow.Payload, JsonOptions)!;
            payload.BatDauCu.Should().NotBeNull();
            payload.BatDauMoi.Should().NotBeNull();
            payload.BatDauMoi.Should().NotBe(payload.BatDauCu);

            allOutbox.Should().ContainSingle(x => x.DonDatLichId == bookingId && x.Loai == "BOOKING_CANCELLED");
            allOutbox.Should().NotContain(x => x.DonDatLichId == 50);
            allOutbox.Should().NotContain(x => x.DonDatLichId == 53);
            allOutbox.Should().ContainSingle(x => x.DonDatLichId == 54 && x.Loai == "BOOKING_CANCELLED");
            allOutbox.Should().ContainSingle(x => x.DonDatLichId == 51 && x.Loai == "REFUND_CONFIRMED" && x.DedupeKey == "REFUND_CONFIRMED:10");

            var resendRow = allOutbox.Should().ContainSingle(x => x.Loai == "TRACKING_RESEND").Subject;
            resendRow.DonDatLichId.Should().BeNull();
            resendRow.NguoiNhan.Should().Be("outbox@test.vn");
            var resendPayload = JsonSerializer.Deserialize<EmailOutboxPayload>(resendRow.Payload, JsonOptions)!;
            resendPayload.DanhSachMaDon.Should().Contain(52);

            (await db.DonDatLichSet.AsNoTracking().SingleAsync(x => x.Id == 52)).EmailDelivery.Should().Be(booking52EmailDeliveryBefore);
        }
    }

    [Fact]
    public async Task ServicesAndFeesMutations_EnqueueServicesChanged_CoalesceWithinWindow_AndCreateNewRowAfterSending()
    {
        using var factory = AuthApplicationFactory.Create(SeedData);
        using var admin = CreateStaffClient(factory, 1, Role.ADMIN);

        // 1. E20 Add extra service on pet #520 -> creates 1 SERVICES_CHANGED row (~now+10m)
        var e20Res = await admin.PostAsJsonAsync("/api/internal/booking-pets/520/extra-services",
            new ExtraServiceRequest { RequestId = Guid.NewGuid(), MaDichVu = 2, MaKhungGio = 3, LyDo = "Thêm cắt móng" }, JsonOptions);
        e20Res.StatusCode.Should().Be(HttpStatusCode.Created);
        var addedServiceId = JsonNode.Parse(await e20Res.Content.ReadAsStringAsync())!["data"]!["maDichVuTrongDon"]!.GetValue<int>();

        // 2. E22a Add fee on booking #52 -> coalesced into existing PENDING row (still 1 row)
        var e22aRes = await admin.PostAsJsonAsync("/api/internal/bookings/52/fees",
            new FeeCreate { RequestId = Guid.NewGuid(), TenPhuPhi = "Phụ phí vệ sinh đặc biệt", SoTien = 30_000m, LyDo = "Chăm sóc thêm" }, JsonOptions);
        e22aRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var feeId = JsonNode.Parse(await e22aRes.Content.ReadAsStringAsync())!["data"]!["maPhuPhi"]!.GetValue<int>();

        // 3. E22b Edit fee & E21 CANCEL extra service -> still 1 PENDING row
        var e22bRes = await admin.PatchAsJsonAsync($"/api/internal/fees/{feeId}",
            new FeeEdit { RequestId = Guid.NewGuid(), SoTien = 40_000m, LyDo = "Điều chỉnh phụ phí" }, JsonOptions);
        e22bRes.StatusCode.Should().Be(HttpStatusCode.OK);

        var e21Res = await admin.PostAsJsonAsync($"/api/internal/extra-services/{addedServiceId}/actions",
            new ServiceActionRequest { RequestId = Guid.NewGuid(), HanhDong = "CANCEL", LyDo = "Khách đổi ý" }, JsonOptions);
        e21Res.StatusCode.Should().Be(HttpStatusCode.OK);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
            var pendingRows = await db.EmailOutboxSet.Where(x => x.DonDatLichId == 52 && x.Loai == "SERVICES_CHANGED").ToListAsync();
            pendingRows.Should().ContainSingle();
            pendingRows[0].GuiLucSomNhat.Should().BeAfter(pendingRows[0].CreatedAt.AddMinutes(9));
            (await db.DonDatLichSet.SingleAsync(x => x.Id == 52)).EmailDelivery.Should().Be("QUEUED");

            // Move existing PENDING row to SENDING -> next change (E22c / E47) must create a 2nd PENDING row
            pendingRows[0].TrangThai = EmailOutboxStatus.SENDING;
            await db.SaveChangesAsync();
        }

        // 4. E22c Cancel fee -> creates 2nd SERVICES_CHANGED row
        var e22cRes = await admin.PostAsJsonAsync($"/api/internal/fees/{feeId}/cancel",
            new ReasonCommand { RequestId = Guid.NewGuid(), LyDo = "Miễn phụ phí" }, JsonOptions);
        e22cRes.StatusCode.Should().Be(HttpStatusCode.OK);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
            var rows = await db.EmailOutboxSet.Where(x => x.DonDatLichId == 52 && x.Loai == "SERVICES_CHANGED").ToListAsync();
            rows.Should().HaveCount(2);
            rows[1].TrangThai = EmailOutboxStatus.SENDING;
            await db.SaveChangesAsync();
        }

        // 5. E47 Cancel pet #521 -> creates 3rd SERVICES_CHANGED row (NOT BOOKING_CANCELLED)
        var e47Res = await admin.PostAsJsonAsync("/api/admin/booking-pets/521/cancel",
            new PetCancelRequest { RequestId = Guid.NewGuid(), LyDo = "Hủy bé thứ 2" }, JsonOptions);
        e47Res.StatusCode.Should().Be(HttpStatusCode.OK);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
            (await db.EmailOutboxSet.Where(x => x.DonDatLichId == 52 && x.Loai == "SERVICES_CHANGED").CountAsync()).Should().Be(3);
            (await db.EmailOutboxSet.Where(x => x.DonDatLichId == 52 && x.Loai == "BOOKING_CANCELLED").CountAsync()).Should().Be(0);
        }
    }
}
