using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PetSpa.Api.Data.Seeding;
using PetSpa.Core.Entities.Scheduling;
using PetSpa.Core.Enums;
using PetSpa.Tests.Foundation;
using PetSpa.Tests.Infrastructure;

namespace PetSpa.Tests.Seeding;

public class DemoScheduleTests
{
    // 00:30 in Vietnam on November 4.
    private static readonly DateTimeOffset Now = new(2026, 11, 3, 17, 30, 0, TimeSpan.Zero);
    private static readonly DateOnly Day = new(2026, 11, 4);

    private static async Task<(int Code, string Report)> Run(string connection, string[] args,
        string environment = "Testing", bool bootstrap = false, DateTimeOffset? now = null)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = connection,
            ["SeedData:Enabled"] = bootstrap.ToString()
        }).Build();
        using var output = new StringWriter();
        var code = await DemoScheduleCommand.RunAsync(config, environment, args, now ?? Now, output);
        return (code, output.ToString());
    }

    [Theory]
    [InlineData("Production", "127.0.0.1", "petspa_demo_local", false)]
    [InlineData("Development", "example.invalid", "petspa_demo_local", false)]
    [InlineData("Staging", "example.invalid", "petspa_demo_local", false)]
    [InlineData("Development", "localhost", "postgres", false)]
    [InlineData("Testing", "localhost", "petspa_test_temp", true)]
    public async Task RejectsUnsafeTargetsBeforeOpeningConnection(string env, string host, string name, bool bootstrap)
    {
        var result = await Run($"Host={host};Database={name}", ["--apply"], env, bootstrap);
        Assert.Equal(1, result.Code);
        Assert.Contains("CONFIG", result.Report);
        Assert.DoesNotContain(host, result.Report);
    }

    [Theory]
    [InlineData("--days", "0")]
    [InlineData("--days", "32")]
    [InlineData("--start-date", "2026-11-03")]
    [InlineData("--start-date", "04/11/2026")]
    [InlineData("--apply", "--apply")]
    [InlineData("--unknown", "1")]
    public async Task RejectsInvalidOptions(string key, string value)
    {
        var result = await Run("", [key, value]);
        Assert.Equal(1, result.Code);
        Assert.Contains("USAGE", result.Report);
    }

    [Fact]
    public async Task PreviewThenConcurrentApplyPreservesExistingDataAndMatchesAvailability()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        using var host = SeedApplicationFactory.Create(database.ConnectionString, SeedApplicationFactory.NewPassword());
        using var client = host.CreateClient();
        await using var db = database.CreateContext();
        var existing = await db.KhungGioDatLichSet.OrderBy(s => s.Id).FirstAsync();
        existing.SlotDaDat = 2;
        existing.PhutDaGiu = 90;
        await db.SaveChangesAsync();

        var preview = await Run(database.ConnectionString, []);
        Assert.Equal(0, preview.Code);
        Assert.Contains("PREVIEW", preview.Report);
        Assert.Contains("2026-11-04", preview.Report);
        Assert.Contains("2026-11-10", preview.Report);
        Assert.Equal(2, await db.KhungGioDatLichSet.CountAsync());
        Assert.Equal(2, await db.DangKyCaSet.CountAsync());
        Assert.Equal(1, await db.DotDangKyCaSet.CountAsync());

        var results = await Task.WhenAll(Run(database.ConnectionString, ["--apply"]),
            Run(database.ConnectionString, ["--apply"]));
        Assert.All(results, r => Assert.Equal(0, r.Code));
        Assert.Contains(results, r => r.Report.Contains("slots=12 registrations=12"));
        Assert.Contains(results, r => r.Report.Contains("slots=0 registrations=0"));
        Assert.Equal(14, await db.KhungGioDatLichSet.CountAsync());
        Assert.Equal(14, await db.DangKyCaSet.CountAsync(x => x.TrangThai == ShiftRegistrationState.APPROVED));
        Assert.Equal(7, await db.DotDangKyCaSet.CountAsync());
        await db.Entry(existing).ReloadAsync();
        Assert.Equal((2, 90), (existing.SlotDaDat, existing.PhutDaGiu));
        var slot = await db.KhungGioDatLichSet.OrderByDescending(s => s.Ngay).FirstAsync();
        var service = await db.DichVuSet.SingleAsync(x => x.TenDichVu == "Tắm sấy vệ sinh");
        var response = await client.PostAsJsonAsync("/api/availability", new
        {
            maKhungGio = slot.Id, ngayTra = slot.Ngay,
            thuCung = new[] { new { dichVu = new[] { new { maDichVu = service.Id, maKhungGio = slot.Id } } } }
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var data = (await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("data");
        Assert.Equal(10, data.GetProperty("slotConLai").GetInt32());
        Assert.Equal(240, data.GetProperty("phutConLai").GetInt32());
        Assert.Contains(results, r => r.Report.Contains("seats=10 minutes=240"));

        var next = await Run(database.ConnectionString, ["--apply", "--start-date", "2026-11-05"]);
        Assert.Contains("slots=2 registrations=2", next.Report);
    }

    [Fact]
    public async Task SkipsHolidayClosedSlotRejectedRegistrationAndExhaustedCapacity()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        using var host = SeedApplicationFactory.Create(database.ConnectionString, SeedApplicationFactory.NewPassword());
        _ = host.Services;
        await using var db = database.CreateContext();
        var slots = await db.KhungGioDatLichSet.OrderBy(s => s.Id).ToArrayAsync();
        slots[0].MoNhanKhach = false;
        slots[1].PhutDaGiu = slots[1].TranPhut;
        var owner = await db.NhanVienSet.SingleAsync(x => x.TenDangNhap == "admin");
        db.NgayNghiSet.Add(new NgayNghi { Ngay = Day.AddDays(1), TaoBoiId = owner.Id, LyDo = "Closed" });
        await db.SaveChangesAsync();
        var result = await Run(database.ConnectionString, ["--apply", "--days", "2"]);
        Assert.Equal(2, result.Code);
        Assert.Contains("CLOSED", result.Report);
        Assert.Contains("HOLIDAY", result.Report);
        Assert.Contains("minutes=0", result.Report);
        Assert.Equal(2, await db.KhungGioDatLichSet.CountAsync());
        await db.Entry(slots[1]).ReloadAsync();
        Assert.Equal(slots[1].TranPhut, slots[1].PhutDaGiu);
        var reg = await db.DangKyCaSet.SingleAsync(x => x.CaLamViecId == slots[1].CaLamViecId);
        reg.TrangThai = ShiftRegistrationState.REJECTED;
        await db.SaveChangesAsync();
        var again = await Run(database.ConnectionString, ["--apply", "--days", "1"]);
        Assert.Contains("REJECTED", again.Report);
        await db.Entry(reg).ReloadAsync();
        Assert.Equal(ShiftRegistrationState.REJECTED, reg.TrangThai);
    }

    [Fact]
    public async Task NeverRegrantsRevokedPermissionOrCreatesScheduleWithoutIt()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        using var host = SeedApplicationFactory.Create(database.ConnectionString, SeedApplicationFactory.NewPassword());
        _ = host.Services;
        await using var db = database.CreateContext();
        var staff = await db.NhanVienSet.SingleAsync(x => x.TenDangNhap == "staff2");
        var grant = db.NhanVienQuyenSet.Where(g => g.NhanVienId == staff.Id && g.MaQuyen == "CARE_UPDATE");
        await grant.ExecuteDeleteAsync();
        var result = await Run(database.ConnectionString, ["--apply"]);
        Assert.Equal(2, result.Code);
        Assert.Contains("CARE_UPDATE", result.Report);
        Assert.False(await grant.AnyAsync());
        Assert.Equal(2, await db.KhungGioDatLichSet.CountAsync());
    }

    [Fact]
    public async Task IgnoresEndedShiftsAndPreservesPendingAndOverlappingSchedules()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        using var host = SeedApplicationFactory.Create(database.ConnectionString, SeedApplicationFactory.NewPassword());
        _ = host.Services;
        await using var db = database.CreateContext();
        var prior = await db.DangKyCaSet.OrderBy(x => x.Id).FirstAsync();
        prior.TrangThai = ShiftRegistrationState.PENDING;
        prior.DuyetAt = null;
        prior.DuyetBoiId = null;
        await db.SaveChangesAsync();
        var pending = await Run(database.ConnectionString, ["--apply", "--days", "1"]);
        Assert.Contains("PENDING", pending.Report);
        await db.Entry(prior).ReloadAsync();
        Assert.Equal(ShiftRegistrationState.PENDING, prior.TrangThai);
        var ended = await Run(database.ConnectionString, ["--apply", "--days", "1"], now: Now.AddHours(19));
        Assert.Equal(2, ended.Code);
        Assert.Contains("ENDED", ended.Report);

        var afternoon = await db.CaLamViecSet.SingleAsync(x => x.TenCa == "Ca Chiều");
        afternoon.GioBatDau = new TimeOnly(11, 0);
        await db.SaveChangesAsync();
        var overlap = await Run(database.ConnectionString, ["--apply", "--start-date", "2026-11-05", "--days", "1"]);
        Assert.Equal(2, overlap.Code);
        Assert.Contains("OVERLAP", overlap.Report);
        Assert.Single(await db.DangKyCaSet.Where(x => x.Ngay == Day.AddDays(1)).ToArrayAsync());
    }

    [Fact]
    public async Task DoesNotBootstrapAnEmptyDatabase()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var result = await Run(database.ConnectionString, ["--apply"]);
        Assert.Equal(2, result.Code);
        Assert.Contains("admin", result.Report);
        await using var db = database.CreateContext();
        Assert.False(await db.NhanVienSet.AnyAsync());
        Assert.False(await db.KhungGioDatLichSet.AnyAsync());
    }

    [Fact]
    public async Task CapacityCheckFailureRollsBackNewSlotsRegistrationsAndWindows()
    {
        var now = new DateTimeOffset(2035, 1, 1, 0, 0, 0, TimeSpan.Zero);
        await using var fixture = await FoundationTestSupport.CreateAsync(now);
        await using var db = fixture.Database.CreateContext();
        var booking = await fixture.AddBookingAsync(db);
        // The overdue deposit still holds a pet, but a corrupt counter says otherwise.
        var slot = await db.KhungGioDatLichSet.SingleAsync(x => x.Id == booking.KhungGioId);
        slot.SlotDaDat = 0;
        await db.SaveChangesAsync();

        var result = await Run(fixture.Database.ConnectionString, ["--apply", "--days", "2"], now: now);
        Assert.Equal(1, result.Code);
        Assert.Contains("InvalidOperationException", result.Report);
        Assert.DoesNotContain("READY", result.Report);
        Assert.Equal(2, await db.KhungGioDatLichSet.CountAsync());
        Assert.Equal(2, await db.DangKyCaSet.CountAsync());
        Assert.Equal(1, await db.DotDangKyCaSet.CountAsync());
    }
}
