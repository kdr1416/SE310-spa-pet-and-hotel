using Microsoft.EntityFrameworkCore;
using Npgsql;
using PetSpa.Core.Enums;
using static PetSpa.Tests.Identity.EmployeeTestSupport;
namespace PetSpa.Tests.Identity;

// P1-04: a CARE_UPDATE revoke restarts when the employee's registrations change while its locks are
// awaited. After the bounded number of restarts it must fail closed with 503 and leave no trace.
public class EmployeePermissionRestartLimitTests
{
    private sealed class Holder(NpgsqlConnection connection, NpgsqlTransaction transaction, int pid) : IAsyncDisposable
    {
        public int Pid { get; } = pid;
        public Task ReleaseAsync(CancellationToken ct) => transaction.RollbackAsync(ct);
        public async ValueTask DisposeAsync() { await transaction.DisposeAsync(); await connection.DisposeAsync(); }
    }
    // FOR NO KEY UPDATE stalls the guard's FOR UPDATE, yet stays compatible with the FOR KEY SHARE
    // taken by registration inserts, so the test can change the resource while the guard is stalled.
    private static async Task<Holder> HoldShiftAsync(string connectionString, int shiftId, CancellationToken ct)
    {
        var connection = new NpgsqlConnection(connectionString); await connection.OpenAsync(ct); var transaction = await connection.BeginTransactionAsync(ct);
        await EmployeePermissionConcurrencyTests.Sql(connection, $"SELECT id FROM ca_lam_viec WHERE id={shiftId} FOR NO KEY UPDATE", ct);
        await using var pid = new NpgsqlCommand("SELECT pg_backend_pid()", connection, transaction);
        return new Holder(connection, transaction, (int)(await pid.ExecuteScalarAsync(ct))!);
    }
    private static async Task WaitUntilBlockedByAsync(string connectionString, int pid, CancellationToken ct)
    {
        await using var observer = new NpgsqlConnection(connectionString); await observer.OpenAsync(ct);
        await using var probe = new NpgsqlCommand("SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock' AND $1 = ANY(pg_blocking_pids(pid))", observer);
        probe.Parameters.AddWithValue(pid);
        while ((long)(await probe.ExecuteScalarAsync(ct))! < 1) await Task.Delay(25, ct);
    }

    [Fact]
    public async Task RevokeCare_ExceedsRestartLimit_Returns503WithoutPartialChange_AndSucceedsOnceStable()
    {
        await using var f = await CreateAsync(); await f.SetGrantsAsync("staff", "CARE_UPDATE", "SCHEDULE_REGISTER");
        var window = await f.SeedWindowAsync(); var s0 = await f.SeedShiftAsync(7, 11); var s1 = await f.SeedShiftAsync(8, 12); var s2 = await f.SeedShiftAsync(9, 13);
        var day = new DateOnly(2035, 1, 3); await f.SeedRegistrationAsync("staff", s0, day, window);
        using var c = await f.ClientAsync("manager"); var id = await f.IdAsync("staff"); var requestId = Guid.NewGuid();
        object Body() => new { requestId, quyen = new[] { "SCHEDULE_REGISTER" }, lyDo = "Remove care" };
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45)); var ct = timeout.Token; var cs = f.Database.ConnectionString;
        await using var h0 = await HoldShiftAsync(cs, s0, ct); await using var h1 = await HoldShiftAsync(cs, s1, ct); await using var h2 = await HoldShiftAsync(cs, s2, ct);
        var change = PutAsync(c, id, "permissions", Body(), await EtagAsync(c, id), ct);
        // Attempt 1 waits on s0; a new registration for s1 commits, so its re-read differs and it restarts.
        await WaitUntilBlockedByAsync(cs, h0.Pid, ct); await f.SeedRegistrationAsync("staff", s1, day.AddDays(1), window); await h0.ReleaseAsync(ct);
        // Attempt 2 now needs s1; same again with s2.
        await WaitUntilBlockedByAsync(cs, h1.Pid, ct); await f.SeedRegistrationAsync("staff", s2, day.AddDays(2), window); await h1.ReleaseAsync(ct);
        // Attempt 3 (the last allowed) needs s2; a further registration makes it change once more.
        await WaitUntilBlockedByAsync(cs, h2.Pid, ct); await f.SeedRegistrationAsync("staff", s2, day.AddDays(3), window); await h2.ReleaseAsync(ct);
        await AssertErrorAsync(await change, 503, "TEMPORARY_FAILURE");

        await using (var db = f.Database.CreateContext())
        {
            Assert.True(await db.NhanVienQuyenSet.AnyAsync(x => x.NhanVienId == id && x.MaQuyen == "CARE_UPDATE", ct));
            Assert.Equal(0, await db.AuditLogSet.CountAsync(ct));
            Assert.Equal(4, await db.DangKyCaSet.CountAsync(x => x.NhanVienId == id && x.TrangThai == ShiftRegistrationState.APPROVED, ct));
        }
        // Transaction and every lock were released: advisory + row locks can be taken without waiting.
        await using (var probe = new NpgsqlConnection(cs))
        {
            await probe.OpenAsync(ct); await using var tx = await probe.BeginTransactionAsync(ct);
            foreach (var sql in new[] { "SELECT pg_try_advisory_xact_lock(2026110302)", "SELECT pg_try_advisory_xact_lock(2026121753)", $"SELECT pg_try_advisory_xact_lock({0x53434844},{id})" })
            { await using var cmd = new NpgsqlCommand(sql, probe, tx); Assert.True((bool)(await cmd.ExecuteScalarAsync(ct))!, sql); }
            await using var rows = new NpgsqlCommand($"SELECT id FROM ca_lam_viec WHERE id IN ({s0},{s1},{s2}) FOR UPDATE NOWAIT", probe, tx); await rows.ExecuteNonQueryAsync(ct);
            await tx.RollbackAsync(ct);
        }
        // Same request id, stable resource: the 503 stored no replay, so the retry runs and succeeds.
        var retry = await PutAsync(c, id, "permissions", Body(), await EtagAsync(c, id), ct);
        Assert.Equal(200, (int)retry.StatusCode);
        await using var verify = f.Database.CreateContext();
        Assert.False(await verify.NhanVienQuyenSet.AnyAsync(x => x.NhanVienId == id && x.MaQuyen == "CARE_UPDATE", ct));
        Assert.Equal(1, await verify.AuditLogSet.CountAsync(x => x.HanhDong == "EMPLOYEE_PERMISSIONS_SET", ct));
    }
}
