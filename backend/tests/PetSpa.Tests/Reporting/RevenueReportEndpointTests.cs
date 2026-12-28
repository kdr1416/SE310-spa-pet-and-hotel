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
using PetSpa.Tests.Care;
using PetSpa.Tests.Infrastructure;
using Xunit;

namespace PetSpa.Tests.Reporting;

public class RevenueReportEndpointTests
{
    private const string Revenue = "/api/admin/reports/revenue";
    private static readonly DateOnly Day = new(2026, 11, 20);

    // 10:00 VN on 2026-11-25: fixed "now" so kyChuaKetThuc never depends on the wall clock.
    private static readonly DateTimeOffset FixedNow = new(2026, 11, 25, 3, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task E72_ClassifiesPaidCustomersAndMatchesRevenueAtVietnameseMidnight()
    {
        using var factory = AuthApplicationFactory.Create(db =>
        {
            SeedBase(db);
            var existing = db.KhachHangSet.Find(1)!;
            existing.SoDienThoai = "0901234567";
            db.KhachHangSet.Add(new KhachHang { Id = 2, HoTen = "Khách mới", SoDienThoai = "+84906123456" });
            var newCustomerBooking = Booking(3);
            newCustomerBooking.KhachHangId = 2;
            db.DonDatLichSet.AddRange(Booking(2), newCustomerBooking);
            var before = new DateTimeOffset(2026, 11, 20, 16, 59, 59, TimeSpan.Zero);
            var start = before.AddSeconds(1);

            db.ChiTietDonSet.Add(new ChiTietDon { Id = 1, DonDatLichId = 2 });
            db.DichVuTrongDonSet.AddRange(
                new DichVuTrongDon { Id = 1, ChiTietDonId = 1, ComboId = 9, TenSnapshot = "Combo tắm" },
                new DichVuTrongDon { Id = 2, ChiTietDonId = 1, DichVuId = 9, TenSnapshot = "Tắm lẻ" },
                new DichVuTrongDon
                {
                    Id = 3, ChiTietDonId = 1, DichVuId = 10, TenSnapshot = "Dịch vụ đã hủy",
                    TrangThai = OrderServiceState.HUY
                });
            db.HoaDonSet.AddRange(Invoice(1, before, 10), Invoice(2, start, 80), Invoice(3, start, 20));
            db.CtHoaDonSet.AddRange(Line(1, 30), Line(2, 30), Line(3, 20));
            db.SaveChanges();
        });
        using var admin = AuthorizedClient(factory, 1);
        const string range = "?tuNgay=2026-11-21&denNgay=2026-11-21";
        using var response = await admin.GetAsync("/api/admin/reports/customers" + range + "&nhom=nam");
        using var revenue = await admin.GetAsync(Revenue + range);
        response.EnsureSuccessStatusCode();
        revenue.EnsureSuccessStatusCode();

        var body = await response.Content.ReadAsStringAsync();
        body.Should().NotContain("\"email\"").And.NotContain("@").And.NotContain("0901234567");
        using var json = JsonDocument.Parse(body);
        AssertNoEmailExposure(json.RootElement);
        using var revenueJson = JsonDocument.Parse(await revenue.Content.ReadAsStringAsync());
        var data = json.RootElement.GetProperty("data");
        data.GetProperty("khachMoi").GetInt32().Should().Be(1);
        data.GetProperty("khachQuayLai").GetInt32().Should().Be(1);
        var customers = data.GetProperty("topKhach").EnumerateArray().ToArray();
        customers.Select(item => item.GetProperty("soDienThoai").GetString()).Should().Equal("090****567", "090****456");
        var revenueTotal = revenueJson.RootElement.GetProperty("data").GetProperty("tongQuan").GetProperty("doanhThu").GetDecimal();
        customers.Sum(item => item.GetProperty("tongTien").GetDecimal()).Should().Be(revenueTotal).And.Be(100);
        var services = data.GetProperty("topDichVu").EnumerateArray().ToArray();
        services.Select(item => item.GetProperty("loai").GetString()).Should().Equal("COMBO", "DICH_VU");
        services.Select(item => item.GetProperty("soLuot").GetInt32()).Should().Equal(1, 1);
        services.Select(item => item.GetProperty("doanhThu").GetDecimal()).Should().Equal(30m, 30m);

        static HoaDon Invoice(int id, DateTimeOffset at, decimal amount) => new()
        {
            Id = id, MaHoaDon = $"HD{id}", DonDatLichId = id, TaoBoiId = 1, TrangThai = InvoiceState.PAID,
            PaidAt = at, TongTien = amount, ConPhaiTra = amount
        };
        static CtHoaDon Line(int serviceId, decimal amount) => new()
        {
            Id = serviceId, HoaDonId = 2, DichVuTrongDonId = serviceId, LoaiKhoan = "SPA", SoLuong = 1, ThanhTien = amount
        };
    }

    [Fact]
    public async Task E72_ChecksPermissionAndUsesTheUngroupedRangeLimit()
    {
        using var factory = AuthApplicationFactory.Create(SeedBase);
        using var guest = factory.CreateClient();
        using var staff = AuthorizedClient(factory, 2);
        using var admin = AuthorizedClient(factory, 1);
        const string path = "/api/admin/reports/customers";
        using var unauthenticated = await guest.GetAsync(path);
        using var forbidden = await staff.GetAsync(path);
        using var missing = await admin.GetAsync(path);
        using var tooLong = await admin.GetAsync(path + "?tuNgay=2026-07-01&denNgay=2026-10-01&nhom=tuan");
        using var empty = await admin.GetAsync(path + "?tuNgay=2026-07-01&denNgay=2026-09-30&nhom=nam");
        unauthenticated.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        missing.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        tooLong.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        empty.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await empty.Content.ReadAsStringAsync());
        var data = json.RootElement.GetProperty("data");
        data.GetProperty("topKhach").GetArrayLength().Should().Be(0);
        data.GetProperty("topDichVu").GetArrayLength().Should().Be(0);
        var ruiRo = data.GetProperty("ruiRo");
        ruiRo.ValueKind.Should().Be(JsonValueKind.Object);
        ruiRo.GetProperty("warning").GetInt32().Should().Be(0);
        ruiRo.GetProperty("blocked").GetInt32().Should().Be(0);
        ruiRo.GetProperty("datNguongDeXuat").GetInt32().Should().Be(0);
    }

    [Theory]
    [InlineData(-89, null, 1)]
    [InlineData(-90, null, 0)]
    [InlineData(-4, 23 * 60 + 59, 1)]
    [InlineData(-4, 24 * 60, 0)]
    [InlineData(-4, 24 * 60 + 1, 0)]
    public async Task E72_ComputesCurrentRiskSnapshotEvenWhenPeriodHasNoInvoices(
        int slotDayOffset, int? minutesBeforeStart, int expectedSuggested)
    {
        using var factory = CreateFactory(db =>
        {
            SeedBase(db);
            db.CauHinhHeThongSet.Add(new CauHinhHeThong
            {
                Khoa = "CUSTOMER_RISK_THRESHOLD",
                GiaTri = "2",
                SuaBoiId = 1,
                PhienBan = 1
            });

            // Same phone 0901111111 with WARNING + BLOCKED => D10 resolves to 1 BLOCKED (and excludes from datNguongDeXuat).
            var cust1 = db.KhachHangSet.Find(1)!;
            cust1.SoDienThoai = "0901111111";
            cust1.MucCanhBao = CustomerRiskLevel.WARNING;
            cust1.CanhBaoAt = FixedNow.AddDays(-2);

            db.KhachHangSet.AddRange(
                new KhachHang
                {
                    Id = 2, HoTen = "Khách 2", SoDienThoai = "0901111111",
                    MucCanhBao = CustomerRiskLevel.BLOCKED, CanhBaoAt = FixedNow.AddDays(-1)
                },
                new KhachHang
                {
                    Id = 3, HoTen = "Khách 3", SoDienThoai = "0902222222",
                    MucCanhBao = CustomerRiskLevel.WARNING, CanhBaoAt = FixedNow.AddDays(-1)
                },
                new KhachHang { Id = 4, HoTen = "Khách 4", SoDienThoai = "0903333333", MucCanhBao = CustomerRiskLevel.NONE },
                new KhachHang { Id = 5, HoTen = "Khách 5", SoDienThoai = "0904444444", MucCanhBao = CustomerRiskLevel.NONE },
                new KhachHang
                {
                    Id = 6, HoTen = "Khách 6", SoDienThoai = "0905555555",
                    MucCanhBao = CustomerRiskLevel.NONE, DeletedAt = FixedNow.AddDays(-1)
                },
                new KhachHang { Id = 7, HoTen = "Khách 7", MucCanhBao = CustomerRiskLevel.WARNING },
                new KhachHang { Id = 8, HoTen = "Khách 8", SoDienThoai = "", MucCanhBao = CustomerRiskLevel.WARNING },
                new KhachHang { Id = 9, HoTen = "Khách 9", SoDienThoai = "  ", MucCanhBao = CustomerRiskLevel.BLOCKED });

            var slot = db.KhungGioDatLichSet.Find(1)!; // 2026-11-20, within 90 days of FixedNow (2026-11-25)
            var start = new DateTimeOffset(2026, 11, 20, 1, 0, 0, TimeSpan.Zero);
            var boundaryStart = FixedNow.AddDays(slotDayOffset).AddHours(-2);
            var boundarySlot = new KhungGioDatLich
            {
                Id = 2, Ngay = DateOnly.FromDateTime(boundaryStart.ToOffset(TimeSpan.FromHours(7)).DateTime), CaLamViecId = 1
            };
            db.KhungGioDatLichSet.Add(boundarySlot);

            db.DonDatLichSet.AddRange(
                // Phone 0901111111 (already flagged) => 2 violations still excluded from datNguongDeXuat
                new DonDatLich { Id = 2, KhachHangId = 1, KhungGioId = slot.Id, TrackingCode = "BK000002", TrangThai = BookingState.CANCELLED, LoaiHuy = CancellationType.NO_SHOW, BatDauDuKien = start, MocCuoiCa = start.AddHours(4), RequestId = Guid.NewGuid() },
                new DonDatLich { Id = 3, KhachHangId = 1, KhungGioId = slot.Id, TrackingCode = "BK000003", TrangThai = BookingState.CANCELLED, LoaiHuy = CancellationType.NO_SHOW, BatDauDuKien = start, MocCuoiCa = start.AddHours(4), RequestId = Guid.NewGuid() },
                // This phone reaches the threshold only if the boundary booking counts.
                new DonDatLich { Id = 4, KhachHangId = 4, KhungGioId = slot.Id, TrackingCode = "BK000004", TrangThai = BookingState.CANCELLED, LoaiHuy = CancellationType.NO_SHOW, BatDauDuKien = start, MocCuoiCa = start.AddHours(4), RequestId = Guid.NewGuid() },
                new DonDatLich
                {
                    Id = 5, KhachHangId = 4, KhungGioId = boundarySlot.Id, TrackingCode = "BK000005",
                    TrangThai = BookingState.CANCELLED,
                    LoaiHuy = minutesBeforeStart.HasValue ? CancellationType.CUSTOMER_CANCELLED : CancellationType.NO_SHOW,
                    HuyAt = minutesBeforeStart is int minutes ? boundaryStart.AddMinutes(-minutes) : null,
                    BatDauDuKien = boundaryStart, MocCuoiCa = boundaryStart.AddHours(4), RequestId = Guid.NewGuid()
                },
                // Phone 0904444444 => 1 NO_SHOW < threshold 2 => not suggested
                new DonDatLich { Id = 6, KhachHangId = 5, KhungGioId = slot.Id, TrackingCode = "BK000006", TrangThai = BookingState.CANCELLED, LoaiHuy = CancellationType.NO_SHOW, BatDauDuKien = start, MocCuoiCa = start.AddHours(4), RequestId = Guid.NewGuid() },
                // Phone 0905555555 (deleted) => excluded
                new DonDatLich { Id = 7, KhachHangId = 6, KhungGioId = slot.Id, TrackingCode = "BK000007", TrangThai = BookingState.CANCELLED, LoaiHuy = CancellationType.NO_SHOW, BatDauDuKien = start, MocCuoiCa = start.AddHours(4), RequestId = Guid.NewGuid() },
                new DonDatLich { Id = 8, KhachHangId = 6, KhungGioId = slot.Id, TrackingCode = "BK000008", TrangThai = BookingState.CANCELLED, LoaiHuy = CancellationType.NO_SHOW, BatDauDuKien = start, MocCuoiCa = start.AddHours(4), RequestId = Guid.NewGuid() });
            db.SaveChanges();
        });

        using var admin = AuthorizedClient(factory, 1);
        // Period with zero invoices (future range) still returns current ruiRo snapshot.
        using var response = await admin.GetAsync("/api/admin/reports/customers?tuNgay=2030-01-01&denNgay=2030-01-05");
        response.EnsureSuccessStatusCode();

        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        var data = json.RootElement.GetProperty("data");
        data.GetProperty("khachMoi").GetInt32().Should().Be(0);
        data.GetProperty("khachQuayLai").GetInt32().Should().Be(0);
        data.GetProperty("topKhach").GetArrayLength().Should().Be(0);
        data.GetProperty("topDichVu").GetArrayLength().Should().Be(0);

        var ruiRo = data.GetProperty("ruiRo");
        ruiRo.GetProperty("warning").GetInt32().Should().Be(3);
        ruiRo.GetProperty("blocked").GetInt32().Should().Be(2);
        ruiRo.GetProperty("datNguongDeXuat").GetInt32().Should().Be(expectedSuggested);
    }

    [Fact]
    public async Task E72_SanitizesAtSymbolsInCustomerAndServiceNames()
    {
        using var factory = CreateFactory(db =>
        {
            SeedBase(db);
            var cust1 = db.KhachHangSet.Find(1)!;
            cust1.HoTen = "Nam (nam@abc.com)";
            cust1.SoDienThoai = "0901234567";

            db.KhachHangSet.Add(new KhachHang { Id = 2, HoTen = "khach@example.com", SoDienThoai = "0907654321" });
            var booking2 = Booking(2);
            booking2.KhachHangId = 2;
            db.DonDatLichSet.Add(booking2);

            db.ChiTietDonSet.Add(new ChiTietDon { Id = 1, DonDatLichId = 1 });
            db.DichVuTrongDonSet.AddRange(
                new DichVuTrongDon { Id = 1, ChiTietDonId = 1, DichVuId = 9, TenSnapshot = "Tắm spa z@test.vn" },
                new DichVuTrongDon { Id = 2, ChiTietDonId = 1, DichVuId = 10, TenSnapshot = "Tắm spa a@test.vn" });

            var paidAt = new DateTimeOffset(2026, 11, 20, 4, 0, 0, TimeSpan.Zero);
            db.HoaDonSet.AddRange(
                new HoaDon { Id = 1, MaHoaDon = "HD1", DonDatLichId = 1, TaoBoiId = 1, TrangThai = InvoiceState.PAID, PaidAt = paidAt, TongTien = 200_000m, ConPhaiTra = 200_000m },
                new HoaDon { Id = 2, MaHoaDon = "HD2", DonDatLichId = 2, TaoBoiId = 1, TrangThai = InvoiceState.PAID, PaidAt = paidAt, TongTien = 200_000m, ConPhaiTra = 200_000m });
            db.CtHoaDonSet.AddRange(
                new CtHoaDon { Id = 1, HoaDonId = 1, DichVuTrongDonId = 1, LoaiKhoan = "SPA", SoLuong = 1, ThanhTien = 100_000m },
                new CtHoaDon { Id = 2, HoaDonId = 1, DichVuTrongDonId = 2, LoaiKhoan = "SPA", SoLuong = 1, ThanhTien = 100_000m });
            db.SaveChanges();
        });

        using var admin = AuthorizedClient(factory, 1);
        using var response = await admin.GetAsync("/api/admin/reports/customers?tuNgay=2026-11-20&denNgay=2026-11-20");
        response.EnsureSuccessStatusCode();

        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        AssertNoEmailExposure(json.RootElement);
        var data = json.RootElement.GetProperty("data");
        var topCustomers = data.GetProperty("topKhach").EnumerateArray().ToArray();
        topCustomers.Select(customer => customer.GetProperty("maKhachHang").GetInt32()).Should().Equal(1, 2);
        topCustomers[0].GetProperty("hoTen").GetString().Should().Be("Nam ([đã ẩn])");
        topCustomers[1].GetProperty("hoTen").GetString().Should().Be("[đã ẩn]");

        var topServices = data.GetProperty("topDichVu").EnumerateArray().ToArray();
        topServices.Select(service => service.GetProperty("ma").GetInt32()).Should().Equal(10, 9);
        topServices.Select(service => service.GetProperty("ten").GetString()).Should().Equal("Tắm spa [đã ẩn]", "Tắm spa [đã ẩn]");
    }

    [Fact]
    public async Task E72_MaskingAfterRanking_PreservesTopTenAndTieBreak()
    {
        using var factory = CreateFactory(db =>
        {
            SeedBase(db);
            for (var id = 1; id <= 11; id++)
            {
                if (id > 1)
                {
                    db.KhachHangSet.Add(new KhachHang { Id = id, HoTen = $"Customer {id}@example.com" });
                    var booking = Booking(id);
                    booking.KhachHangId = id;
                    db.DonDatLichSet.Add(booking);
                }
                else db.KhachHangSet.Find(1)!.HoTen = "Customer 1@example.com";
                db.ChiTietDonSet.Add(new ChiTietDon { Id = id, DonDatLichId = id });
                db.DichVuTrongDonSet.Add(new DichVuTrongDon
                {
                    Id = id, ChiTietDonId = id, DichVuId = id,
                    TenSnapshot = $"Spa {(char)('l' - id)}@example.com"
                });
                db.HoaDonSet.Add(new HoaDon
                {
                    Id = id, MaHoaDon = $"MASK{id}", DonDatLichId = id, TaoBoiId = 1,
                    TrangThai = InvoiceState.PAID, PaidAt = new DateTimeOffset(2026, 11, 20, 4, 0, 0, TimeSpan.Zero),
                    TongTien = 10m, ConPhaiTra = 10m
                });
                db.CtHoaDonSet.Add(new CtHoaDon
                {
                    Id = id, HoaDonId = id, DichVuTrongDonId = id, LoaiKhoan = "SPA", SoLuong = 1, ThanhTien = 10m
                });
            }
            db.SaveChanges();
        });
        using var admin = AuthorizedClient(factory, 1);
        using var response = await admin.GetAsync("/api/admin/reports/customers?tuNgay=2026-11-20&denNgay=2026-11-20");
        response.EnsureSuccessStatusCode();
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        AssertNoEmailExposure(json.RootElement);
        var data = json.RootElement.GetProperty("data");
        data.GetProperty("topKhach").EnumerateArray().Select(x => x.GetProperty("maKhachHang").GetInt32())
            .Should().Equal(Enumerable.Range(1, 10));
        var services = data.GetProperty("topDichVu").EnumerateArray().ToArray();
        services.Select(x => x.GetProperty("ma").GetInt32()).Should().Equal(Enumerable.Range(2, 10).Reverse());
        services.Select(x => x.GetProperty("ten").GetString()).Should().OnlyContain(x => x == "Spa [đã ẩn]");
    }

    private static void AssertNoEmailExposure(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    property.Name.Should().NotContain("@");
                    string.Equals(property.Name, "email", StringComparison.OrdinalIgnoreCase).Should().BeFalse();
                    AssertNoEmailExposure(property.Value);
                }
                break;
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                    AssertNoEmailExposure(item);
                break;
            case JsonValueKind.String:
                element.GetString().Should().NotContain("@");
                break;
        }
    }

    [Fact]
    public async Task E70_ChecksAuthenticationAndPermissionBeforeDateValidation()
    {
        using var factory = AuthApplicationFactory.Create(SeedBase);
        using var guest = factory.CreateClient();
        using var staff = AuthorizedClient(factory, 2);

        using var guestResponse = await guest.GetAsync(Revenue);
        using var staffResponse = await staff.GetAsync(Revenue);

        guestResponse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        staffResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await AssertErrorAsync(guestResponse, "UNAUTHENTICATED");
        await AssertErrorAsync(staffResponse, "FORBIDDEN");
    }

    [Theory]
    [InlineData("?denNgay=2026-11-20", "VALIDATION_FAILED", "tuNgay")]
    [InlineData("?tuNgay=2026-11-20", "VALIDATION_FAILED", "denNgay")]
    [InlineData("?tuNgay=2026-13-01&denNgay=2026-11-20", "VALIDATION_FAILED", "tuNgay")]
    [InlineData("?tuNgay=2026-11-20&denNgay=2026-11-25&nhom=nam", "VALIDATION_FAILED", "nhom")]
    [InlineData("?tuNgay=2026-11-22&denNgay=2026-11-21", "INVALID_DATE_RANGE", "denNgay")]
    [InlineData("?tuNgay=1999-12-31&denNgay=2000-01-01", "INVALID_DATE_RANGE", "tuNgay")]
    [InlineData("?tuNgay=2026-07-01&denNgay=2026-10-01", "INVALID_DATE_RANGE", "denNgay")]
    [InlineData("?tuNgay=2024-01-01&denNgay=2025-01-01&nhom=tuan", "INVALID_DATE_RANGE", "denNgay")]
    [InlineData("?tuNgay=2024-01-01&denNgay=2025-01-01&nhom=thang", "INVALID_DATE_RANGE", "denNgay")]
    public async Task E70_ReturnsContractErrorForInvalidQuery(string query, string code, string field)
    {
        using var factory = AuthApplicationFactory.Create(SeedBase);
        using var admin = AuthorizedClient(factory, 1);
        using var response = await admin.GetAsync(Revenue + query);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        await AssertErrorAsync(response, code, field);
    }

    [Theory]
    [InlineData("2026-07-01", "2026-09-30", "ngay")]
    [InlineData("2026-07-01", "2026-10-01", "tuan")]
    [InlineData("2024-01-01", "2024-12-31", "tuan")]
    [InlineData("2024-01-01", "2024-12-31", "thang")]
    [InlineData("2030-01-01", "2030-01-01", "ngay")]
    [InlineData("2099-01-01", "2099-01-05", "ngay")]
    public async Task E70_AcceptsValidRangesAndFutureEmptyPeriods(string from, string to, string nhom)
    {
        using var factory = AuthApplicationFactory.Create(SeedBase);
        using var admin = AuthorizedClient(factory, 1);
        using var response = await admin.GetAsync(Revenue + $"?tuNgay={from}&denNgay={to}&nhom={nhom}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        var tongQuan = json.RootElement.GetProperty("data").GetProperty("tongQuan");
        tongQuan.GetProperty("doanhThu").GetDecimal().Should().Be(0m);
        tongQuan.GetProperty("soHoaDon").GetInt32().Should().Be(0);
        tongQuan.GetProperty("giaTriTrungBinh").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task E70_ComputesAc72RevenueCashflowRefundsAndDebtSnapshot()
    {
        using var factory = CreateFactory(SeedAc72Fixture);
        using var admin = AuthorizedClient(factory, 1);
        using var response = await admin.GetAsync(Revenue + "?tuNgay=2026-11-20&denNgay=2026-11-21&nhom=ngay");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        var tongQuan = json.RootElement.GetProperty("data").GetProperty("tongQuan");

        // A (100000 + 200000 + 50000 = 350000) + B' (150000) + D (0) = 500000; B (REVOKED) excluded
        tongQuan.GetProperty("doanhThu").GetDecimal().Should().Be(500_000m);
        var byType = tongQuan.GetProperty("doanhThuTheoLoai");
        byType.GetProperty("spa").GetDecimal().Should().Be(250_000m);
        byType.GetProperty("hotel").GetDecimal().Should().Be(200_000m);
        byType.GetProperty("phuPhi").GetDecimal().Should().Be(50_000m);

        tongQuan.GetProperty("thuCoc").GetDecimal().Should().Be(120_000m);
        tongQuan.GetProperty("thuHoaDon").GetDecimal().Should().Be(230_000m);
        tongQuan.GetProperty("thucThu").GetDecimal().Should().Be(350_000m);
        tongQuan.GetProperty("hoanCoc").GetDecimal().Should().Be(40_000m);

        // congNo is snapshot of all UNPAID invoices (C = 90000)
        var congNo = tongQuan.GetProperty("congNo");
        congNo.GetProperty("tong").GetDecimal().Should().Be(90_000m);
        congNo.GetProperty("soHoaDon").GetInt32().Should().Be(1);

        tongQuan.GetProperty("soHoaDon").GetInt32().Should().Be(3);
        tongQuan.GetProperty("giaTriTrungBinh").GetDecimal().Should().Be(166_667m);
    }

    [Fact]
    public async Task E70_GroupsByVietnameseDateAndClipsWeekBucketsFromWednesday()
    {
        using var factory = CreateFactory(SeedTimezoneInvoice);

        using var admin = AuthorizedClient(factory, 1);
        // 2026-11-18 is Wednesday; 2026-11-27 is Friday
        using var response = await admin.GetAsync(Revenue + "?tuNgay=2026-11-18&denNgay=2026-11-27&nhom=tuan");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        var buckets = json.RootElement.GetProperty("data").GetProperty("chuoi").EnumerateArray().ToArray();

        buckets.Should().HaveCount(2);
        buckets[0].GetProperty("kyTuNgay").GetString().Should().Be("2026-11-18");
        buckets[0].GetProperty("kyDenNgay").GetString().Should().Be("2026-11-22");
        buckets[0].GetProperty("doanhThu").GetDecimal().Should().Be(100_000m);
        buckets[0].GetProperty("soHoaDon").GetInt32().Should().Be(1);
        buckets[0].GetProperty("giaTriTrungBinh").GetDecimal().Should().Be(100_000m);

        buckets[1].GetProperty("kyTuNgay").GetString().Should().Be("2026-11-23");
        buckets[1].GetProperty("kyDenNgay").GetString().Should().Be("2026-11-27");
        buckets[1].GetProperty("doanhThu").GetDecimal().Should().Be(0m);
        buckets[1].GetProperty("soHoaDon").GetInt32().Should().Be(0);
        buckets[1].GetProperty("giaTriTrungBinh").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public void Ac72Fixture_RespectsPostgresInvoiceAndDepositConstraints()
    {
        using var factory = CreateFactory(SeedAc72Fixture);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();

        // ix_hoa_don_don_dat_lich_id: unique DonDatLichId WHERE trang_thai <> 'REVOKED'
        db.HoaDonSet.Where(invoice => invoice.TrangThai != InvoiceState.REVOKED)
            .Select(invoice => invoice.DonDatLichId).ToList()
            .Should().OnlyHaveUniqueItems();
        // ix_hoa_don_thay_the_hoa_don_id: unique when not null
        db.HoaDonSet.Where(invoice => invoice.ThayTheHoaDonId != null)
            .Select(invoice => invoice.ThayTheHoaDonId).ToList().Should().OnlyHaveUniqueItems();
        // ix_tien_coc_don_dat_lich_id: unique (1-1 with the booking)
        db.TienCocSet.Select(deposit => deposit.DonDatLichId).ToList().Should().OnlyHaveUniqueItems();
        // ix_don_dat_lich_tracking_code: unique
        db.DonDatLichSet.Select(booking => booking.TrackingCode).ToList().Should().OnlyHaveUniqueItems();

        // ck_hoa_don_tong_tien: tong_tien >= coc_khau_tru AND con_phai_tra = tong_tien - coc_khau_tru
        foreach (var invoice in db.HoaDonSet.ToList())
        {
            invoice.TongTien.Should().BeGreaterThanOrEqualTo(invoice.CocKhauTru, invoice.MaHoaDon);
            invoice.ConPhaiTra.Should().Be(invoice.TongTien - invoice.CocKhauTru, invoice.MaHoaDon);
        }
    }

    [Fact]
    public async Task E70_AssignsInvoicePaidAt1730UtcToNextVietnameseDay()
    {
        using var factory = CreateFactory(SeedTimezoneInvoice);
        using var admin = AuthorizedClient(factory, 1);
        using var response = await admin.GetAsync(Revenue + "?tuNgay=2026-11-20&denNgay=2026-11-21&nhom=ngay");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        var data = json.RootElement.GetProperty("data");
        var buckets = data.GetProperty("chuoi").EnumerateArray().ToArray();

        // 2026-11-20 17:30 UTC is 2026-11-21 00:30 VN: UTC bucketing would put it on the 20th.
        buckets.Should().HaveCount(2);
        buckets[0].GetProperty("kyTuNgay").GetString().Should().Be("2026-11-20");
        buckets[0].GetProperty("doanhThu").GetDecimal().Should().Be(0m);
        buckets[0].GetProperty("soHoaDon").GetInt32().Should().Be(0);
        buckets[0].GetProperty("giaTriTrungBinh").ValueKind.Should().Be(JsonValueKind.Null);
        buckets[1].GetProperty("kyTuNgay").GetString().Should().Be("2026-11-21");
        buckets[1].GetProperty("doanhThu").GetDecimal().Should().Be(100_000m);
        buckets[1].GetProperty("soHoaDon").GetInt32().Should().Be(1);
        data.GetProperty("tongQuan").GetProperty("doanhThu").GetDecimal().Should().Be(100_000m);
    }

    [Fact]
    public async Task E70_UsesVietnameseDateOfInjectedClockForUnfinishedPeriodFlag()
    {
        // 2026-11-24 17:30 UTC is already 2026-11-25 00:30 in Vietnam.
        using var factory = CreateFactory(SeedBase, new DateTimeOffset(2026, 11, 24, 17, 30, 0, TimeSpan.Zero));
        using var admin = AuthorizedClient(factory, 1);

        (await UnfinishedFlagAsync(admin, "2026-11-24")).Should().BeFalse();
        (await UnfinishedFlagAsync(admin, "2026-11-25")).Should().BeTrue();

        static async Task<bool> UnfinishedFlagAsync(HttpClient client, string day)
        {
            using var response = await client.GetAsync(Revenue + $"?tuNgay={day}&denNgay={day}");
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
            return json.RootElement.GetProperty("data").GetProperty("tongQuan")
                .GetProperty("soSanhKyTruoc").GetProperty("doanhThu").GetProperty("kyChuaKetThuc").GetBoolean();
        }
    }

    [Fact]
    public async Task E70_ComputesPreviousPeriodComparisonAndUnfinishedPeriodFlag()
    {
        using var factory = CreateFactory(db =>
        {
            SeedBase(db);
            db.DonDatLichSet.Add(Booking(2));
            // Previous period: 2026-11-18..2026-11-19 (2 days) -> 200,000
            db.HoaDonSet.Add(new HoaDon
            {
                Id = 20,
                MaHoaDon = "HD-PREV",
                DonDatLichId = 1,
                TaoBoiId = 1,
                TrangThai = InvoiceState.PAID,
                TongTien = 200_000m,
                PaidAt = new DateTimeOffset(2026, 11, 18, 3, 0, 0, TimeSpan.Zero),
                CtHoaDonHoaDonItems =
                [
                    new CtHoaDon { Id = 201, LoaiKhoan = "SPA", TenKhoanMuc = "Tắm", SoLuong = 1, DonGiaSnapshot = 200_000m, ThanhTien = 200_000m }
                ]
            });
            // Current period: 2026-11-20..2026-11-21 (2 days) -> 250,000 (+25% = 0.25)
            db.HoaDonSet.Add(new HoaDon
            {
                Id = 21,
                MaHoaDon = "HD-CURR",
                DonDatLichId = 2,
                TaoBoiId = 1,
                TrangThai = InvoiceState.PAID,
                TongTien = 250_000m,
                PaidAt = new DateTimeOffset(2026, 11, 20, 3, 0, 0, TimeSpan.Zero),
                CtHoaDonHoaDonItems =
                [
                    new CtHoaDon { Id = 202, LoaiKhoan = "SPA", TenKhoanMuc = "Tắm", SoLuong = 1, DonGiaSnapshot = 250_000m, ThanhTien = 250_000m }
                ]
            });
            db.SaveChanges();
        });

        using var admin = AuthorizedClient(factory, 1);
        using var pastResp = await admin.GetAsync(Revenue + "?tuNgay=2026-11-20&denNgay=2026-11-21&nhom=ngay");
        pastResp.StatusCode.Should().Be(HttpStatusCode.OK);
        using var pastJson = await JsonDocument.ParseAsync(await pastResp.Content.ReadAsStreamAsync());
        var cmp = pastJson.RootElement.GetProperty("data").GetProperty("tongQuan")
            .GetProperty("soSanhKyTruoc").GetProperty("doanhThu");
        cmp.GetProperty("giaTriKyTruoc").GetDecimal().Should().Be(200_000m);
        cmp.GetProperty("phanTramThayDoi").GetDecimal().Should().Be(0.25m);
        cmp.GetProperty("kyTruocTuNgay").GetString().Should().Be("2026-11-18");
        cmp.GetProperty("kyTruocDenNgay").GetString().Should().Be("2026-11-19");
        cmp.GetProperty("kyChuaKetThuc").GetBoolean().Should().BeFalse();

        // FixedNow is 2026-11-25 in Vietnam, so a period ending that day is still open.
        using var openResp = await admin.GetAsync(Revenue + "?tuNgay=2026-11-25&denNgay=2026-11-25");
        openResp.StatusCode.Should().Be(HttpStatusCode.OK);
        using var openJson = await JsonDocument.ParseAsync(await openResp.Content.ReadAsStreamAsync());
        var openCmp = openJson.RootElement.GetProperty("data").GetProperty("tongQuan")
            .GetProperty("soSanhKyTruoc").GetProperty("doanhThu");
        openCmp.GetProperty("kyChuaKetThuc").GetBoolean().Should().BeTrue();
        openCmp.GetProperty("phanTramThayDoi").ValueKind.Should().Be(JsonValueKind.Null);
    }

    private static WebApplicationFactory<Program> CreateFactory(Action<PetSpaDbContext> seed, DateTimeOffset? now = null) =>
        CareTestSupport.Create(seed, clock: new CareTestSupport.Clock(now ?? FixedNow));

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

    private static void SeedBase(PetSpaDbContext db)
    {
        db.NhanVienSet.AddRange(
            new NhanVien { Id = 1, IsActive = true, VaiTro = Role.ADMIN, TenNhanVien = "Quản trị", TenDangNhap = "admin" },
            new NhanVien { Id = 2, IsActive = true, VaiTro = Role.STAFF, TenNhanVien = "Kỹ thuật viên", TenDangNhap = "staff" });
        db.QuyenSet.Add(new Quyen { MaQuyen = "REPORT_READ", TenQuyen = "REPORT_READ" });
        db.NhanVienQuyenSet.Add(new NhanVienQuyen { NhanVienId = 1, MaQuyen = "REPORT_READ", CapBoiId = 1 });

        db.CaLamViecSet.Add(new CaLamViec { Id = 1, TenCa = "Ca sáng", GioBatDau = new(8, 0), GioKetThuc = new(12, 0) });
        db.KhachHangSet.Add(new KhachHang { Id = 1, HoTen = "Khách test" });
        db.KhungGioDatLichSet.Add(new KhungGioDatLich { Id = 1, Ngay = Day, CaLamViecId = 1 });
        db.DonDatLichSet.Add(Booking(1));
        db.SaveChanges();
    }

    // ix_hoa_don_don_dat_lich_id allows one non-REVOKED invoice per booking and
    // ix_don_dat_lich_tracking_code is unique, so every booking gets its own code.
    private static DonDatLich Booking(int id) => new()
    {
        Id = id,
        KhachHangId = 1,
        KhungGioId = 1,
        TrackingCode = $"BK{id:D6}",
        MocCuoiCa = new DateTimeOffset(2026, 11, 20, 5, 0, 0, TimeSpan.Zero),
        RequestId = Guid.NewGuid()
    };

    // 2026-11-20 17:30 UTC == 2026-11-21 00:30 VN (Saturday)
    private static void SeedTimezoneInvoice(PetSpaDbContext db)
    {
        SeedBase(db);
        db.HoaDonSet.Add(new HoaDon
        {
            Id = 10,
            MaHoaDon = "HD-TZ",
            DonDatLichId = 1,
            TaoBoiId = 1,
            TrangThai = InvoiceState.PAID,
            TongTien = 100_000m,
            PaidAt = new DateTimeOffset(2026, 11, 20, 17, 30, 0, TimeSpan.Zero),
            CtHoaDonHoaDonItems =
            [
                new CtHoaDon { Id = 101, LoaiKhoan = "SPA", TenKhoanMuc = "Tắm", SoLuong = 1, DonGiaSnapshot = 100_000m, ThanhTien = 100_000m }
            ]
        });
        db.SaveChanges();
    }

    private static void SeedAc72Fixture(PetSpaDbContext db)
    {
        SeedBase(db);
        var paidDay1 = new DateTimeOffset(2026, 11, 20, 4, 0, 0, TimeSpan.Zero); // 11:00 VN
        var paidDay2 = new DateTimeOffset(2026, 11, 21, 4, 0, 0, TimeSpan.Zero); // 11:00 VN

        // Invoice A: PAID with SPA + HOTEL + PHU_PHI
        db.HoaDonSet.Add(new HoaDon
        {
            Id = 1, MaHoaDon = "HD-A", DonDatLichId = 1, TaoBoiId = 1,
            TrangThai = InvoiceState.PAID, TongTien = 350_000m, ConPhaiTra = 350_000m, PaidAt = paidDay1,
            CtHoaDonHoaDonItems =
            [
                new CtHoaDon { Id = 1, LoaiKhoan = "SPA", TenKhoanMuc = "Tắm", SoLuong = 1, DonGiaSnapshot = 100_000m, ThanhTien = 100_000m },
                new CtHoaDon { Id = 2, LoaiKhoan = "HOTEL", TenKhoanMuc = "Phòng", SoLuong = 1, DonGiaSnapshot = 200_000m, ThanhTien = 200_000m },
                new CtHoaDon { Id = 3, LoaiKhoan = "PHU_PHI", TenKhoanMuc = "Gỡ rối", SoLuong = 1, DonGiaSnapshot = 50_000m, ThanhTien = 50_000m }
            ]
        });

        // Invoice B: REVOKED (excluded)
        db.HoaDonSet.Add(new HoaDon
        {
            Id = 2, MaHoaDon = "HD-B", DonDatLichId = 3, TaoBoiId = 1,
            TrangThai = InvoiceState.REVOKED, TongTien = 999_000m, ConPhaiTra = 999_000m,
            CtHoaDonHoaDonItems =
            [
                new CtHoaDon { Id = 4, LoaiKhoan = "SPA", TenKhoanMuc = "Tắm", SoLuong = 1, DonGiaSnapshot = 999_000m, ThanhTien = 999_000m }
            ]
        });

        // Invoice B': replacement PAID
        db.HoaDonSet.Add(new HoaDon
        {
            Id = 3, MaHoaDon = "HD-B2", DonDatLichId = 3, TaoBoiId = 1, ThayTheHoaDonId = 2,
            TrangThai = InvoiceState.PAID, TongTien = 150_000m, ConPhaiTra = 150_000m, PaidAt = paidDay2,
            CtHoaDonHoaDonItems =
            [
                new CtHoaDon { Id = 5, LoaiKhoan = "SPA", TenKhoanMuc = "Cắt tỉa", SoLuong = 1, DonGiaSnapshot = 150_000m, ThanhTien = 150_000m }
            ]
        });

        // Invoice C: UNPAID (counted in congNo snapshot, even outside date range)
        db.HoaDonSet.Add(new HoaDon
        {
            Id = 4, MaHoaDon = "HD-C", DonDatLichId = 4, TaoBoiId = 1,
            TrangThai = InvoiceState.UNPAID, TongTien = 120_000m, CocKhauTru = 30_000m, ConPhaiTra = 90_000m,
            CreatedAt = paidDay1.AddDays(-10)
        });

        // Invoice D: 0đ PAID (deposit covered full)
        db.HoaDonSet.Add(new HoaDon
        {
            Id = 5, MaHoaDon = "HD-D", DonDatLichId = 5, TaoBoiId = 1,
            TrangThai = InvoiceState.PAID, TongTien = 0m, PaidAt = paidDay2
        });

        // Booking 1: invoice A + deposit 1. Booking 2: CHO_THU deposit (TienCoc <-> DonDatLich is 1-1).
        // Booking 3: revoked B and its replacement B' (the unique index ignores REVOKED rows).
        // Bookings 4 and 5: invoices C and D. One non-REVOKED invoice per booking, as in PostgreSQL.
        db.DonDatLichSet.AddRange(Booking(2), Booking(3), Booking(4), Booking(5));

        // Deposits: 1 paid (with GiaoDichThu), 1 CHO_THU (no GiaoDichThu)
        db.TienCocSet.AddRange(
            new TienCoc { Id = 1, DonDatLichId = 1, SoTienYeuCau = 120_000m, TrangThaiYeuCau = DepositRequestState.DA_DAP_UNG, HetHanAt = paidDay1.AddHours(2) },
            new TienCoc { Id = 2, DonDatLichId = 2, SoTienYeuCau = 80_000m, TrangThaiYeuCau = DepositRequestState.CHO_THU, HetHanAt = paidDay1.AddHours(2) });

        // Cashflow: thuCoc = 120_000, thuHoaDon = 230_000
        db.GiaoDichThuSet.AddRange(
            new GiaoDichThu { Id = 1, RequestId = Guid.NewGuid(), TienCocId = 1, SoTien = 120_000m, PhuongThuc = PaymentMethod.BANK_TRANSFER, GiaoDichAt = paidDay1, XacNhanAt = paidDay1, XacNhanBoiId = 1 },
            new GiaoDichThu { Id = 2, RequestId = Guid.NewGuid(), HoaDonId = 1, SoTien = 230_000m, PhuongThuc = PaymentMethod.CASH, GiaoDichAt = paidDay1, XacNhanAt = paidDay1, XacNhanBoiId = 1 });

        // Refunds: 1 DA_HOAN (40_000), 1 CHO_HOAN (50_000 excluded)
        db.HoanCocSet.AddRange(
            new HoanCoc { Id = 1, RequestId = Guid.NewGuid(), TienCocId = 1, TaoBoiId = 1, SoTien = 40_000m, LyDo = "Hủy", TrangThai = RefundState.DA_HOAN, HoanAt = paidDay2 },
            new HoanCoc { Id = 2, RequestId = Guid.NewGuid(), TienCocId = 1, TaoBoiId = 1, SoTien = 50_000m, LyDo = "Chờ", TrangThai = RefundState.CHO_HOAN });

        db.SaveChanges();
    }
}
