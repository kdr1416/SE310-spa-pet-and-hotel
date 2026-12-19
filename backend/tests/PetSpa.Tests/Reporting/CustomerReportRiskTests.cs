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

// R7.4 / AC7.6: E72.ruiRo is a call-time snapshot of the R1 customer-risk counts, independent of the report period.
public class CustomerReportRiskTests
{
    private const string Customers = "/api/admin/reports/customers";
    private const string Risk = "/api/admin/customers/risk";

    // 10:00 VN on 2026-11-25.
    private static readonly DateTimeOffset Now = new(2026, 11, 25, 3, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 11, 25);

    [Fact]
    public async Task Customers_RuiRo_MatchesE67CountsPerLevel_AndIsPresentForAnEmptyPeriod()
    {
        using var factory = CreateFactory(db => SeedGroups(db));
        using var admin = AuthorizedClient(factory);

        var report = await GetJson(admin, Customers + "?tuNgay=2026-01-01&denNgay=2026-01-02");
        var flagged = (await GetJson(admin, Risk + "?loai=FLAGGED&size=100")).GetProperty("data").GetProperty("items")
            .EnumerateArray().Select(item => item.GetProperty("muc").GetString()).ToArray();
        var suggested = (await GetJson(admin, Risk + "?loai=SUGGESTED&size=100")).GetProperty("data").GetProperty("tongSo").GetInt32();

        var ruiRo = report.GetProperty("data").GetProperty("ruiRo");
        ruiRo.ValueKind.Should().Be(JsonValueKind.Object);
        // 1 WARNING + (1 phone shared by WARNING and BLOCKED rows -> one BLOCKED) + 1 BLOCKED; deleted WARNING excluded.
        ruiRo.GetProperty("warning").GetInt32().Should().Be(1).And.Be(flagged.Count(muc => muc == "WARNING"));
        ruiRo.GetProperty("blocked").GetInt32().Should().Be(2).And.Be(flagged.Count(muc => muc == "BLOCKED"));
        // Customer 3 reaches the threshold; customer 4 is below it; deleted customer 5 is ignored.
        ruiRo.GetProperty("datNguongDeXuat").GetInt32().Should().Be(1).And.Be(suggested);
    }

    [Fact]
    public async Task Customers_RuiRo_DoesNotDependOnThePeriodOrItsInvoices()
    {
        using var factory = CreateFactory(db =>
        {
            SeedGroups(db);
            db.DonDatLichSet.Add(Booking(900, customerId: 4, slotId: 1, BookingState.COMPLETED));
            db.HoaDonSet.Add(new HoaDon
            {
                Id = 1, MaHoaDon = "HD-1", DonDatLichId = 900, TaoBoiId = 1, TrangThai = InvoiceState.PAID,
                TongTien = 100m, ConPhaiTra = 100m, PaidAt = new DateTimeOffset(2026, 11, 20, 4, 0, 0, TimeSpan.Zero)
            });
            db.SaveChanges();
        });
        using var admin = AuthorizedClient(factory);

        var empty = await GetJson(admin, Customers + "?tuNgay=2026-01-01&denNgay=2026-01-02");
        var paid = await GetJson(admin, Customers + "?tuNgay=2026-11-20&denNgay=2026-11-20");

        paid.GetProperty("data").GetProperty("topKhach").GetArrayLength().Should().Be(1);
        paid.GetProperty("data").GetProperty("ruiRo").GetRawText()
            .Should().Be(empty.GetProperty("data").GetProperty("ruiRo").GetRawText())
            .And.Be("{\"warning\":1,\"blocked\":2,\"datNguongDeXuat\":1}");
    }

    [Fact]
    public async Task Customers_RuiRo_AppliesTheVietnamese90DayAnd24HourBoundaries()
    {
        using var factory = CreateFactory(db =>
        {
            SeedBase(db);
            var inside = AddCustomer(db, 10, "0911000010");   // day -89 and day -10: counted
            var outside = AddCustomer(db, 11, "0911000011");  // day -90 and day -91: outside the window
            var late = AddCustomer(db, 12, "0911000012");     // 23h late cancel + no-show: counted
            var early = AddCustomer(db, 13, "0911000013");    // 25h cancel (not late) + no-show: below threshold
            AddNoShow(db, inside, Today.AddDays(-89)); AddNoShow(db, inside, Today.AddDays(-10));
            AddNoShow(db, outside, Today.AddDays(-90)); AddNoShow(db, outside, Today.AddDays(-91));
            AddNoShow(db, late, Today.AddDays(-5)); AddCancel(db, late, Today.AddDays(-3), TimeSpan.FromHours(23));
            AddNoShow(db, early, Today.AddDays(-5)); AddCancel(db, early, Today.AddDays(-3), TimeSpan.FromHours(25));
            db.SaveChanges();
        });
        using var admin = AuthorizedClient(factory);

        var report = await GetJson(admin, Customers + "?tuNgay=2026-11-01&denNgay=2026-11-02");

        report.GetProperty("data").GetProperty("ruiRo").GetProperty("datNguongDeXuat").GetInt32().Should().Be(2);
        report.GetProperty("data").GetProperty("ruiRo").GetProperty("warning").GetInt32().Should().Be(0);
    }

    [Theory]
    [InlineData("3", 1)]
    [InlineData("not-a-number", 2)]
    [InlineData("0", 2)]
    public async Task Customers_RuiRo_UsesTheConfiguredThresholdWithTheR1Fallback(string configured, int expected)
    {
        using var factory = CreateFactory(db =>
        {
            SeedBase(db);
            db.CauHinhHeThongSet.Add(new CauHinhHeThong { Khoa = "CUSTOMER_RISK_THRESHOLD", GiaTri = configured, PhienBan = 1, SuaBoiId = 1 });
            var two = AddCustomer(db, 20, "0922000020");
            var three = AddCustomer(db, 21, "0922000021");
            AddNoShow(db, two, Today.AddDays(-2)); AddNoShow(db, two, Today.AddDays(-3));
            AddNoShow(db, three, Today.AddDays(-2)); AddNoShow(db, three, Today.AddDays(-3)); AddNoShow(db, three, Today.AddDays(-4));
            db.SaveChanges();
        });
        using var admin = AuthorizedClient(factory);

        var report = await GetJson(admin, Customers + "?tuNgay=2026-11-01&denNgay=2026-11-02");

        // threshold 3 -> only the 3-violation customer; invalid or <1 -> default 2 -> both customers.
        report.GetProperty("data").GetProperty("ruiRo").GetProperty("datNguongDeXuat").GetInt32().Should().Be(expected);
    }

    private static void SeedGroups(PetSpaDbContext db)
    {
        SeedBase(db);
        AddCustomer(db, 1, "0901111111", CustomerRiskLevel.WARNING);
        AddCustomer(db, 2, "0902222222", CustomerRiskLevel.BLOCKED);
        // Same phone: R1 dedupes by phone and keeps the highest level (BLOCKED).
        AddCustomer(db, 6, "0906666666", CustomerRiskLevel.WARNING);
        AddCustomer(db, 7, "0906666666", CustomerRiskLevel.BLOCKED);
        // Deleted flagged customer must not be counted.
        AddCustomer(db, 8, "0908888888", CustomerRiskLevel.WARNING).DeletedAt = Now.AddDays(-1);
        var suggested = AddCustomer(db, 3, "0903333333");
        var below = AddCustomer(db, 4, "0904444444");
        var deleted = AddCustomer(db, 5, "0905555555");
        deleted.DeletedAt = Now.AddDays(-1);
        AddNoShow(db, suggested, Today.AddDays(-10)); AddNoShow(db, suggested, Today.AddDays(-20));
        AddNoShow(db, below, Today.AddDays(-10));
        AddNoShow(db, deleted, Today.AddDays(-10)); AddNoShow(db, deleted, Today.AddDays(-20));
        db.SaveChanges();
    }

    private static int nextBooking = 1000;

    private static KhachHang AddCustomer(PetSpaDbContext db, int id, string phone, CustomerRiskLevel level = CustomerRiskLevel.NONE)
    {
        var customer = new KhachHang
        {
            Id = id, HoTen = $"Khách {id}", SoDienThoai = phone, MucCanhBao = level,
            LyDoCanhBao = level == CustomerRiskLevel.NONE ? null : "Lý do", CanhBaoAt = level == CustomerRiskLevel.NONE ? null : Now.AddDays(-1),
            CanhBaoBoiId = level == CustomerRiskLevel.NONE ? null : 1
        };
        db.KhachHangSet.Add(customer);
        return customer;
    }

    private static KhungGioDatLich Slot(PetSpaDbContext db, DateOnly day)
    {
        var slot = db.KhungGioDatLichSet.Local.FirstOrDefault(s => s.Ngay == day) ?? new KhungGioDatLich { Ngay = day, CaLamViecId = 1 };
        if (slot.Id == 0) db.KhungGioDatLichSet.Add(slot);
        return slot;
    }

    private static void AddNoShow(PetSpaDbContext db, KhachHang customer, DateOnly day)
    {
        var booking = Booking(Interlocked.Increment(ref nextBooking), customer.Id, 0, BookingState.CANCELLED);
        booking.KhungGio = Slot(db, day);
        booking.LoaiHuy = CancellationType.NO_SHOW;
        booking.HuyAt = new DateTimeOffset(day.ToDateTime(new TimeOnly(1, 0)), TimeSpan.Zero);
        booking.BatDauDuKien = booking.HuyAt.Value;
        db.DonDatLichSet.Add(booking);
    }

    private static void AddCancel(PetSpaDbContext db, KhachHang customer, DateOnly day, TimeSpan beforeStart)
    {
        var booking = Booking(Interlocked.Increment(ref nextBooking), customer.Id, 0, BookingState.CANCELLED);
        booking.KhungGio = Slot(db, day);
        booking.LoaiHuy = CancellationType.CUSTOMER_CANCELLED;
        booking.BatDauDuKien = new DateTimeOffset(day.ToDateTime(new TimeOnly(8, 0)), TimeSpan.Zero);
        booking.HuyAt = booking.BatDauDuKien - beforeStart;
        db.DonDatLichSet.Add(booking);
    }

    private static DonDatLich Booking(int id, int customerId, int slotId, BookingState state) => new()
    {
        Id = id, KhachHangId = customerId, KhungGioId = slotId, TrangThai = state, TrackingCode = $"RK{id:D6}",
        MocCuoiCa = Now, RequestId = Guid.NewGuid(), Fingerprint = "risk-report"
    };

    private static void SeedBase(PetSpaDbContext db)
    {
        db.NhanVienSet.Add(new NhanVien { Id = 1, IsActive = true, VaiTro = Role.ADMIN, TenNhanVien = "Quản trị", TenDangNhap = "admin" });
        foreach (var code in new[] { "REPORT_READ", "CUSTOMER_RISK_MANAGE" })
        {
            db.QuyenSet.Add(new Quyen { MaQuyen = code, TenQuyen = code });
            db.NhanVienQuyenSet.Add(new NhanVienQuyen { NhanVienId = 1, MaQuyen = code, CapBoiId = 1 });
        }
        db.CaLamViecSet.Add(new CaLamViec { Id = 1, TenCa = "Ca sáng", GioBatDau = new(8, 0), GioKetThuc = new(12, 0) });
        db.KhungGioDatLichSet.Add(new KhungGioDatLich { Id = 1, Ngay = new DateOnly(2026, 11, 20), CaLamViecId = 1 });
        db.SaveChanges();
    }

    private static WebApplicationFactory<Program> CreateFactory(Action<PetSpaDbContext> seed) =>
        CareTestSupport.Create(seed, clock: new CareTestSupport.Clock(Now));

    private static HttpClient AuthorizedClient(WebApplicationFactory<Program> factory)
    {
        var client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        var employee = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>().NhanVienSet.Find(1)!;
        var token = scope.ServiceProvider.GetRequiredService<ITokenService>().GenerateToken(employee).Token;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static async Task<JsonElement> GetJson(HttpClient client, string url)
    {
        using var response = await client.GetAsync(url);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.Clone();
    }
}
