using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using PetSpa.Core.Enums;
using PetSpa.Tests.Care;
using static PetSpa.Tests.Identity.EmployeeTestSupport;
namespace PetSpa.Tests.Identity;

// P1-02: CheckRemovalAsync runs while holding the schedule/slot locks, so its round-trips and
// its lock footprint must stay bounded by the (day, shift) pairs the employee is registered for.
public class EmployeeCareGrantQueryShapeTests
{
    private sealed class CommandLog : DbCommandInterceptor
    {
        private readonly List<string> commands = [];
        private bool recording;
        public void Start() { lock (commands) { commands.Clear(); recording = true; } }
        public string[] Stop() { lock (commands) { recording = false; return commands.ToArray(); } }
        private void Add(DbCommand command) { lock (commands) if (recording) commands.Add(command.CommandText); }
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default) { Add(command); return base.ReaderExecutingAsync(command, eventData, result, cancellationToken); }
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default) { Add(command); return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken); }
        public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<object> result, CancellationToken cancellationToken = default) { Add(command); return base.ScalarExecutingAsync(command, eventData, result, cancellationToken); }
    }
    private static readonly string[] Revoke = ["SCHEDULE_REGISTER"];
    private static bool IsEligibilityQuery(string sql) => sql.Contains("dang_ky_ca", StringComparison.Ordinal) && sql.Contains("nhan_vien_quyen", StringComparison.Ordinal) && !sql.Contains("FOR UPDATE", StringComparison.Ordinal);
    private static async Task<HttpResponseMessage> RevokeCareAsync(HttpClient c, int id, string etag, CancellationToken ct = default) =>
        await PutAsync(c, id, "permissions", new { requestId = Guid.NewGuid(), quyen = Revoke, lyDo = "Remove care" }, etag, ct);

    private static async Task<string[]> RevokeAndRecordAsync(int pairs, bool withSlots)
    {
        var log = new CommandLog();
        await using var f = await CreateAsync(log);
        await f.SetGrantsAsync("staff", "CARE_UPDATE", "SCHEDULE_REGISTER"); await f.SetGrantsAsync("manager2", "CARE_UPDATE");
        var window = await f.SeedWindowAsync(); var shift = await f.SeedShiftAsync();
        for (var i = 0; i < pairs; i++)
        {
            var day = new DateOnly(2035, 1, 3).AddDays(i);
            if (withSlots) await f.SeedSlotAsync(shift, day, 1, 60);
            await f.SeedRegistrationAsync("staff", shift, day, window); await f.SeedRegistrationAsync("manager2", shift, day, window);
        }
        using var c = await f.ClientAsync("manager"); var id = await f.IdAsync("staff"); var etag = await EtagAsync(c, id);
        log.Start(); var response = await RevokeCareAsync(c, id, etag); var commands = log.Stop();
        Assert.Equal(200, (int)response.StatusCode);
        return commands;
    }

    [Fact]
    public async Task RevokeCare_RemainingStaffQuery_IsBatchedAndTotalRoundTripsDoNotGrowPerRegistration()
    {
        var few = await RevokeAndRecordAsync(2, true); var many = await RevokeAndRecordAsync(6, true);
        Assert.Equal(1, few.Count(IsEligibilityQuery)); Assert.Equal(1, many.Count(IsEligibilityQuery));
        Assert.Equal(few.Length, many.Length);
    }
    [Fact]
    public async Task RevokeCare_ShiftsWithoutSlots_SkipTheRemainingStaffQuery()
    {
        var commands = await RevokeAndRecordAsync(3, false);
        Assert.Equal(0, commands.Count(IsEligibilityQuery));
    }

    [Fact]
    public async Task RevokeCare_LocksOnlyTheExactDayShiftPairs_NotTheirCrossProduct()
    {
        await using var f = await CreateAsync(); await f.SetGrantsAsync("staff", "CARE_UPDATE", "SCHEDULE_REGISTER"); await f.SetGrantsAsync("manager2", "CARE_UPDATE");
        var window = await f.SeedWindowAsync(); var a = await f.SeedShiftAsync(7, 11); var b = await f.SeedShiftAsync(13, 17);
        var d1 = new DateOnly(2035, 1, 3); var d2 = new DateOnly(2035, 1, 4);
        await f.SeedSlotAsync(a, d1, 1, 60); await f.SeedSlotAsync(b, d2, 1, 60); var unrelated = await f.SeedSlotAsync(b, d1, 1, 60); await f.SeedSlotAsync(a, d2, 1, 60);
        foreach (var (shift, day) in new[] { (a, d1), (b, d2) }) { await f.SeedRegistrationAsync("staff", shift, day, window); await f.SeedRegistrationAsync("manager2", shift, day, window); }
        using var c = await f.ClientAsync("manager"); var id = await f.IdAsync("staff"); var etag = await EtagAsync(c, id);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30)); var ct = timeout.Token;
        await using var blocker = new NpgsqlConnection(f.Database.ConnectionString); await blocker.OpenAsync(ct); await using var tx = await blocker.BeginTransactionAsync(ct);
        await EmployeePermissionConcurrencyTests.Sql(blocker, $"SELECT id FROM khung_gio_dat_lich WHERE id={unrelated} FOR UPDATE", ct);
        var change = RevokeCareAsync(c, id, etag, ct);
        var finished = await Task.WhenAny(change, Task.Delay(TimeSpan.FromSeconds(10), ct));
        await tx.RollbackAsync(ct);
        Assert.Same(change, finished); Assert.Equal(200, (int)(await change).StatusCode);
    }

    [Theory]
    [InlineData("eligible", 200)]
    [InlineData("no-care-grant", 409)]
    [InlineData("inactive", 409)]
    [InlineData("pending", 409)]
    [InlineData("other-day-only", 409)]
    [InlineData("other-shift-only", 409)]
    public async Task RevokeCare_CountsOnlyDistinctEligibleStaffOfTheSameDayShift(string extra, int status)
    {
        await using var f = await CreateAsync(); await f.SetGrantsAsync("staff", "CARE_UPDATE", "SCHEDULE_REGISTER"); await f.SetGrantsAsync("manager2", "CARE_UPDATE");
        await f.AddEmployeeAsync("extra", extra != "inactive", extra == "no-care-grant" ? ["PHOTO_UPLOAD"] : ["CARE_UPDATE"]);
        var window = await f.SeedWindowAsync(); var shift = await f.SeedShiftAsync(7, 11); var otherShift = await f.SeedShiftAsync(13, 17);
        var day = new DateOnly(2035, 1, 3); await f.SeedSlotAsync(shift, day, 1, 400);
        await f.SeedRegistrationAsync("staff", shift, day, window); await f.SeedRegistrationAsync("manager2", shift, day, window);
        await f.SeedRegistrationAsync("extra", extra == "other-shift-only" ? otherShift : shift, extra == "other-day-only" ? day.AddDays(1) : day, window, extra == "pending" ? ShiftRegistrationState.PENDING : ShiftRegistrationState.APPROVED);
        using var c = await f.ClientAsync("manager"); var id = await f.IdAsync("staff"); var response = await RevokeCareAsync(c, id, await EtagAsync(c, id));
        if (status == 409) await AssertErrorAsync(response, 409, "CAPACITY_EXCEEDED"); else Assert.Equal(200, (int)response.StatusCode);
        await using var db = f.Database.CreateContext(); Assert.Equal(status == 200, !await db.NhanVienQuyenSet.AnyAsync(x => x.NhanVienId == id && x.MaQuyen == "CARE_UPDATE"));
        Assert.Equal(400, (await db.KhungGioDatLichSet.SingleAsync()).PhutDaGiu);
    }

    [Fact]
    public async Task RevokeCare_OneShortPairAmongManyBlocksTheWholeRevoke_WithoutPartialChange()
    {
        await using var f = await CreateAsync(); await f.SetGrantsAsync("staff", "CARE_UPDATE", "SCHEDULE_REGISTER"); await f.SetGrantsAsync("manager2", "CARE_UPDATE");
        var window = await f.SeedWindowAsync(); var shift = await f.SeedShiftAsync(7, 11); var other = await f.SeedShiftAsync(13, 17);
        var d1 = new DateOnly(2035, 1, 3); var d2 = new DateOnly(2035, 1, 4); var d3 = new DateOnly(2035, 1, 5);
        await f.SeedSlotAsync(shift, d1, 1, 60); await f.SeedSlotAsync(shift, d2, 1, 60); await f.SeedSlotAsync(other, d3, 1, 60);
        await f.SeedRegistrationAsync("staff", shift, d1, window); await f.SeedRegistrationAsync("manager2", shift, d1, window);
        await f.SeedRegistrationAsync("staff", shift, d2, window); await f.SeedRegistrationAsync("manager2", shift, d2, window);
        await f.SeedRegistrationAsync("staff", other, d3, window);
        using var c = await f.ClientAsync("manager"); var id = await f.IdAsync("staff");
        await AssertErrorAsync(await RevokeCareAsync(c, id, await EtagAsync(c, id)), 409, "CAPACITY_EXCEEDED");
        await using var db = f.Database.CreateContext(); Assert.True(await db.NhanVienQuyenSet.AnyAsync(x => x.NhanVienId == id && x.MaQuyen == "CARE_UPDATE")); Assert.Equal(0, await db.AuditLogSet.CountAsync()); Assert.Equal(5, await db.DangKyCaSet.CountAsync(x => x.TrangThai == ShiftRegistrationState.APPROVED));
    }
}
