using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PetSpa.Api.Data;
using PetSpa.Api.Services.Identity;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Billing;
using PetSpa.Core.DTOs.Reporting;
using PetSpa.Core.Entities.Billing;
using PetSpa.Core.Entities.Booking;
using PetSpa.Core.Entities.Identity;
using PetSpa.Core.Entities.Scheduling;
using PetSpa.Core.Enums;
using PetSpa.Tests.Infrastructure;

namespace PetSpa.Tests.Billing;

public sealed class FinalLedgerPostgresTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task E12_And_E42_BothCommitOrders_PreserveRetainedDepositAndCreateRefund()
    {
        // Order 1: E12 NO_SHOW commits first, then E42 late receipt commits
        await using (var db1 = await PostgresTestDatabase.CreateAsync())
        {
            var clock = new MutableClock(new DateTimeOffset(2026, 11, 24, 2, 0, 0, TimeSpan.Zero));
            var (staff, bookingId, depositId) = await SeedPaidDepositBookingAsync(db1, clock.GetUtcNow());

            using var factory = new PostgresWebApplicationFactory(db1.ConnectionString).WithWebHostBuilder(b =>
                b.ConfigureServices(s => s.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock))));
            using var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Jwt(factory, staff.Id));

            var e12 = await client.PostAsJsonAsync($"/api/internal/bookings/{bookingId}/cancel", new
            {
                requestId = Guid.NewGuid(),
                loaiHuy = "NO_SHOW",
                lyDo = "Khách không liên hệ"
            });
            e12.StatusCode.Should().Be(HttpStatusCode.OK);

            var e42 = await client.PostAsJsonAsync($"/api/internal/deposits/{depositId}/receipts", new
            {
                requestId = Guid.NewGuid(),
                soTien = 200_000m,
                phuongThuc = "CASH",
                giaoDichAt = clock.GetUtcNow().AddMinutes(5)
            });
            e42.StatusCode.Should().Be(HttpStatusCode.Created);
            var dto = (await e42.Content.ReadFromJsonAsync<ApiResponse<DepositDto>>(JsonOptions))!.Data!;
            dto.ThucNhan.Should().Be(500_000m);
            dto.GiuLai.Should().Be(300_000m);
            dto.DanhHoan.Should().Be(200_000m);
        }

        // Order 2: E42 (CHO_THU -> DA_DAP_UNG) commits first, then E12 NO_SHOW commits, then late E42
        await using (var db2 = await PostgresTestDatabase.CreateAsync())
        {
            var clock = new MutableClock(new DateTimeOffset(2026, 11, 24, 2, 0, 0, TimeSpan.Zero));
            var (staff, bookingId, depositId) = await SeedPendingDepositBookingAsync(db2, clock.GetUtcNow());

            using var factory = new PostgresWebApplicationFactory(db2.ConnectionString).WithWebHostBuilder(b =>
                b.ConfigureServices(s => s.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock))));
            using var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Jwt(factory, staff.Id));

            var e42First = await client.PostAsJsonAsync($"/api/internal/deposits/{depositId}/receipts", new
            {
                requestId = Guid.NewGuid(),
                soTien = 300_000m,
                phuongThuc = "CASH",
                giaoDichAt = clock.GetUtcNow().AddMinutes(1)
            });
            e42First.StatusCode.Should().Be(HttpStatusCode.Created);

            var e12 = await client.PostAsJsonAsync($"/api/internal/bookings/{bookingId}/cancel", new
            {
                requestId = Guid.NewGuid(),
                loaiHuy = "NO_SHOW",
                lyDo = "Khách không liên hệ"
            });
            e12.StatusCode.Should().Be(HttpStatusCode.OK);

            var e42Late = await client.PostAsJsonAsync($"/api/internal/deposits/{depositId}/receipts", new
            {
                requestId = Guid.NewGuid(),
                soTien = 200_000m,
                phuongThuc = "CASH",
                giaoDichAt = clock.GetUtcNow().AddMinutes(2)
            });
            e42Late.StatusCode.Should().Be(HttpStatusCode.Created);
            var dto = (await e42Late.Content.ReadFromJsonAsync<ApiResponse<DepositDto>>(JsonOptions))!.Data!;
            dto.ThucNhan.Should().Be(500_000m);
            dto.GiuLai.Should().Be(300_000m);
            dto.DanhHoan.Should().Be(200_000m);
        }
    }

    [Fact]
    public async Task E42_FailureBetweenReceiptAndAuditWrite_RollsBackAndRetrySucceedsOnce()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var clock = new MutableClock(new DateTimeOffset(2026, 11, 24, 2, 0, 0, TimeSpan.Zero));
        var (staff, bookingId, depositId) = await SeedPaidDepositBookingAsync(database, clock.GetUtcNow());
        await using (var db = database.CreateContext())
        {
            var booking = await db.DonDatLichSet.FindAsync(bookingId);
            booking!.TrangThai = BookingState.CANCELLED;
            booking.LoaiHuy = CancellationType.NO_SHOW;
            booking.LyDoHuy = "Khách không liên hệ";
            booking.HuyAt = clock.GetUtcNow();
            await db.SaveChangesAsync();
        }

        var fault = new FailOnceOnAuditInsertInterceptor();
        using var factory = new PostgresWebApplicationFactory(database.ConnectionString).WithWebHostBuilder(b =>
            b.ConfigureServices(s =>
            {
                s.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock));
                s.AddDbContext<PetSpaDbContext>(o => o.AddInterceptors(fault));
            }));
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Jwt(factory, staff.Id));

        var reqId = Guid.NewGuid();
        var payload = new
        {
            requestId = reqId,
            soTien = 200_000m,
            phuongThuc = "CASH",
            giaoDichAt = clock.GetUtcNow().AddMinutes(5)
        };

        var failed = await client.PostAsJsonAsync($"/api/internal/deposits/{depositId}/receipts", payload);
        failed.StatusCode.Should().Be(HttpStatusCode.InternalServerError);

        await using (var verifyMid = database.CreateContext())
        {
            (await verifyMid.GiaoDichThuSet.CountAsync()).Should().Be(1);
            (await verifyMid.HoanCocSet.CountAsync()).Should().Be(0);
        }

        var retried = await client.PostAsJsonAsync($"/api/internal/deposits/{depositId}/receipts", payload);
        retried.StatusCode.Should().Be(HttpStatusCode.Created);
        var dto = (await retried.Content.ReadFromJsonAsync<ApiResponse<DepositDto>>(JsonOptions))!.Data!;
        dto.ThucNhan.Should().Be(500_000m);
        dto.GiuLai.Should().Be(300_000m);
        dto.DanhHoan.Should().Be(200_000m);
    }

    [Fact]
    public async Task E70_RefundAtVietnamDayBoundary_Buckets165959ZAnd170000ZCorrectly()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var (staff, _, depositId) = await SeedPaidDepositBookingAsync(database, new DateTimeOffset(2026, 11, 24, 10, 0, 0, TimeSpan.Zero));
        await using (var db = database.CreateContext())
        {
            var admin = await db.NhanVienSet.FirstAsync(x => x.VaiTro == Role.ADMIN);
            db.HoanCocSet.AddRange(
                new HoanCoc
                {
                    RequestId = Guid.NewGuid(),
                    TienCocId = depositId,
                    SoTien = 100_000m,
                    TrangThai = RefundState.DA_HOAN,
                    LyDo = "Boundary before midnight VN",
                    HoanAt = new DateTimeOffset(2026, 11, 24, 16, 59, 59, TimeSpan.Zero),
                    ThamChieu = "B1",
                    TaoBoiId = admin.Id,
                    CreatedAt = DateTimeOffset.UtcNow,
                    UpdatedAt = DateTimeOffset.UtcNow
                },
                new HoanCoc
                {
                    RequestId = Guid.NewGuid(),
                    TienCocId = depositId,
                    SoTien = 200_000m,
                    TrangThai = RefundState.DA_HOAN,
                    LyDo = "Boundary at midnight VN",
                    HoanAt = new DateTimeOffset(2026, 11, 24, 17, 0, 0, TimeSpan.Zero),
                    ThamChieu = "B2",
                    TaoBoiId = admin.Id,
                    CreatedAt = DateTimeOffset.UtcNow,
                    UpdatedAt = DateTimeOffset.UtcNow
                });
            await db.SaveChangesAsync();
        }

        using var factory = new PostgresWebApplicationFactory(database.ConnectionString);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Jwt(factory, staff.Id));

        var day24Resp = await client.GetAsync("/api/admin/reports/revenue?tuNgay=2026-11-24&denNgay=2026-11-24");
        day24Resp.StatusCode.Should().Be(HttpStatusCode.OK);
        var day24 = (await day24Resp.Content.ReadFromJsonAsync<ApiResponse<RevenueReport>>(JsonOptions))!.Data!;
        day24.TongQuan.HoanCoc.Should().Be(100_000m);

        var day25Resp = await client.GetAsync("/api/admin/reports/revenue?tuNgay=2026-11-25&denNgay=2026-11-25");
        day25Resp.StatusCode.Should().Be(HttpStatusCode.OK);
        var day25 = (await day25Resp.Content.ReadFromJsonAsync<ApiResponse<RevenueReport>>(JsonOptions))!.Data!;
        day25.TongQuan.HoanCoc.Should().Be(200_000m);
    }

    private static string Jwt(WebApplicationFactory<Program> factory, int actorId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
        var actor = db.NhanVienSet.Single(x => x.Id == actorId);
        return scope.ServiceProvider.GetRequiredService<ITokenService>().GenerateToken(actor).Token;
    }

    private static Task<(NhanVien Staff, int BookingId, int DepositId)> SeedPaidDepositBookingAsync(
        PostgresTestDatabase database, DateTimeOffset now) =>
        SeedBookingInternalAsync(database, now, DepositRequestState.DA_DAP_UNG, withInitialReceipt: true);

    private static Task<(NhanVien Staff, int BookingId, int DepositId)> SeedPendingDepositBookingAsync(
        PostgresTestDatabase database, DateTimeOffset now) =>
        SeedBookingInternalAsync(database, now, DepositRequestState.CHO_THU, withInitialReceipt: false);

    private static async Task<(NhanVien Staff, int BookingId, int DepositId)> SeedBookingInternalAsync(
        PostgresTestDatabase database, DateTimeOffset now, DepositRequestState depositState, bool withInitialReceipt)
    {
        await using var db = database.CreateContext();
        var perms = new[] { "DEPOSIT_CONFIRM", "DEPOSIT_REFUND", "BOOKING_APPROVE", "REPORT_READ" };
        var existingPerms = await db.QuyenSet.Select(q => q.MaQuyen).ToHashSetAsync();
        foreach (var p in perms.Where(p => !existingPerms.Contains(p)))
            db.QuyenSet.Add(new Quyen { MaQuyen = p, TenQuyen = p });

        var staff = new NhanVien
        {
            TenDangNhap = "staff_ledger", Email = "staff_ledger@local", MatKhauHash = "hash",
            TenNhanVien = "Staff Ledger", VaiTro = Role.STAFF, IsActive = true, CreatedAt = now, UpdatedAt = now
        };
        var admin = new NhanVien
        {
            TenDangNhap = "admin_ledger", Email = "admin_ledger@local", MatKhauHash = "hash",
            TenNhanVien = "Admin Ledger", VaiTro = Role.ADMIN, IsActive = true, CreatedAt = now, UpdatedAt = now
        };
        db.NhanVienSet.AddRange(staff, admin);
        await db.SaveChangesAsync();

        foreach (var p in perms)
        {
            db.NhanVienQuyenSet.Add(new NhanVienQuyen { NhanVienId = admin.Id, MaQuyen = p, CapBoiId = admin.Id, CapAt = now });
            if (p is "DEPOSIT_CONFIRM" or "BOOKING_APPROVE" or "REPORT_READ")
                db.NhanVienQuyenSet.Add(new NhanVienQuyen { NhanVienId = staff.Id, MaQuyen = p, CapBoiId = admin.Id, CapAt = now });
        }

        var customer = new KhachHang
        {
            HoTen = "Khach Ledger", SoDienThoai = "0909111222", Email = "khach@local",
            CreatedAt = now, UpdatedAt = now
        };
        db.KhachHangSet.Add(customer);

        var shift = new CaLamViec
        {
            TenCa = "Ca Sang", GioBatDau = new TimeOnly(8, 0), GioKetThuc = new TimeOnly(12, 0),
            SucChuaPet = 10, TranPhut = 240, IsActive = true, CreatedAt = now, UpdatedAt = now
        };
        db.CaLamViecSet.Add(shift);
        await db.SaveChangesAsync();

        var slot = new KhungGioDatLich
        {
            Ngay = DateOnly.FromDateTime(now.UtcDateTime), CaLamViecId = shift.Id,
            MoNhanKhach = true, TongSlot = 10, TranPhut = 240, SlotDaDat = 1, PhutDaGiu = 60,
            CreatedAt = now, UpdatedAt = now
        };
        db.KhungGioDatLichSet.Add(slot);
        await db.SaveChangesAsync();

        var pet = new ThuCung
        {
            TenThuCung = "Bong", LoaiPet = PetType.CHO, CanNang = 10m, KhachHangId = customer.Id,
            CreatedAt = now, UpdatedAt = now
        };
        db.ThuCungSet.Add(pet);

        var booking = new DonDatLich
        {
            TrackingCode = "TRK-LDG1", RequestId = Guid.NewGuid(), KhungGioId = slot.Id,
            KhachHangId = customer.Id, TenNguoiDat = customer.HoTen,
            SoDienThoaiSnapshot = customer.SoDienThoai, EmailSnapshot = customer.Email,
            BatDauDuKien = now.AddHours(3), KetThucDuKien = now.AddHours(4),
            TrangThai = depositState == DepositRequestState.DA_DAP_UNG ? BookingState.CONFIRMED : BookingState.PENDING,
            TongTamTinh = 1_000_000m, CreatedAt = now, UpdatedAt = now
        };
        db.DonDatLichSet.Add(booking);
        await db.SaveChangesAsync();

        db.ChiTietDonSet.Add(new ChiTietDon
        {
            DonDatLichId = booking.Id, ThuCungId = pet.Id, TenPetSnapshot = pet.TenThuCung, CanNangKhaiBao = 10m,
            TrangThaiChamSoc = PetCareState.NOT_ARRIVED, CreatedAt = now, UpdatedAt = now
        });

        var deposit = new TienCoc
        {
            DonDatLichId = booking.Id, CoSoTinhSnapshot = 1_000_000m, TyLe = 0.30m,
            SoTienYeuCau = 300_000m, HetHanAt = now.AddMinutes(30),
            TrangThaiYeuCau = depositState, CreatedAt = now, UpdatedAt = now
        };
        db.TienCocSet.Add(deposit);
        await db.SaveChangesAsync();

        if (withInitialReceipt)
        {
            db.GiaoDichThuSet.Add(new GiaoDichThu
            {
                RequestId = Guid.NewGuid(), TienCocId = deposit.Id, SoTien = 300_000m,
                PhuongThuc = PaymentMethod.CASH, GiaoDichAt = now, XacNhanAt = now,
                XacNhanBoiId = staff.Id, CreatedAt = now, UpdatedAt = now
            });
            await db.SaveChangesAsync();
        }

        return (staff, booking.Id, deposit.Id);
    }

    private sealed class FailOnceOnAuditInsertInterceptor : SaveChangesInterceptor
    {
        private int _tripped;
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context is PetSpaDbContext db &&
                db.ChangeTracker.Entries<AuditLog>().Any(e => e.State == EntityState.Added && e.Entity.HanhDong == "DEPOSIT_CONFIRM") &&
                Interlocked.Exchange(ref _tripped, 1) == 0)
            {
                throw new InvalidOperationException("Simulated failure between receipt and audit write.");
            }
            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }

    private sealed class MutableClock(DateTimeOffset initial) : TimeProvider
    {
        private DateTimeOffset _now = initial;
        public override DateTimeOffset GetUtcNow() => _now;
    }
}
