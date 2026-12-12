using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PetSpa.Core.Entities.Billing;
using PetSpa.Core.Entities.Identity;
using PetSpa.Core.Entities.Scheduling;
using PetSpa.Core.Enums;
using PetSpa.Tests.Foundation;

namespace PetSpa.Tests.Reporting;

public sealed class CancelledServiceMinutesPostgresTests
{
    private static readonly DateTimeOffset Now = new(2035, 1, 1, 1, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task Candidates_CancelledExtraDoesNotCountShiftMinutes()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var scenario = await SeedAsync(fixture, false, false);
        using var client = await fixture.AdminClientAsync();
        using var response = await client.GetAsync($"/api/internal/assignment-candidates?ngay=2035-01-01&maCa={scenario.Shift}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var candidate = json.RootElement.GetProperty("data").EnumerateArray()
            .Single(x => x.GetProperty("maNhanVien").GetInt32() == scenario.Employee);
        Assert.Equal(60, candidate.GetProperty("taiViec").GetProperty("phutTrongCa").GetInt32());
        Assert.Equal(1, candidate.GetProperty("taiViec").GetProperty("soPetTrongCa").GetInt32());
        Assert.True(candidate.GetProperty("dangHoatDong").GetBoolean());
        Assert.True(candidate.TryGetProperty("tenDangNhap", out _));
        Assert.Contains("CARE_UPDATE", candidate.GetProperty("quyen").EnumerateArray().Select(x => x.GetString()));
    }

    [Fact]
    public async Task Kpi_CancelledExtraDoesNotCountServiceMinutes()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var scenario = await SeedAsync(fixture, true, false);
        var row = await KpiAsync(fixture, scenario.Employee);
        Assert.Equal(60, row.GetProperty("phutDichVu").GetInt32());
        Assert.Equal(1, row.GetProperty("soPetHoanTat").GetInt32());
        Assert.Equal(1m, row.GetProperty("tyLeDungHan").GetDecimal());
    }

    [Fact]
    public async Task Kpi_HotelWithOnlyCancelledSpaHasNullOnTimeRatio()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var scenario = await SeedAsync(fixture, true, true);
        var row = await KpiAsync(fixture, scenario.Employee);
        Assert.Equal(0, row.GetProperty("phutDichVu").GetInt32());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("tyLeDungHan").ValueKind);
        Assert.Equal(1, row.GetProperty("soPetHoanTat").GetInt32());
    }

    private static async Task<JsonElement> KpiAsync(FoundationFixture fixture, int employee)
    {
        using var client = await fixture.AdminClientAsync();
        using var response = await client.GetAsync("/api/admin/reports/staff-kpi?tuNgay=2035-01-01&denNgay=2035-01-01");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("data").GetProperty("items").EnumerateArray()
            .Single(x => x.GetProperty("maNhanVien").GetInt32() == employee).Clone();
    }

    private static async Task<(int Employee, int Shift)> SeedAsync(FoundationFixture fixture, bool completed, bool hotel)
    {
        await using var db = fixture.Database.CreateContext();
        var admin = await db.NhanVienSet.SingleAsync(x => x.TenDangNhap == "admin");
        var employee = new NhanVien { TenDangNhap = "minutes_worker", TenNhanVien = "Minutes worker", IsActive = true, VaiTro = Role.STAFF };
        db.NhanVienSet.Add(employee);
        await db.SaveChangesAsync();
        db.NhanVienQuyenSet.Add(new NhanVienQuyen { NhanVienId = employee.Id, MaQuyen = "CARE_UPDATE", CapBoiId = admin.Id, CapAt = Now });
        var room = hotel ? (int?)await db.LoaiPhongSet.Select(x => x.Id).FirstAsync() : null;
        var booking = await fixture.AddBookingAsync(db, spa: !hotel, roomId: room);
        booking.TrangThai = BookingState.IN_PROGRESS;
        var pet = booking.ChiTietDonDonDatLichItems.Single();
        pet.NhanVienId = employee.Id;
        pet.TrangThaiChamSoc = completed ? PetCareState.READY : PetCareState.WAITING;
        pet.ReadyAt = completed ? Now : null;
        var slot = await db.KhungGioDatLichSet.SingleAsync(x => x.Id == booking.KhungGioId);
        db.DangKyCaSet.Add(new DangKyCa
        {
            NhanVienId = employee.Id, Ngay = slot.Ngay, CaLamViecId = slot.CaLamViecId,
            TrangThai = ShiftRegistrationState.APPROVED,
            Dot = new DotDangKyCa { TuNgay = slot.Ngay, DenNgay = slot.Ngay, MoAt = Now.AddDays(-3), DongAt = Now.AddDays(-1), TaoBoiId = admin.Id }
        });
        pet.DichVuTrongDonChiTietDonItems.Add(new DichVuTrongDon
        {
            RequestId = Guid.NewGuid(), DichVuId = await db.DichVuSet.Select(x => x.Id).FirstAsync(), KhungGioId = slot.Id, ThoiLuongSnapshot = 180,
            LaPhatSinh = true, TrangThai = OrderServiceState.HUY, TenSnapshot = "Cancelled extra", HuyAt = Now
        });
        await db.SaveChangesAsync();
        return (employee.Id, slot.CaLamViecId);
    }
}
