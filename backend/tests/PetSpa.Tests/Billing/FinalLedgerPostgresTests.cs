using System.Data.Common;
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
using Npgsql;
using PetSpa.Api.Data;
using PetSpa.Api.Services.Identity;
using PetSpa.Api.Services.Storage;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Billing;
using PetSpa.Core.DTOs.Reporting;
using PetSpa.Core.Entities.Billing;
using PetSpa.Core.Entities.Booking;
using PetSpa.Core.Entities.Identity;
using PetSpa.Core.Entities.Scheduling;
using PetSpa.Core.Enums;
using PetSpa.Tests.Care;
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

    [Fact]
    public async Task E47_And_E48_SameAndDifferentPets_BothCommitOrders_EnforceBookingInvariants()
    {
        // Different pets: pet1 (READY), pet2 (IN_PROGRESS)
        // Order 1: E48(pet1) then E47(pet2) -> E47 fails 409 because pet1 was early-handed over and pet2 is the last pet in clinic
        await using (var db1 = await PostgresTestDatabase.CreateAsync())
        {
            var now = new DateTimeOffset(2026, 11, 24, 2, 0, 0, TimeSpan.Zero);
            var (adminId, pet1Id, pet2Id) = await SeedTwoCheckedInPetsAsync(db1, now);
            using var factory = new PostgresWebApplicationFactory(db1.ConnectionString).WithWebHostBuilder(b =>
                b.ConfigureServices(s => s.Replace(ServiceDescriptor.Singleton<TimeProvider>(new MutableClock(now)))));
            using var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Jwt(factory, adminId));

            var e48 = await client.PostAsJsonAsync($"/api/admin/booking-pets/{pet1Id}/early-handover", new
            {
                requestId = Guid.NewGuid(),
                lyDo = "Khách đón bé 1 trước"
            });
            e48.StatusCode.Should().Be(HttpStatusCode.OK);

            var e47 = await client.PostAsJsonAsync($"/api/admin/booking-pets/{pet2Id}/cancel", new
            {
                requestId = Guid.NewGuid(),
                lyDo = "Thử hủy bé cuối",
                soDemDaO = 0,
                maThanhPhanDaLam = Array.Empty<int>()
            });
            e47.StatusCode.Should().Be(HttpStatusCode.Conflict);
        }

        // Order 2: E47(pet2) then E48(pet1) -> E48 fails 409 because no other pet remains in clinic
        await using (var db2 = await PostgresTestDatabase.CreateAsync())
        {
            var now = new DateTimeOffset(2026, 11, 24, 2, 0, 0, TimeSpan.Zero);
            var (adminId, pet1Id, pet2Id) = await SeedTwoCheckedInPetsAsync(db2, now);
            using var factory = new PostgresWebApplicationFactory(db2.ConnectionString).WithWebHostBuilder(b =>
                b.ConfigureServices(s => s.Replace(ServiceDescriptor.Singleton<TimeProvider>(new MutableClock(now)))));
            using var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Jwt(factory, adminId));

            var e47 = await client.PostAsJsonAsync($"/api/admin/booking-pets/{pet2Id}/cancel", new
            {
                requestId = Guid.NewGuid(),
                lyDo = "Hủy bé 2",
                soDemDaO = 0,
                maThanhPhanDaLam = Array.Empty<int>()
            });
            e47.StatusCode.Should().Be(HttpStatusCode.OK);

            var e48 = await client.PostAsJsonAsync($"/api/admin/booking-pets/{pet1Id}/early-handover", new
            {
                requestId = Guid.NewGuid(),
                lyDo = "Thử nhận sớm bé 1"
            });
            e48.StatusCode.Should().Be(HttpStatusCode.Conflict);
        }

        // Same pet (pet1 READY): E48(pet1) then E47(pet1) -> 409; and E47(pet1) then E48(pet1) -> 409
        await using (var db3 = await PostgresTestDatabase.CreateAsync())
        {
            var now = new DateTimeOffset(2026, 11, 24, 2, 0, 0, TimeSpan.Zero);
            var (adminId, pet1Id, _) = await SeedTwoCheckedInPetsAsync(db3, now);
            using var factory = new PostgresWebApplicationFactory(db3.ConnectionString).WithWebHostBuilder(b =>
                b.ConfigureServices(s => s.Replace(ServiceDescriptor.Singleton<TimeProvider>(new MutableClock(now)))));
            using var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Jwt(factory, adminId));

            (await client.PostAsJsonAsync($"/api/admin/booking-pets/{pet1Id}/early-handover", new
            {
                requestId = Guid.NewGuid(),
                lyDo = "Nhận sớm bé 1"
            })).StatusCode.Should().Be(HttpStatusCode.OK);

            (await client.PostAsJsonAsync($"/api/admin/booking-pets/{pet1Id}/cancel", new
            {
                requestId = Guid.NewGuid(),
                lyDo = "Hủy bé 1 sau nhận sớm",
                soDemDaO = 0,
                maThanhPhanDaLam = Array.Empty<int>()
            })).StatusCode.Should().Be(HttpStatusCode.Conflict);
        }

        await using (var db4 = await PostgresTestDatabase.CreateAsync())
        {
            var now = new DateTimeOffset(2026, 11, 24, 2, 0, 0, TimeSpan.Zero);
            var (adminId, pet1Id, _) = await SeedTwoCheckedInPetsAsync(db4, now);
            using var factory = new PostgresWebApplicationFactory(db4.ConnectionString).WithWebHostBuilder(b =>
                b.ConfigureServices(s => s.Replace(ServiceDescriptor.Singleton<TimeProvider>(new MutableClock(now)))));
            using var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Jwt(factory, adminId));

            (await client.PostAsJsonAsync($"/api/admin/booking-pets/{pet1Id}/cancel", new
            {
                requestId = Guid.NewGuid(),
                lyDo = "Hủy bé 1 trước",
                soDemDaO = 0,
                maThanhPhanDaLam = Array.Empty<int>()
            })).StatusCode.Should().Be(HttpStatusCode.OK);

            (await client.PostAsJsonAsync($"/api/admin/booking-pets/{pet1Id}/early-handover", new
            {
                requestId = Guid.NewGuid(),
                lyDo = "Nhận sớm bé 1 sau hủy"
            })).StatusCode.Should().Be(HttpStatusCode.Conflict);
        }
    }

    private static async Task<(int AdminId, int Pet1Id, int Pet2Id)> SeedTwoCheckedInPetsAsync(
        PostgresTestDatabase database, DateTimeOffset now)
    {
        await using var db = database.CreateContext();
        var perms = new[] { "PET_CANCEL_LINE", "EARLY_HANDOVER_APPROVE", "PET_HANDOVER" };
        var existingPerms = await db.QuyenSet.Select(q => q.MaQuyen).ToHashSetAsync();
        foreach (var p in perms.Where(p => !existingPerms.Contains(p)))
            db.QuyenSet.Add(new Quyen { MaQuyen = p, TenQuyen = p });

        var admin = new NhanVien
        {
            TenDangNhap = "admin_b2", Email = "admin_b2@local", MatKhauHash = "hash",
            TenNhanVien = "Admin B2", VaiTro = Role.ADMIN, IsActive = true, CreatedAt = now, UpdatedAt = now
        };
        db.NhanVienSet.Add(admin);
        await db.SaveChangesAsync();

        foreach (var p in perms)
            db.NhanVienQuyenSet.Add(new NhanVienQuyen { NhanVienId = admin.Id, MaQuyen = p, CapBoiId = admin.Id, CapAt = now });

        var customer = new KhachHang
        {
            HoTen = "Khach B2", SoDienThoai = "0909333444", Email = "khachb2@local",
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

        var p1 = new ThuCung { TenThuCung = "Pet1", LoaiPet = PetType.CHO, CanNang = 10m, KhachHangId = customer.Id, CreatedAt = now, UpdatedAt = now };
        var p2 = new ThuCung { TenThuCung = "Pet2", LoaiPet = PetType.CHO, CanNang = 10m, KhachHangId = customer.Id, CreatedAt = now, UpdatedAt = now };
        db.ThuCungSet.AddRange(p1, p2);
        await db.SaveChangesAsync();

        var booking = new DonDatLich
        {
            TrackingCode = "TRK-B2RC", RequestId = Guid.NewGuid(), KhungGioId = slot.Id,
            KhachHangId = customer.Id, TenNguoiDat = customer.HoTen,
            SoDienThoaiSnapshot = customer.SoDienThoai, EmailSnapshot = customer.Email,
            BatDauDuKien = now, KetThucDuKien = now.AddHours(2),
            TrangThai = BookingState.IN_PROGRESS, TongTamTinh = 400_000m, CreatedAt = now, UpdatedAt = now
        };
        db.DonDatLichSet.Add(booking);
        await db.SaveChangesAsync();

        var cp1 = new ChiTietDon
        {
            DonDatLichId = booking.Id, ThuCungId = p1.Id, TenPetSnapshot = p1.TenThuCung, CanNangKhaiBao = 10m,
            TrangThaiChamSoc = PetCareState.READY, CheckInAt = now.AddMinutes(-30), ReadyAt = now.AddMinutes(-5),
            CreatedAt = now, UpdatedAt = now
        };
        var cp2 = new ChiTietDon
        {
            DonDatLichId = booking.Id, ThuCungId = p2.Id, TenPetSnapshot = p2.TenThuCung, CanNangKhaiBao = 10m,
            TrangThaiChamSoc = PetCareState.IN_PROGRESS, CheckInAt = now.AddMinutes(-30),
            CreatedAt = now, UpdatedAt = now
        };
        db.ChiTietDonSet.AddRange(cp1, cp2);
        await db.SaveChangesAsync();

        return (admin.Id, cp1.Id, cp2.Id);
    }

    [Fact]
    public async Task E26_And_E42_DuplicateBankReferenceAcrossBookings_Returns409AndRollsBackLoser()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var now = new DateTimeOffset(2026, 11, 24, 2, 0, 0, TimeSpan.Zero);
        var (actorId, booking1Id, deposit1Id, invoice2Id) = await SeedTwoBookingsForBankConflictAsync(database, now);

        using var factory = new PostgresWebApplicationFactory(database.ConnectionString).WithWebHostBuilder(b =>
            b.ConfigureServices(s =>
            {
                s.Replace(ServiceDescriptor.Singleton<TimeProvider>(new MutableClock(now)));
                s.Replace(ServiceDescriptor.Singleton<IFileStorageService>(new FakeFileStorage()));
            }));
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Jwt(factory, actorId));

        // E42 records (" vcb ", " 00999abc ") -> normalized to ("VCB", "00999ABC")
        var e42 = await client.PostAsJsonAsync($"/api/internal/deposits/{deposit1Id}/receipts", new
        {
            requestId = Guid.NewGuid(),
            soTien = 300_000m,
            phuongThuc = "BANK_TRANSFER",
            giaoDichAt = now,
            nganHang = " vcb ",
            maGiaoDich = " 00999abc "
        });
        e42.StatusCode.Should().Be(HttpStatusCode.Created);

        // E26 on booking 2 with same pair ("VCB", "00999ABC") -> 409 INVALID_TRANSITION and rollback!
        var e26 = await client.PostAsJsonAsync($"/api/internal/invoices/{invoice2Id}/checkout", new
        {
            requestId = Guid.NewGuid(),
            phuongThuc = "BANK_TRANSFER",
            soTienThucNhan = 400_000m,
            soTienDaTraLai = 0m,
            nganHang = "VCB",
            thamChieu = "00999ABC"
        });
        e26.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await e26.Content.ReadFromJsonAsync<ApiResponse<InvoiceResponseDto>>(JsonOptions))!.ErrorCode.Should().Be("INVALID_TRANSITION");

        await using var verify = database.CreateContext();
        (await verify.HoaDonSet.SingleAsync(h => h.Id == invoice2Id)).TrangThai.Should().Be(InvoiceState.UNPAID);
        (await verify.GiaoDichThuSet.CountAsync(g => g.HoaDonId == invoice2Id)).Should().Be(0);
        (await verify.GiaoDichThuSet.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task E23_And_E44_BothCommitOrders_PreserveSnapshotAndRefundableRemainder()
    {
        // Order 1: E23 commits first -> E44 respects CocKhauTru
        await using (var db1 = await PostgresTestDatabase.CreateAsync())
        {
            var now = new DateTimeOffset(2026, 11, 24, 2, 0, 0, TimeSpan.Zero);
            var (actorId, bookingId, depositId) = await SeedReadyBookingWithDepositAsync(db1, now, tongTamTinh: 200_000m, paidDeposit: 300_000m);
            using var factory = new PostgresWebApplicationFactory(db1.ConnectionString).WithWebHostBuilder(b =>
                b.ConfigureServices(s => s.Replace(ServiceDescriptor.Singleton<TimeProvider>(new MutableClock(now)))));
            using var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Jwt(factory, actorId));

            var e23 = await client.PostAsJsonAsync($"/api/internal/bookings/{bookingId}/invoices", new { requestId = Guid.NewGuid() });
            e23.StatusCode.Should().Be(HttpStatusCode.Created);
            var inv = (await e23.Content.ReadFromJsonAsync<ApiResponse<InvoiceResponseDto>>(JsonOptions))!.Data!;
            inv.CocKhauTru.Should().Be(200_000m);
            inv.ConPhaiTra.Should().Be(0m);
            inv.TrangThai.Should().Be("PAID");

            // E44 > 100k -> 409 AMOUNT_MISMATCH
            var tooMuch = await client.PostAsJsonAsync($"/api/admin/deposits/{depositId}/refunds", new
            {
                requestId = Guid.NewGuid(), soTien = 150_000m, lyDo = "Vượt dư"
            });
            tooMuch.StatusCode.Should().Be(HttpStatusCode.Conflict);

            // E44 100k -> 201
            var ok = await client.PostAsJsonAsync($"/api/admin/deposits/{depositId}/refunds", new
            {
                requestId = Guid.NewGuid(), soTien = 100_000m, lyDo = "Hoàn phần dư"
            });
            ok.StatusCode.Should().Be(HttpStatusCode.Created);
        }

        // Order 2: E44 reserves 100k first -> E23 deducts min(200k, 300k - 100k) = 200k
        await using (var db2 = await PostgresTestDatabase.CreateAsync())
        {
            var now = new DateTimeOffset(2026, 11, 24, 2, 0, 0, TimeSpan.Zero);
            var (actorId, bookingId, depositId) = await SeedReadyBookingWithDepositAsync(db2, now, tongTamTinh: 200_000m, paidDeposit: 300_000m);
            using var factory = new PostgresWebApplicationFactory(db2.ConnectionString).WithWebHostBuilder(b =>
                b.ConfigureServices(s => s.Replace(ServiceDescriptor.Singleton<TimeProvider>(new MutableClock(now)))));
            using var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Jwt(factory, actorId));

            var e44 = await client.PostAsJsonAsync($"/api/admin/deposits/{depositId}/refunds", new
            {
                requestId = Guid.NewGuid(), soTien = 100_000m, lyDo = "Hoàn phần dư trước"
            });
            e44.StatusCode.Should().Be(HttpStatusCode.Created);

            var e23 = await client.PostAsJsonAsync($"/api/internal/bookings/{bookingId}/invoices", new { requestId = Guid.NewGuid() });
            e23.StatusCode.Should().Be(HttpStatusCode.Created);
            var inv = (await e23.Content.ReadFromJsonAsync<ApiResponse<InvoiceResponseDto>>(JsonOptions))!.Data!;
            inv.CocKhauTru.Should().Be(200_000m);
            inv.TrangThai.Should().Be("PAID");
        }
    }

    [Fact]
    public async Task E23_And_E22a_BothCommitOrders_EnforceInvoiceAndFeeInvariants()
    {
        // Order 1: E22a commits first -> E23 includes extra fee
        await using (var db1 = await PostgresTestDatabase.CreateAsync())
        {
            var now = new DateTimeOffset(2026, 11, 24, 2, 0, 0, TimeSpan.Zero);
            var (actorId, bookingId, _) = await SeedReadyBookingWithDepositAsync(db1, now, tongTamTinh: 200_000m, paidDeposit: 0m);
            using var factory = new PostgresWebApplicationFactory(db1.ConnectionString).WithWebHostBuilder(b =>
                b.ConfigureServices(s => s.Replace(ServiceDescriptor.Singleton<TimeProvider>(new MutableClock(now)))));
            using var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Jwt(factory, actorId));

            var e22a = await client.PostAsJsonAsync($"/api/internal/bookings/{bookingId}/fees", new
            {
                requestId = Guid.NewGuid(), tenPhuPhi = "Chải rối", soTien = 50_000m, lyDo = "Lông rối nhiều"
            });
            e22a.StatusCode.Should().Be(HttpStatusCode.Created);

            var e23 = await client.PostAsJsonAsync($"/api/internal/bookings/{bookingId}/invoices", new { requestId = Guid.NewGuid() });
            e23.StatusCode.Should().Be(HttpStatusCode.Created);
            var inv = (await e23.Content.ReadFromJsonAsync<ApiResponse<InvoiceResponseDto>>(JsonOptions))!.Data!;
            inv.TongTien.Should().Be(250_000m);
        }

        // Order 2: E23 commits first -> E22a blocked 409 until E25 revokes invoice
        await using (var db2 = await PostgresTestDatabase.CreateAsync())
        {
            var now = new DateTimeOffset(2026, 11, 24, 2, 0, 0, TimeSpan.Zero);
            var (actorId, bookingId, _) = await SeedReadyBookingWithDepositAsync(db2, now, tongTamTinh: 200_000m, paidDeposit: 0m);
            using var factory = new PostgresWebApplicationFactory(db2.ConnectionString).WithWebHostBuilder(b =>
                b.ConfigureServices(s => s.Replace(ServiceDescriptor.Singleton<TimeProvider>(new MutableClock(now)))));
            using var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Jwt(factory, actorId));

            var e23 = await client.PostAsJsonAsync($"/api/internal/bookings/{bookingId}/invoices", new { requestId = Guid.NewGuid() });
            e23.StatusCode.Should().Be(HttpStatusCode.Created);
            var invId = (await e23.Content.ReadFromJsonAsync<ApiResponse<InvoiceResponseDto>>(JsonOptions))!.Data!.MaHoaDon;

            var e22aBlocked = await client.PostAsJsonAsync($"/api/internal/bookings/{bookingId}/fees", new
            {
                requestId = Guid.NewGuid(), tenPhuPhi = "Chải rối", soTien = 50_000m, lyDo = "Lông rối nhiều"
            });
            e22aBlocked.StatusCode.Should().Be(HttpStatusCode.Conflict);

            var e25 = await client.PostAsJsonAsync($"/api/internal/invoices/{invId}/withdraw", new
            {
                requestId = Guid.NewGuid(), lyDo = "Bổ sung phụ phí"
            });
            e25.StatusCode.Should().Be(HttpStatusCode.OK);

            var e22aOk = await client.PostAsJsonAsync($"/api/internal/bookings/{bookingId}/fees", new
            {
                requestId = Guid.NewGuid(), tenPhuPhi = "Chải rối", soTien = 50_000m, lyDo = "Lông rối nhiều"
            });
            e22aOk.StatusCode.Should().Be(HttpStatusCode.Created);
        }
    }

    private static async Task<(int ActorId, int Booking1Id, int Deposit1Id, int Invoice2Id)> SeedTwoBookingsForBankConflictAsync(
        PostgresTestDatabase database, DateTimeOffset now)
    {
        await using var db = database.CreateContext();
        var perms = new[] { "DEPOSIT_CONFIRM", "INVOICE_CREATE", "INVOICE_COLLECT" };
        var existingPerms = await db.QuyenSet.Select(q => q.MaQuyen).ToHashSetAsync();
        foreach (var p in perms.Where(p => !existingPerms.Contains(p)))
            db.QuyenSet.Add(new Quyen { MaQuyen = p, TenQuyen = p });

        var admin = new NhanVien
        {
            TenDangNhap = "admin_b3", Email = "admin_b3@local", MatKhauHash = "hash",
            TenNhanVien = "Admin B3", VaiTro = Role.ADMIN, IsActive = true, CreatedAt = now, UpdatedAt = now
        };
        db.NhanVienSet.Add(admin);
        await db.SaveChangesAsync();
        foreach (var p in perms)
            db.NhanVienQuyenSet.Add(new NhanVienQuyen { NhanVienId = admin.Id, MaQuyen = p, CapBoiId = admin.Id, CapAt = now });

        var customer = new KhachHang { HoTen = "Khach B3", SoDienThoai = "0909555666", Email = "khachb3@local", CreatedAt = now, UpdatedAt = now };
        db.KhachHangSet.Add(customer);
        var shift = new CaLamViec { TenCa = "Ca Sang", GioBatDau = new TimeOnly(8, 0), GioKetThuc = new TimeOnly(12, 0), SucChuaPet = 10, TranPhut = 240, IsActive = true, CreatedAt = now, UpdatedAt = now };
        db.CaLamViecSet.Add(shift);
        await db.SaveChangesAsync();
        var slot = new KhungGioDatLich { Ngay = DateOnly.FromDateTime(now.UtcDateTime), CaLamViecId = shift.Id, MoNhanKhach = true, TongSlot = 10, TranPhut = 240, SlotDaDat = 2, PhutDaGiu = 60, CreatedAt = now, UpdatedAt = now };
        db.KhungGioDatLichSet.Add(slot);
        await db.SaveChangesAsync();

        var b1 = new DonDatLich
        {
            TrackingCode = "TRK-B3A1", RequestId = Guid.NewGuid(), KhungGioId = slot.Id, KhachHangId = customer.Id,
            TenNguoiDat = customer.HoTen, SoDienThoaiSnapshot = customer.SoDienThoai, EmailSnapshot = customer.Email,
            BatDauDuKien = now.AddHours(2), KetThucDuKien = now.AddHours(3), TrangThai = BookingState.PENDING, TongTamTinh = 1_000_000m,
            CreatedAt = now, UpdatedAt = now
        };
        var b2 = new DonDatLich
        {
            TrackingCode = "TRK-B3A2", RequestId = Guid.NewGuid(), KhungGioId = slot.Id, KhachHangId = customer.Id,
            TenNguoiDat = customer.HoTen, SoDienThoaiSnapshot = customer.SoDienThoai, EmailSnapshot = customer.Email,
            BatDauDuKien = now, KetThucDuKien = now.AddHours(1), TrangThai = BookingState.IN_PROGRESS, TongTamTinh = 400_000m,
            CreatedAt = now, UpdatedAt = now
        };
        db.DonDatLichSet.AddRange(b1, b2);
        await db.SaveChangesAsync();

        var dep1 = new TienCoc { DonDatLichId = b1.Id, CoSoTinhSnapshot = 1_000_000m, TyLe = 0.30m, SoTienYeuCau = 300_000m, HetHanAt = now.AddMinutes(30), TrangThaiYeuCau = DepositRequestState.CHO_THU, CreatedAt = now, UpdatedAt = now };
        var inv2 = new HoaDon { MaHoaDon = "HD-B3-002", DonDatLichId = b2.Id, TrangThai = InvoiceState.UNPAID, TongTien = 400_000m, CocKhauTru = 0m, ConPhaiTra = 400_000m, TaoBoiId = admin.Id, CreatedAt = now, UpdatedAt = now };
        db.TienCocSet.Add(dep1);
        db.HoaDonSet.Add(inv2);
        await db.SaveChangesAsync();

        return (admin.Id, b1.Id, dep1.Id, inv2.Id);
    }

    private static async Task<(int ActorId, int BookingId, int DepositId)> SeedReadyBookingWithDepositAsync(
        PostgresTestDatabase database, DateTimeOffset now, decimal tongTamTinh, decimal paidDeposit)
    {
        await using var db = database.CreateContext();
        var perms = new[] { "DEPOSIT_REFUND", "INVOICE_CREATE", "INVOICE_REVOKE", "EXTRA_FEE_MANAGE" };
        var existingPerms = await db.QuyenSet.Select(q => q.MaQuyen).ToHashSetAsync();
        foreach (var p in perms.Where(p => !existingPerms.Contains(p)))
            db.QuyenSet.Add(new Quyen { MaQuyen = p, TenQuyen = p });

        var admin = new NhanVien
        {
            TenDangNhap = "admin_b3_race", Email = "admin_b3_race@local", MatKhauHash = "hash",
            TenNhanVien = "Admin B3 Race", VaiTro = Role.ADMIN, IsActive = true, CreatedAt = now, UpdatedAt = now
        };
        db.NhanVienSet.Add(admin);
        await db.SaveChangesAsync();
        foreach (var p in perms)
            db.NhanVienQuyenSet.Add(new NhanVienQuyen { NhanVienId = admin.Id, MaQuyen = p, CapBoiId = admin.Id, CapAt = now });

        var customer = new KhachHang { HoTen = "Khach B3 Race", SoDienThoai = "0909777888", Email = "khachb3r@local", CreatedAt = now, UpdatedAt = now };
        db.KhachHangSet.Add(customer);
        var shift = new CaLamViec { TenCa = "Ca Sang", GioBatDau = new TimeOnly(8, 0), GioKetThuc = new TimeOnly(12, 0), SucChuaPet = 10, TranPhut = 240, IsActive = true, CreatedAt = now, UpdatedAt = now };
        db.CaLamViecSet.Add(shift);
        var service = new DichVu { TenDichVu = "Tắm sấy", LoaiDichVu = "SPA", ThoiLuongPhut = 60, IsActive = true, CreatedAt = now, UpdatedAt = now };
        db.DichVuSet.Add(service);
        await db.SaveChangesAsync();

        var slot = new KhungGioDatLich { Ngay = DateOnly.FromDateTime(now.UtcDateTime), CaLamViecId = shift.Id, MoNhanKhach = true, TongSlot = 10, TranPhut = 240, SlotDaDat = 1, PhutDaGiu = 60, CreatedAt = now, UpdatedAt = now };
        db.KhungGioDatLichSet.Add(slot);
        var pet = new ThuCung { TenThuCung = "Milo", LoaiPet = PetType.CHO, CanNang = 10m, KhachHangId = customer.Id, CreatedAt = now, UpdatedAt = now };
        db.ThuCungSet.Add(pet);
        await db.SaveChangesAsync();

        var booking = new DonDatLich
        {
            TrackingCode = "TRK-B3RC", RequestId = Guid.NewGuid(), KhungGioId = slot.Id, KhachHangId = customer.Id,
            TenNguoiDat = customer.HoTen, SoDienThoaiSnapshot = customer.SoDienThoai, EmailSnapshot = customer.Email,
            BatDauDuKien = now, KetThucDuKien = now.AddHours(1), TrangThai = BookingState.IN_PROGRESS, TongTamTinh = tongTamTinh,
            CreatedAt = now, UpdatedAt = now
        };
        db.DonDatLichSet.Add(booking);
        await db.SaveChangesAsync();

        var cp = new ChiTietDon
        {
            DonDatLichId = booking.Id, ThuCungId = pet.Id, TenPetSnapshot = pet.TenThuCung, CanNangKhaiBao = 10m,
            CanNangChot = 10m, SizeThucTe = SizeBand.M, SizeChot = SizeBand.M,
            TrangThaiChamSoc = PetCareState.READY, CheckInAt = now.AddMinutes(-30), ReadyAt = now.AddMinutes(-5),
            CreatedAt = now, UpdatedAt = now
        };
        db.ChiTietDonSet.Add(cp);
        await db.SaveChangesAsync();

        db.DichVuTrongDonSet.Add(new DichVuTrongDon
        {
            RequestId = Guid.NewGuid(), ChiTietDonId = cp.Id, DichVuId = service.Id, KhungGioId = slot.Id,
            TenSnapshot = service.TenDichVu, ThoiLuongSnapshot = 60, BangGiaSizeSnapshot = "{\"M\":200000}",
            SizeChot = SizeBand.M, GiaChot = tongTamTinh, TrangThai = OrderServiceState.HOAN_TAT,
            CreatedAt = now, UpdatedAt = now
        });

        var depositId = 0;
        if (paidDeposit > 0m)
        {
            var dep = new TienCoc { DonDatLichId = booking.Id, CoSoTinhSnapshot = 1_000_000m, TyLe = 0.30m, SoTienYeuCau = paidDeposit, HetHanAt = now.AddMinutes(30), TrangThaiYeuCau = DepositRequestState.DA_DAP_UNG, CreatedAt = now, UpdatedAt = now };
            db.TienCocSet.Add(dep);
            await db.SaveChangesAsync();
            depositId = dep.Id;
            db.GiaoDichThuSet.Add(new GiaoDichThu
            {
                RequestId = Guid.NewGuid(), TienCocId = dep.Id, SoTien = paidDeposit,
                PhuongThuc = PaymentMethod.CASH, GiaoDichAt = now, XacNhanAt = now,
                XacNhanBoiId = admin.Id, CreatedAt = now, UpdatedAt = now
            });
        }
        await db.SaveChangesAsync();

        return (admin.Id, booking.Id, depositId);
    }

    [Fact]
    public async Task CreateInvoice_AfterEarlyReady_ExcludesCancelledLinesMatchesTongTamTinh_AndLeavesExcessForManualRefund()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var now = new DateTimeOffset(2026, 11, 24, 2, 0, 0, TimeSpan.Zero); // 09:00+07:00
        int ktvId, adminId, petId, bookingId, depositId, doneLineId, dropLineId;

        await using (var db = database.CreateContext())
        {
            var perms = new[] { "PHOTO_UPLOAD", "CARE_UPDATE", "CHECKIN_PERFORM", "BOOKING_APPROVE", "INVOICE_CREATE", "DEPOSIT_REFUND" };
            var existingPerms = await db.QuyenSet.Select(q => q.MaQuyen).ToHashSetAsync();
            foreach (var p in perms.Where(p => !existingPerms.Contains(p)))
                db.QuyenSet.Add(new Quyen { MaQuyen = p, TenQuyen = p });

            var ktv = new NhanVien { TenDangNhap = "ktv_er", Email = "ktv_er@local", MatKhauHash = "hash", TenNhanVien = "KTV ER", VaiTro = Role.STAFF, IsActive = true, CreatedAt = now, UpdatedAt = now };
            var admin = new NhanVien { TenDangNhap = "adm_er", Email = "adm_er@local", MatKhauHash = "hash", TenNhanVien = "Admin ER", VaiTro = Role.ADMIN, IsActive = true, CreatedAt = now, UpdatedAt = now };
            db.NhanVienSet.AddRange(ktv, admin);
            await db.SaveChangesAsync();
            ktvId = ktv.Id; adminId = admin.Id;

            db.NhanVienQuyenSet.Add(new NhanVienQuyen { NhanVienId = ktvId, MaQuyen = "PHOTO_UPLOAD", CapBoiId = adminId, CapAt = now });
            db.NhanVienQuyenSet.Add(new NhanVienQuyen { NhanVienId = ktvId, MaQuyen = "CARE_UPDATE", CapBoiId = adminId, CapAt = now });
            foreach (var p in perms)
                db.NhanVienQuyenSet.Add(new NhanVienQuyen { NhanVienId = adminId, MaQuyen = p, CapBoiId = adminId, CapAt = now });

            var customer = new KhachHang { HoTen = "Khach ER", SoDienThoai = "0909444333", Email = "khacher@local", CreatedAt = now, UpdatedAt = now };
            db.KhachHangSet.Add(customer);
            var shift = new CaLamViec { TenCa = "Ca Sang", GioBatDau = new TimeOnly(8, 0), GioKetThuc = new TimeOnly(12, 0), SucChuaPet = 10, TranPhut = 240, IsActive = true, CreatedAt = now, UpdatedAt = now };
            db.CaLamViecSet.Add(shift);
            var room = new LoaiPhong { TenPhong = "Standard", GiaMoiDem = 300_000m, SoLuongPhong = 3, IsActive = true, CreatedAt = now, UpdatedAt = now };
            db.LoaiPhongSet.Add(room);
            var svc = new DichVu { TenDichVu = "Tắm buổi", LoaiDichVu = "SPA", ThoiLuongPhut = 60, IsActive = true, CreatedAt = now, UpdatedAt = now };
            db.DichVuSet.Add(svc);
            await db.SaveChangesAsync();

            var vnDate = DateOnly.FromDateTime(now.ToOffset(TimeSpan.FromHours(7)).DateTime);
            var dot = new DotDangKyCa { TuNgay = vnDate, DenNgay = vnDate.AddDays(2), MoAt = now.AddDays(-1), DongAt = now.AddDays(1), TaoBoiId = adminId, CreatedAt = now, UpdatedAt = now };
            db.DotDangKyCaSet.Add(dot);
            await db.SaveChangesAsync();
            db.DangKyCaSet.Add(new DangKyCa { NhanVienId = ktvId, CaLamViecId = shift.Id, DotId = dot.Id, Ngay = vnDate, TrangThai = ShiftRegistrationState.APPROVED, CreatedAt = now, UpdatedAt = now });
            var slot1 = new KhungGioDatLich { Ngay = vnDate, CaLamViecId = shift.Id, MoNhanKhach = true, TongSlot = 10, TranPhut = 240, SlotDaDat = 1, PhutDaGiu = 60, CreatedAt = now, UpdatedAt = now };
            var slot2 = new KhungGioDatLich { Ngay = vnDate.AddDays(1), CaLamViecId = shift.Id, MoNhanKhach = true, TongSlot = 10, TranPhut = 240, SlotDaDat = 1, PhutDaGiu = 60, CreatedAt = now, UpdatedAt = now };
            db.KhungGioDatLichSet.AddRange(slot1, slot2);
            var pet = new ThuCung { TenThuCung = "Bong", LoaiPet = PetType.CHO, CanNang = 10m, KhachHangId = customer.Id, CreatedAt = now, UpdatedAt = now };
            db.ThuCungSet.Add(pet);
            await db.SaveChangesAsync();

            var booking = new DonDatLich
            {
                TrackingCode = "TRK-ER01", RequestId = Guid.NewGuid(), KhungGioId = slot1.Id, KhachHangId = customer.Id,
                TenNguoiDat = customer.HoTen, SoDienThoaiSnapshot = customer.SoDienThoai, EmailSnapshot = customer.Email,
                BatDauDuKien = now, KetThucDuKien = now.AddDays(1).AddHours(2),
                TrangThai = BookingState.IN_PROGRESS, TongTamTinh = 700_000m, CreatedAt = now, UpdatedAt = now
            };
            db.DonDatLichSet.Add(booking);
            await db.SaveChangesAsync();
            bookingId = booking.Id;

            var cp = new ChiTietDon
            {
                DonDatLichId = bookingId, ThuCungId = pet.Id, TenPetSnapshot = pet.TenThuCung, CanNangKhaiBao = 10m,
                CanNangChot = 10m, SizeThucTe = SizeBand.M, SizeChot = SizeBand.M,
                LoaiPhongId = room.Id, GiaPhongCamKet = 300_000m, GiaPhongChot = 300_000m, SoDemChot = 1,
                NhanVienId = ktvId, TrangThaiChamSoc = PetCareState.IN_PROGRESS, CheckInAt = now.AddMinutes(-30),
                CreatedAt = now, UpdatedAt = now
            };
            db.ChiTietDonSet.Add(cp);
            await db.SaveChangesAsync();
            petId = cp.Id;

            var l1 = new DichVuTrongDon { RequestId = Guid.NewGuid(), ChiTietDonId = petId, DichVuId = svc.Id, KhungGioId = slot1.Id, TenSnapshot = "Tắm buổi 1", ThoiLuongSnapshot = 60, BangGiaSizeSnapshot = "{\"M\":200000}", SizeChot = SizeBand.M, GiaChot = 200_000m, TrangThai = OrderServiceState.CHO_THUC_HIEN, CreatedAt = now, UpdatedAt = now };
            var l2 = new DichVuTrongDon { RequestId = Guid.NewGuid(), ChiTietDonId = petId, DichVuId = svc.Id, KhungGioId = slot2.Id, TenSnapshot = "Tắm buổi 2", ThoiLuongSnapshot = 60, BangGiaSizeSnapshot = "{\"M\":200000}", SizeChot = SizeBand.M, GiaChot = 200_000m, TrangThai = OrderServiceState.CHO_THUC_HIEN, CreatedAt = now, UpdatedAt = now };
            db.DichVuTrongDonSet.AddRange(l1, l2);

            // Deposit = 600k (> remaining 500k after dropping 200k!)
            var dep = new TienCoc { DonDatLichId = bookingId, CoSoTinhSnapshot = 700_000m, TyLe = 0.30m, SoTienYeuCau = 600_000m, HetHanAt = now.AddMinutes(30), TrangThaiYeuCau = DepositRequestState.DA_DAP_UNG, CreatedAt = now, UpdatedAt = now };
            db.TienCocSet.Add(dep);
            await db.SaveChangesAsync();
            depositId = dep.Id;
            doneLineId = l1.Id; dropLineId = l2.Id;
            db.GiaoDichThuSet.Add(new GiaoDichThu { RequestId = Guid.NewGuid(), TienCocId = depositId, SoTien = 600_000m, PhuongThuc = PaymentMethod.CASH, GiaoDichAt = now, XacNhanAt = now, XacNhanBoiId = adminId, CreatedAt = now, UpdatedAt = now });
            await db.SaveChangesAsync();
        }

        using var factory = new PostgresWebApplicationFactory(database.ConnectionString).WithWebHostBuilder(b =>
            b.ConfigureServices(s =>
            {
                s.Replace(ServiceDescriptor.Singleton<TimeProvider>(new MutableClock(now)));
                s.Replace(ServiceDescriptor.Singleton<IFileStorageService>(new FakeFileStorage()));
            }));
        using var ktvClient = factory.CreateClient();
        ktvClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Jwt(factory, ktvId));

        // 1. E18 multipart care-log with xacNhanHoanTatSom=true + valid PNG
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");
        using var form = new MultipartFormDataContent();
        var payloadJson = JsonSerializer.Serialize(new { requestId = Guid.NewGuid(), ghiChu = "Hoàn tất sớm", xacNhanHoanTatSom = true, maDichVuDaLam = new[] { doneLineId } });
        form.Add(new StringContent(payloadJson, System.Text.Encoding.UTF8, "application/json"), "payload");
        var fileContent = new ByteArrayContent(png);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(fileContent, "anh", "early.png");

        var e18 = await ktvClient.PostAsync($"/api/internal/booking-pets/{petId}/care-logs", form);
        e18.StatusCode.Should().Be(HttpStatusCode.Created);
        using var e18Json = JsonDocument.Parse(await e18.Content.ReadAsStringAsync());
        var logId = e18Json.RootElement.GetProperty("data").GetProperty("maNhatKy").GetInt32();

        // 2. early-ready dropping l2 (200k) -> TongTamTinh = 500k (room 300k + l1 200k)
        using var adminClient = factory.CreateClient();
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Jwt(factory, adminId));
        var er = await adminClient.PostAsJsonAsync($"/api/internal/booking-pets/{petId}/early-ready", new
        {
            requestId = Guid.NewGuid(), lyDo = "Khách đón sớm", maNhatKy = logId, maDichVuBo = new[] { dropLineId }
        });
        er.StatusCode.Should().Be(HttpStatusCode.OK);

        // 3. E23 invoice excludes HUY line, TongTien == 500k, auto-PAID with CocKhauTru == 500k, excess 100k NOT auto-refunded
        var e23 = await adminClient.PostAsJsonAsync($"/api/internal/bookings/{bookingId}/invoices", new { requestId = Guid.NewGuid() });
        e23.StatusCode.Should().Be(HttpStatusCode.Created);
        var inv = (await e23.Content.ReadFromJsonAsync<ApiResponse<InvoiceResponseDto>>(JsonOptions))!.Data!;
        inv.TongTien.Should().Be(500_000m);
        inv.CocKhauTru.Should().Be(500_000m);
        inv.ConPhaiTra.Should().Be(0m);
        inv.TrangThai.Should().Be("PAID");
        inv.DongTien.Should().NotContain(l => l.MaDichVuTrongDon == dropLineId);

        await using (var checkDb = database.CreateContext())
        {
            (await checkDb.HoanCocSet.CountAsync(r => r.TienCocId == depositId)).Should().Be(0);
        }

        // Excess 100k can be manually refunded via E44
        var e44 = await adminClient.PostAsJsonAsync($"/api/admin/deposits/{depositId}/refunds", new
        {
            requestId = Guid.NewGuid(), soTien = 100_000m, lyDo = "Hoàn phần dư sau đón sớm"
        });
        e44.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task E42_TwoSimultaneousLateReceipts_CreateSeparateRefundsAndConserveMoney()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var now = new DateTimeOffset(2026, 11, 24, 2, 0, 0, TimeSpan.Zero);
        var (staff, bookingId, depositId) = await SeedPaidDepositBookingAsync(database, now);
        await using (var db = database.CreateContext())
        {
            var booking = await db.DonDatLichSet.SingleAsync();
            booking.TrangThai = BookingState.CANCELLED;
            booking.LoaiHuy = CancellationType.NO_SHOW;
            booking.LyDoHuy = "Khách không đến";
            booking.HuyAt = now;
            await db.SaveChangesAsync();
        }
        using var factory = CreateFactory(database, now);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Jwt(factory, staff.Id));

        Task<HttpResponseMessage> LateReceipt(decimal soTien, CancellationToken ct) =>
            client.PostAsJsonAsync($"/api/internal/deposits/{depositId}/receipts",
                new { requestId = Guid.NewGuid(), soTien, phuongThuc = "CASH", giaoDichAt = now }, ct);
        var statuses = await RaceOnBookingLockAsync(database, bookingId,
            ct => LateReceipt(100_000m, ct), ct => LateReceipt(155_000m, ct));

        statuses.Should().Equal(HttpStatusCode.Created, HttpStatusCode.Created);
        await using var verify = database.CreateContext();
        (await verify.GiaoDichThuSet.SumAsync(x => x.SoTien)).Should().Be(555_000m);
        var orders = await verify.HoanCocSet.ToListAsync();
        orders.Should().OnlyContain(r => r.TrangThai == RefundState.CHO_HOAN);
        orders.Select(r => r.SoTien).Should().BeEquivalentTo([100_000m, 155_000m], "phần giữ lại 300.000đ không được hoàn");
    }

    [Fact]
    public async Task E26_And_E42_SimultaneousSameBankReference_OnlyOneCommits()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var now = new DateTimeOffset(2026, 11, 24, 2, 0, 0, TimeSpan.Zero);
        var (actorId, booking1Id, deposit1Id, invoice2Id) = await SeedTwoBookingsForBankConflictAsync(database, now);
        var barrier = new BankReferenceReadBarrier();
        using var factory = CreateFactory(database, now).WithWebHostBuilder(b =>
            b.ConfigureServices(s => s.AddDbContext<PetSpaDbContext>(o => o.AddInterceptors(barrier))));
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Jwt(factory, actorId));

        var e42Task = client.PostAsJsonAsync($"/api/internal/deposits/{deposit1Id}/receipts", new
        {
            requestId = Guid.NewGuid(), soTien = 300_000m, phuongThuc = "BANK_TRANSFER", giaoDichAt = now,
            nganHang = "vcb", maGiaoDich = "race-01"
        });
        var e26Task = client.PostAsJsonAsync($"/api/internal/invoices/{invoice2Id}/checkout", new
        {
            requestId = Guid.NewGuid(), phuongThuc = "BANK_TRANSFER", soTienThucNhan = 400_000m, soTienDaTraLai = 0m,
            nganHang = "VCB", thamChieu = "RACE-01"
        });
        using var e42 = await e42Task;
        using var e26 = await e26Task;

        barrier.Arrivals.Should().Be(2, "cả hai phải cùng qua bước kiểm tra trùng trước khi ghi");
        var depositWon = e42.StatusCode == HttpStatusCode.Created;
        var loser = depositWon ? e26 : e42;
        (depositWon ? HttpStatusCode.Created : HttpStatusCode.OK).Should().Be(depositWon ? e42.StatusCode : e26.StatusCode);
        loser.StatusCode.Should().Be(HttpStatusCode.Conflict);
        using var error = JsonDocument.Parse(await loser.Content.ReadAsStringAsync());
        error.RootElement.GetProperty("errorCode").GetString().Should().Be("INVALID_TRANSITION");

        await using var verify = database.CreateContext();
        var receipt = await verify.GiaoDichThuSet.SingleAsync();
        (receipt.TienCocId == deposit1Id).Should().Be(depositWon);
        (await verify.HoaDonSet.SingleAsync(h => h.Id == invoice2Id)).TrangThai
            .Should().Be(depositWon ? InvoiceState.UNPAID : InvoiceState.PAID);
        (await verify.TienCocSet.SingleAsync(d => d.Id == deposit1Id)).TrangThaiYeuCau
            .Should().Be(depositWon ? DepositRequestState.DA_DAP_UNG : DepositRequestState.CHO_THU);
        (await verify.DonDatLichSet.SingleAsync(b => b.Id == booking1Id)).TrangThai
            .Should().Be(BookingState.PENDING, "thu đủ cọc không tự duyệt đơn (E11)");
        (await verify.AuditLogSet.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task E47_TwoSimultaneousAfterEarlyHandover_KeepsLastPetInClinic()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var now = new DateTimeOffset(2026, 11, 24, 2, 0, 0, TimeSpan.Zero);
        var (adminId, pet1Id, pet2Id) = await SeedTwoCheckedInPetsAsync(database, now);
        int bookingId, pet3Id;
        await using (var db = database.CreateContext())
        {
            var pet2 = await db.ChiTietDonSet.Include(p => p.ThuCung).SingleAsync(p => p.Id == pet2Id);
            bookingId = pet2.DonDatLichId;
            var animal = new ThuCung { TenThuCung = "Pet3", LoaiPet = PetType.CHO, CanNang = 10m, KhachHangId = pet2.ThuCung.KhachHangId, CreatedAt = now, UpdatedAt = now };
            db.ThuCungSet.Add(animal);
            await db.SaveChangesAsync();
            var pet3 = new ChiTietDon
            {
                DonDatLichId = bookingId, ThuCungId = animal.Id, TenPetSnapshot = "Pet3", CanNangKhaiBao = 10m,
                TrangThaiChamSoc = PetCareState.IN_PROGRESS, CheckInAt = now.AddMinutes(-30), CreatedAt = now, UpdatedAt = now
            };
            db.ChiTietDonSet.Add(pet3);
            await db.SaveChangesAsync();
            pet3Id = pet3.Id;
        }
        using var factory = CreateFactory(database, now);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Jwt(factory, adminId));
        (await client.PostAsJsonAsync($"/api/admin/booking-pets/{pet1Id}/early-handover",
            new { requestId = Guid.NewGuid(), lyDo = "Khách đón bé 1 trước" })).StatusCode.Should().Be(HttpStatusCode.OK);

        Task<HttpResponseMessage> Cancel(int petId, CancellationToken ct) =>
            client.PostAsJsonAsync($"/api/admin/booking-pets/{petId}/cancel",
                new { requestId = Guid.NewGuid(), lyDo = "Hủy riêng", soDemDaO = 0, maThanhPhanDaLam = Array.Empty<int>() }, ct);
        var statuses = await RaceOnBookingLockAsync(database, bookingId, ct => Cancel(pet2Id, ct), ct => Cancel(pet3Id, ct));

        statuses.Should().BeEquivalentTo([HttpStatusCode.OK, HttpStatusCode.Conflict]);
        await using var verify = database.CreateContext();
        (await verify.ChiTietDonSet.CountAsync(p => p.TrangThaiChamSoc == PetCareState.IN_PROGRESS)).Should().Be(1);
        (await verify.ChiTietDonSet.CountAsync(p => p.TrangThaiChamSoc == PetCareState.CANCELLED)).Should().Be(1);
    }

    [Fact]
    public async Task E25_And_E26_Simultaneous_OnlyOneCommits()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var now = new DateTimeOffset(2026, 11, 24, 2, 0, 0, TimeSpan.Zero);
        var (actorId, _, _, invoiceId) = await SeedTwoBookingsForBankConflictAsync(database, now);
        int bookingId;
        await using (var db = database.CreateContext())
        {
            bookingId = (await db.HoaDonSet.SingleAsync(h => h.Id == invoiceId)).DonDatLichId;
            if (!await db.QuyenSet.AnyAsync(q => q.MaQuyen == "INVOICE_REVOKE"))
                db.QuyenSet.Add(new Quyen { MaQuyen = "INVOICE_REVOKE", TenQuyen = "INVOICE_REVOKE" });
            db.NhanVienQuyenSet.Add(new NhanVienQuyen { NhanVienId = actorId, MaQuyen = "INVOICE_REVOKE", CapBoiId = actorId, CapAt = now });
            await db.SaveChangesAsync();
        }
        using var factory = CreateFactory(database, now);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Jwt(factory, actorId));

        var statuses = await RaceOnBookingLockAsync(database, bookingId,
            ct => client.PostAsJsonAsync($"/api/internal/invoices/{invoiceId}/withdraw",
                new { requestId = Guid.NewGuid(), lyDo = "Lập lại hóa đơn" }, ct),
            ct => client.PostAsJsonAsync($"/api/internal/invoices/{invoiceId}/checkout",
                new { requestId = Guid.NewGuid(), phuongThuc = "CASH", soTienThucNhan = 400_000m, soTienDaTraLai = 0m }, ct));

        statuses.Should().BeEquivalentTo([HttpStatusCode.OK, HttpStatusCode.Conflict]);
        var withdrawn = statuses[0] == HttpStatusCode.OK;
        await using var verify = database.CreateContext();
        (await verify.HoaDonSet.SingleAsync(h => h.Id == invoiceId)).TrangThai
            .Should().Be(withdrawn ? InvoiceState.REVOKED : InvoiceState.PAID);
        (await verify.GiaoDichThuSet.CountAsync()).Should().Be(withdrawn ? 0 : 1);
    }

    private static WebApplicationFactory<Program> CreateFactory(PostgresTestDatabase database, DateTimeOffset now) =>
        new PostgresWebApplicationFactory(database.ConnectionString).WithWebHostBuilder(b =>
            b.ConfigureServices(s => s.Replace(ServiceDescriptor.Singleton<TimeProvider>(new MutableClock(now)))));

    // Holds the booking row until every request is queued on it, so they really overlap.
    private static async Task<HttpStatusCode[]> RaceOnBookingLockAsync(
        PostgresTestDatabase database, int bookingId, params Func<CancellationToken, Task<HttpResponseMessage>>[] sends)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await using var blocker = new NpgsqlConnection(database.ConnectionString);
        await blocker.OpenAsync(timeout.Token);
        await using var transaction = await blocker.BeginTransactionAsync(timeout.Token);
        await using var hold = new NpgsqlCommand("SELECT id FROM don_dat_lich WHERE id = $1 FOR UPDATE", blocker, transaction);
        hold.Parameters.AddWithValue(bookingId);
        await hold.ExecuteScalarAsync(timeout.Token);

        var requests = sends.Select(send => send(timeout.Token)).ToArray();
        try
        {
            await CareTestSupport.WaitForLockWaitersAsync(
                database.ConnectionString, "%don_dat_lich%FOR UPDATE%", sends.Length, timeout.Token);
        }
        finally
        {
            await transaction.CommitAsync();
        }
        var responses = await Task.WhenAll(requests);
        return responses.Select(r => { using (r) return r.StatusCode; }).ToArray();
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

    private sealed class BankReferenceReadBarrier : DbCommandInterceptor
    {
        private readonly TaskCompletionSource _bothRead = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _arrivals;
        public int Arrivals => _arrivals;
        public override async ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command,
            CommandExecutedEventData eventData, DbDataReader result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("SELECT EXISTS", StringComparison.Ordinal)
                && command.CommandText.Contains("giao_dich_thu", StringComparison.Ordinal)
                && command.CommandText.Contains("ma_giao_dich", StringComparison.Ordinal))
            {
                if (Interlocked.Increment(ref _arrivals) == 2) _bothRead.TrySetResult();
                await _bothRead.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
            }
            return result;
        }
    }

    private sealed class MutableClock(DateTimeOffset initial) : TimeProvider
    {
        private DateTimeOffset _now = initial;
        public override DateTimeOffset GetUtcNow() => _now;
    }

    private sealed class FakeFileStorage : IFileStorageService
    {
        private int _count;
        public Task<string> UploadPhotoAsync(byte[] content, CancellationToken cancellationToken = default) =>
            Task.FromResult($"care-logs/test-{Interlocked.Increment(ref _count)}.png");
        public Task DeleteAsync(string objectPath, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<Uri> CreateReadUrlAsync(string objectPath, CancellationToken cancellationToken = default) =>
            Task.FromResult(new Uri($"https://storage.local/{objectPath}"));
    }
}
