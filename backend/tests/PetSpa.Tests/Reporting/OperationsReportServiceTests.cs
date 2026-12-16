using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using PetSpa.Api.Data;
using PetSpa.Api.Services.Care;
using PetSpa.Api.Services.Reporting;
using PetSpa.Core.DTOs.Reporting;
using PetSpa.Core.Entities.Billing;
using PetSpa.Core.Entities.Booking;
using PetSpa.Core.Entities.Identity;
using PetSpa.Core.Entities.Scheduling;
using PetSpa.Core.Enums;
using PetSpa.Tests.Infrastructure;
using Xunit;

namespace PetSpa.Tests.Reporting;

public class OperationsReportServiceTests
{
    private static readonly DateOnly Day1 = new(2026, 11, 20); // Friday (thu = 5)
    private static readonly DateOnly Day2 = new(2026, 11, 21); // Saturday (thu = 6)
    private static readonly DateTimeOffset ShiftEnd = new(2026, 11, 20, 5, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task E71_ChecksPermissionBeforeValidation()
    {
        using var factory = AuthApplicationFactory.Create(Seed);
        using var scope = factory.Services.CreateScope();
        var service = CreateService(scope.ServiceProvider);

        var staffResult = await service.GetAsync(2, new ReportPeriodQuery(null, null, "nam"), CancellationToken.None);

        staffResult.StatusCode.Should().Be(403);
        staffResult.ErrorCode.Should().Be("FORBIDDEN");
    }

    [Theory]
    [InlineData(null, "2026-11-20", null, "VALIDATION_FAILED", "tuNgay")]
    [InlineData("2026-11-20", null, null, "VALIDATION_FAILED", "denNgay")]
    [InlineData("2026-13-01", "2026-11-20", null, "VALIDATION_FAILED", "tuNgay")]
    [InlineData("2026-11-20", "2026-11-21", "nam", "VALIDATION_FAILED", "nhom")]
    [InlineData("1999-12-31", "2000-01-01", null, "INVALID_DATE_RANGE", "tuNgay")]
    [InlineData("2026-11-22", "2026-11-21", null, "INVALID_DATE_RANGE", "denNgay")]
    [InlineData("2026-07-01", "2026-10-01", "ngay", "INVALID_DATE_RANGE", "denNgay")]
    [InlineData("2025-01-01", "2026-01-02", "tuan", "INVALID_DATE_RANGE", "denNgay")]
    [InlineData("2026-01-01", "2027-01-02", "thang", "INVALID_DATE_RANGE", "denNgay")]
    public async Task E71_ReturnsContractErrorForInvalidQuery(
        string? tuNgay, string? denNgay, string? nhom, string expectedCode, string expectedField)
    {
        using var factory = AuthApplicationFactory.Create(Seed);
        using var scope = factory.Services.CreateScope();
        var service = CreateService(scope.ServiceProvider);

        var result = await service.GetAsync(1, new ReportPeriodQuery(tuNgay, denNgay, nhom), CancellationToken.None);

        result.StatusCode.Should().Be(400);
        result.ErrorCode.Should().Be(expectedCode);
        result.Errors.Should().NotBeNull();
        result.Errors![0].Field.Should().Be(expectedField);
    }

    [Fact]
    public async Task E71_ComputesOperationsOverviewBucketsAndHeatmapAccurately()
    {
        using var factory = AuthApplicationFactory.Create(Seed);
        using var scope = factory.Services.CreateScope();
        var service = CreateService(scope.ServiceProvider);

        var result = await service.GetAsync(1, new ReportPeriodQuery("2026-11-20", "2026-11-21", "ngay"), CancellationToken.None);

        result.StatusCode.Should().Be(200);
        var data = result.Data!;
        var ov = data.TongQuan;

        // bookingMoi: CreatedAt in VN dates [2026-11-20, 2026-11-21]
        // Booking 1..6 created on 2026-11-20 (VN), Booking 7 created on 2026-11-21 (VN),
        // Booking 8 created on 2026-11-22 00:00 VN (excluded from bookingMoi),
        // Booking 9 created on 2026-11-18 (previous period, excluded).
        // Public (TaoBoiId == null): 1, 2, 3, 7 => 4; Counter (TaoBoiId != null): 4, 5, 6 => 3.
        ov.BookingMoi.Public.Should().Be(4);
        ov.BookingMoi.Quay.Should().Be(3);
        ov.BookingMoi.Tong.Should().Be(7);

        ov.SoBooking.Should().Be(7);
        ov.TheoTrangThai.Pending.Should().Be(0);
        ov.TheoTrangThai.Confirmed.Should().Be(1);
        ov.TheoTrangThai.InProgress.Should().Be(0);
        ov.TheoTrangThai.Completed.Should().Be(1);
        ov.TheoTrangThai.Cancelled.Should().Be(5);

        ov.HuyTheoLoai.CustomerCancelled.Should().Be(1);
        ov.HuyTheoLoai.StaffRejected.Should().Be(1);
        ov.HuyTheoLoai.NoShow.Should().Be(1);
        ov.HuyTheoLoai.StaffCancelled.Should().Be(1);
        ov.HuyTheoLoai.Khac.Should().Be(1);
        (ov.HuyTheoLoai.CustomerCancelled + ov.HuyTheoLoai.StaffRejected +
         ov.HuyTheoLoai.NoShow + ov.HuyTheoLoai.StaffCancelled + ov.HuyTheoLoai.Khac)
            .Should().Be(ov.TheoTrangThai.Cancelled);

        // mauSo = 7 - 1 (STAFF_REJECTED) = 6
        ov.TyLeNoShow.Should().Be(0.1667m);
        ov.TyLeHuy.Should().Be(0.3333m);

        // lapDaySlot: (3+2)/(4+6) = 0.5, (120+180)/(240+360) = 0.5
        ov.LapDaySlot.TheoSlot.Should().Be(0.5m);
        ov.LapDaySlot.TheoPhut.Should().Be(0.5m);

        // soPet: 1 Spa, 2 Hotel (pet 2 has no service; pet 5 has a room but only a HUY service),
        // 1 Combo (pet 3 has 1 HUY service ignored), 0 Khac (pet 4 is CANCELLED)
        ov.SoPet.Spa.Should().Be(1);
        ov.SoPet.Hotel.Should().Be(2);
        ov.SoPet.Combo.Should().Be(1);
        ov.SoPet.Khac.Should().Be(0);

        // Previous period: 2026-11-18..2026-11-19 has 2 bookings by KhungGio.Ngay (Booking 8 & 9), 1 by CreatedAt (Booking 9)
        ov.SoSanhKyTruoc.SoBooking.GiaTriKyTruoc.Should().Be(2m);
        ov.SoSanhKyTruoc.SoBooking.PhanTramThayDoi.Should().Be(2.5m);
        ov.SoSanhKyTruoc.SoBooking.KyTruocTuNgay.Should().Be(new DateOnly(2026, 11, 18));
        ov.SoSanhKyTruoc.SoBooking.KyTruocDenNgay.Should().Be(new DateOnly(2026, 11, 19));
        ov.SoSanhKyTruoc.BookingMoi.GiaTriKyTruoc.Should().Be(1m);
        ov.SoSanhKyTruoc.TyLeNoShow.GiaTriKyTruoc.Should().Be(0m);
        ov.SoSanhKyTruoc.TyLeNoShow.PhanTramThayDoi.Should().BeNull();

        // chuoi: 2 daily buckets
        data.Chuoi.Should().HaveCount(2);
        data.Chuoi[0].KyTuNgay.Should().Be(Day1);
        data.Chuoi[0].KyDenNgay.Should().Be(Day1);
        data.Chuoi[1].KyTuNgay.Should().Be(Day2);
        data.Chuoi[1].KyDenNgay.Should().Be(Day2);

        // Day 1 (Fri 20/11): bookings 1..6 by appointment date; all created on 20/11 VN.
        // mauSo = 6 - 1 (STAFF_REJECTED) = 5 => tyLeNoShow = 1/5; soHuy = CUSTOMER_CANCELLED + STAFF_CANCELLED = 2.
        var d1 = data.Chuoi[0];
        d1.BookingMoi.Should().Be(new OperationsNewBookings(3, 3, 6));
        d1.SoBooking.Should().Be(6);
        d1.SoNoShow.Should().Be(1);
        d1.SoHuy.Should().Be(2);
        d1.TyLeNoShow.Should().Be(0.2m);
        d1.LapDaySlot.TheoSlot.Should().Be(0.75m);
        d1.LapDaySlot.TheoPhut.Should().Be(0.5m);
        d1.SoPet.Should().Be(new OperationsPetBreakdown(Spa: 1, Hotel: 1, Combo: 0, Khac: 0));

        // Day 2 (Sat 21/11): booking 7 only (public, COMPLETED) with Combo pet and HUY-only Hotel pet.
        var d2 = data.Chuoi[1];
        d2.BookingMoi.Should().Be(new OperationsNewBookings(1, 0, 1));
        d2.SoBooking.Should().Be(1);
        d2.SoNoShow.Should().Be(0);
        d2.SoHuy.Should().Be(0);
        d2.TyLeNoShow.Should().Be(0m);
        d2.LapDaySlot.TheoSlot.Should().Be(0.3333m);
        d2.LapDaySlot.TheoPhut.Should().Be(0.5m);
        d2.SoPet.Should().Be(new OperationsPetBreakdown(Spa: 0, Hotel: 1, Combo: 1, Khac: 0));

        // heatmap: 7 days * 2 active shifts = 14 cells; inactive shift 3 excluded
        data.Heatmap.Should().HaveCount(14);
        data.Heatmap.Should().NotContain(c => c.MaCa == 3);
        data.Heatmap.Single(c => c.Thu == 5 && c.MaCa == 1).SoPet.Should().Be(2); // Spa + Hotel on Fri Ca 1
        data.Heatmap.Single(c => c.Thu == 6 && c.MaCa == 2).SoPet.Should().Be(2); // Combo + HUY-only Hotel on Sat Ca 2
        data.Heatmap.Single(c => c.Thu == 1 && c.MaCa == 1).SoPet.Should().Be(0);
    }

    [Fact]
    public async Task E71_ReturnsNullRatesAndZeroHeatmapForEmptyPeriod()
    {
        using var factory = AuthApplicationFactory.Create(Seed);
        using var scope = factory.Services.CreateScope();
        var service = CreateService(scope.ServiceProvider);

        var result = await service.GetAsync(1, new ReportPeriodQuery("2030-01-01", "2030-01-01", "ngay"), CancellationToken.None);

        result.StatusCode.Should().Be(200);
        var ov = result.Data!.TongQuan;
        ov.SoBooking.Should().Be(0);
        ov.BookingMoi.Tong.Should().Be(0);
        ov.TyLeNoShow.Should().BeNull();
        ov.TyLeHuy.Should().BeNull();
        ov.LapDaySlot.TheoSlot.Should().BeNull();
        ov.LapDaySlot.TheoPhut.Should().BeNull();
        result.Data.Heatmap.Should().HaveCount(14);
        result.Data.Heatmap.Should().OnlyContain(c => c.SoPet == 0);
        ov.SoSanhKyTruoc.SoBooking.KyChuaKetThuc.Should().BeTrue();
    }

    [Fact]
    public async Task E71_WeeklyGroupingClipsFirstAndLastBucketAndBucketsSumToOverview()
    {
        // 2026-11-18 is a Wednesday; weeks run Monday..Sunday, so the buckets are
        // Wed 18..Sun 22 (clipped at the start) and Mon 23..Wed 25 (clipped at denNgay).
        using var factory = AuthApplicationFactory.Create(db =>
        {
            Seed(db);
            db.KhungGioDatLichSet.Add(new KhungGioDatLich
            {
                Id = 4, Ngay = new DateOnly(2026, 11, 23), CaLamViecId = 1,
                TongSlot = 5, SlotDaDat = 1, TranPhut = 300, PhutDaGiu = 150, MoNhanKhach = true
            });
            db.DonDatLichSet.Add(Booking(
                10, 4, BookingState.CONFIRMED, null, null, new DateTimeOffset(2026, 11, 23, 5, 0, 0, TimeSpan.Zero)));
            db.SaveChanges();
        });
        using var scope = factory.Services.CreateScope();
        var service = CreateService(scope.ServiceProvider);

        var result = await service.GetAsync(1, new ReportPeriodQuery("2026-11-18", "2026-11-25", "tuan"), CancellationToken.None);

        result.StatusCode.Should().Be(200);
        var data = result.Data!;
        data.Chuoi.Should().HaveCount(2);

        data.Chuoi[0].KyTuNgay.Should().Be(new DateOnly(2026, 11, 18));
        data.Chuoi[0].KyDenNgay.Should().Be(new DateOnly(2026, 11, 22));
        data.Chuoi[1].KyTuNgay.Should().Be(new DateOnly(2026, 11, 23));
        data.Chuoi[1].KyDenNgay.Should().Be(new DateOnly(2026, 11, 25));

        // Week 1: bookings 1..9 (KG1 x6, KG2 x1, KG3 x2 => 9). Created in range: 1..9 (booking 8 is 22/11 00:00 VN).
        // Public = 1,2,3,7,8,9 = 6; counter = 4,5,6 = 3. Slots 6/14 and 360/840.
        var w1 = data.Chuoi[0];
        w1.SoBooking.Should().Be(9);
        w1.BookingMoi.Should().Be(new OperationsNewBookings(6, 3, 9));
        w1.SoNoShow.Should().Be(1);
        w1.SoHuy.Should().Be(2);
        w1.LapDaySlot.TheoSlot.Should().Be(0.4286m);
        w1.LapDaySlot.TheoPhut.Should().Be(0.4286m);

        var w2 = data.Chuoi[1];
        w2.SoBooking.Should().Be(1);
        w2.BookingMoi.Should().Be(new OperationsNewBookings(1, 0, 1));
        w2.LapDaySlot.TheoSlot.Should().Be(0.2m);
        w2.LapDaySlot.TheoPhut.Should().Be(0.5m);

        data.TongQuan.SoBooking.Should().Be(10);
        data.Chuoi.Sum(b => b.SoBooking).Should().Be(data.TongQuan.SoBooking);
        data.Chuoi.Sum(b => b.BookingMoi.Tong).Should().Be(data.TongQuan.BookingMoi.Tong);
    }

    [Theory]
    [InlineData("2026-07-01", "2026-09-30", "ngay", 92)]   // 92 days, nhom=ngay is the upper bound
    [InlineData("2026-01-01", "2027-01-01", "tuan", 53)]   // 366 days: Thu 1/1 start + 52 Mondays (5/1..28/12)
    [InlineData("2026-01-01", "2027-01-01", "thang", 13)]  // 366 days: Jan 2026 .. Jan 2027
    [InlineData("2026-07-01", "2026-10-01", "tuan", 14)]   // 93 days is allowed for tuan (only ngay is capped at 92)
    [InlineData("2026-11-20", "2026-11-20", "ngay", 1)]    // tuNgay = denNgay
    [InlineData("2026-11-20", "2026-11-20", "tuan", 1)]
    [InlineData("2026-11-20", "2026-11-20", "thang", 1)]
    public async Task E71_AcceptsRangeBoundariesFromAc71(string tuNgay, string denNgay, string nhom, int expectedBuckets)
    {
        using var factory = AuthApplicationFactory.Create(Seed);
        using var scope = factory.Services.CreateScope();
        var service = CreateService(scope.ServiceProvider);

        var result = await service.GetAsync(1, new ReportPeriodQuery(tuNgay, denNgay, nhom), CancellationToken.None);

        result.StatusCode.Should().Be(200);
        result.Data!.Chuoi.Should().HaveCount(expectedBuckets);
        result.Data.Heatmap.Should().HaveCount(14);
    }

    private static OperationsReportService CreateService(IServiceProvider sp) =>
        new(sp.GetRequiredService<PetSpaDbContext>(), sp.GetRequiredService<CareOperation>());

    private static void Seed(PetSpaDbContext db)
    {
        db.NhanVienSet.AddRange(
            new NhanVien { Id = 1, IsActive = true, VaiTro = Role.ADMIN, TenNhanVien = "Quản trị", TenDangNhap = "admin" },
            new NhanVien { Id = 2, IsActive = true, VaiTro = Role.STAFF, TenNhanVien = "Kỹ thuật viên", TenDangNhap = "staff" });
        db.QuyenSet.Add(new Quyen { MaQuyen = "REPORT_READ", TenQuyen = "REPORT_READ" });
        db.NhanVienQuyenSet.Add(new NhanVienQuyen { NhanVienId = 1, MaQuyen = "REPORT_READ", CapBoiId = 1 });

        db.CaLamViecSet.AddRange(
            new CaLamViec { Id = 1, TenCa = "Ca sáng", GioBatDau = new(8, 0), GioKetThuc = new(12, 0), IsActive = true },
            new CaLamViec { Id = 2, TenCa = "Ca chiều", GioBatDau = new(13, 0), GioKetThuc = new(17, 0), IsActive = true },
            new CaLamViec { Id = 3, TenCa = "Ca tối", GioBatDau = new(18, 0), GioKetThuc = new(21, 0), IsActive = false });

        db.LoaiPhongSet.Add(new LoaiPhong { Id = 1, TenPhong = "Phòng VIP", GiaMoiDem = 300_000m, SoLuongPhong = 5, IsActive = true });
        db.KhachHangSet.Add(new KhachHang { Id = 1, HoTen = "Khách test" });
        db.ThuCungSet.Add(new ThuCung { Id = 1, KhachHangId = 1, TenThuCung = "Mochi" });

        db.KhungGioDatLichSet.AddRange(
            new KhungGioDatLich { Id = 1, Ngay = Day1, CaLamViecId = 1, TongSlot = 4, SlotDaDat = 3, TranPhut = 240, PhutDaGiu = 120, MoNhanKhach = true },
            new KhungGioDatLich { Id = 2, Ngay = Day2, CaLamViecId = 2, TongSlot = 6, SlotDaDat = 2, TranPhut = 360, PhutDaGiu = 180, MoNhanKhach = true },
            new KhungGioDatLich { Id = 3, Ngay = new DateOnly(2026, 11, 18), CaLamViecId = 1, TongSlot = 4, SlotDaDat = 1, TranPhut = 240, PhutDaGiu = 60, MoNhanKhach = true });

        var vnDay1StartUtc = new DateTimeOffset(2026, 11, 19, 17, 0, 0, TimeSpan.Zero); // 2026-11-20 00:00 +07
        var vnDay2MidUtc = new DateTimeOffset(2026, 11, 21, 5, 0, 0, TimeSpan.Zero);    // 2026-11-21 12:00 +07
        var vnDay3StartUtc = new DateTimeOffset(2026, 11, 21, 17, 0, 0, TimeSpan.Zero); // 2026-11-22 00:00 +07
        var vnPrevUtc = new DateTimeOffset(2026, 11, 18, 5, 0, 0, TimeSpan.Zero);

        db.DonDatLichSet.AddRange(
            Booking(1, 1, BookingState.CONFIRMED, null, null, vnDay1StartUtc),
            Booking(2, 1, BookingState.CANCELLED, CancellationType.CUSTOMER_CANCELLED, null, vnDay1StartUtc.AddHours(1)),
            Booking(3, 1, BookingState.CANCELLED, CancellationType.STAFF_REJECTED, null, vnDay1StartUtc.AddHours(2)),
            Booking(4, 1, BookingState.CANCELLED, CancellationType.NO_SHOW, 1, vnDay1StartUtc.AddHours(3)),
            Booking(5, 1, BookingState.CANCELLED, CancellationType.STAFF_CANCELLED, 1, vnDay1StartUtc.AddHours(4)),
            Booking(6, 1, BookingState.CANCELLED, null, 1, vnDay1StartUtc.AddHours(5)),
            Booking(7, 2, BookingState.COMPLETED, null, null, vnDay2MidUtc),
            // Out-of-range CreatedAt (2026-11-22 VN) and out-of-range KhungGio (2026-11-18)
            Booking(8, 3, BookingState.CONFIRMED, null, null, vnDay3StartUtc),
            Booking(9, 3, BookingState.CONFIRMED, null, null, vnPrevUtc));

        db.ChiTietDonSet.AddRange(
            new ChiTietDon { Id = 1, DonDatLichId = 1, ThuCungId = 1, TenPetSnapshot = "SpaPet", TrangThaiChamSoc = PetCareState.WAITING, LoaiPhongId = null },
            new ChiTietDon { Id = 2, DonDatLichId = 1, ThuCungId = 1, TenPetSnapshot = "HotelPet", TrangThaiChamSoc = PetCareState.READY, LoaiPhongId = 1 },
            new ChiTietDon { Id = 3, DonDatLichId = 7, ThuCungId = 1, TenPetSnapshot = "ComboPet", TrangThaiChamSoc = PetCareState.DONE, LoaiPhongId = 1 },
            new ChiTietDon { Id = 4, DonDatLichId = 2, ThuCungId = 1, TenPetSnapshot = "CancelledPet", TrangThaiChamSoc = PetCareState.CANCELLED, LoaiPhongId = null },
            // Has a room but its only service is HUY => hasHotel && !hasSpa => counted as Hotel, not Combo.
            new ChiTietDon { Id = 5, DonDatLichId = 7, ThuCungId = 1, TenPetSnapshot = "HotelHuyOnlyPet", TrangThaiChamSoc = PetCareState.WAITING, LoaiPhongId = 1 });

        db.DichVuTrongDonSet.AddRange(
            new DichVuTrongDon { Id = 1, ChiTietDonId = 1, KhungGioId = 1, TrangThai = OrderServiceState.CHO_THUC_HIEN, ThoiLuongSnapshot = 30 },
            new DichVuTrongDon { Id = 2, ChiTietDonId = 3, KhungGioId = 2, TrangThai = OrderServiceState.HOAN_TAT, ThoiLuongSnapshot = 45 },
            new DichVuTrongDon { Id = 3, ChiTietDonId = 3, KhungGioId = 2, TrangThai = OrderServiceState.HUY, ThoiLuongSnapshot = 60 },
            new DichVuTrongDon { Id = 4, ChiTietDonId = 5, KhungGioId = 2, TrangThai = OrderServiceState.HUY, ThoiLuongSnapshot = 20 });

        db.SaveChanges();
    }

    private static DonDatLich Booking(
        int id, int khungGioId, BookingState state, CancellationType? cancelType, int? taoBoiId, DateTimeOffset createdAt) =>
        new()
        {
            Id = id,
            KhachHangId = 1,
            KhungGioId = khungGioId,
            TrangThai = state,
            LoaiHuy = cancelType,
            TaoBoiId = taoBoiId,
            MocCuoiCa = ShiftEnd,
            CreatedAt = createdAt,
            UpdatedAt = createdAt,
            RequestId = Guid.NewGuid()
        };
}
