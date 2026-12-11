using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.Configuration;
using Npgsql;
using PetSpa.Api.Data;
using PetSpa.Tests.Infrastructure;

namespace PetSpa.Tests;

public class Sprint3SchemaMigrationTests
{
    [Theory]
    [InlineData("UPDATE nhan_vien SET vai_tro = 'STAFF' WHERE id = 3")]
    [InlineData("UPDATE nhan_vien SET is_active = false WHERE id = 3")]
    [InlineData("DELETE FROM nhan_vien WHERE id = 3")]
    public async Task Migration_GuardPinsAdminUntilCommit(string concurrentSql)
    {
        await using var database = await PostgresTestDatabase.CreateAsync(PostgresTestDatabase.BeforeSprint3);
        await using var db = database.CreateContext();
        await AddActorAsync(db, 3, "ADMIN", true);
        var assembly = db.GetService<IMigrationsAssembly>();
        var type = assembly.Migrations.Single(m => m.Key.EndsWith("_Sprint3EnterpriseReadiness")).Value;
        var guard = assembly.CreateMigration(type, db.Database.ProviderName!).UpOperations.OfType<SqlOperation>().First();
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync(guard.Sql);
        await using var concurrent = new NpgsqlConnection(database.ConnectionString);
        await concurrent.OpenAsync();
        await using var timeout = new NpgsqlCommand("SET lock_timeout = '200ms'", concurrent);
        await timeout.ExecuteNonQueryAsync();
        await using var mutation = new NpgsqlCommand(concurrentSql, concurrent);
        var error = await Assert.ThrowsAsync<PostgresException>(() => mutation.ExecuteNonQueryAsync());
        Assert.Equal(PostgresErrorCodes.LockNotAvailable, error.SqlState);
    }

    [Fact]
    public async Task StagingBootstrap_OnPreSprint3Schema_CreatesAdminBeforeUpgrade()
    {
        await using var database = await PostgresTestDatabase.CreateAsync(PostgresTestDatabase.BeforeSprint3);
        using (var host = SeedApplicationFactory.Create(database.ConnectionString,
                   SeedApplicationFactory.NewPassword(), environment: "Staging").WithWebHostBuilder(builder =>
                   builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                       new Dictionary<string, string?> { ["DepositExpiry:BackgroundEnabled"] = "false" }))))
            _ = host.Services;
        await using var db = database.CreateContext();
        Assert.Equal(1, await db.NhanVienSet.CountAsync(x => x.IsActive && x.VaiTro == PetSpa.Core.Enums.Role.ADMIN));
        await db.Database.MigrateAsync();
        Assert.Equal("2", (await db.CauHinhHeThongSet.SingleAsync(x => x.Khoa == "CUSTOMER_RISK_THRESHOLD")).GiaTri);
        Assert.Equal(26, await db.QuyenSet.CountAsync());
    }

    private static async Task AddActorAsync(PetSpaDbContext db, int id, string role, bool active)
    {
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO nhan_vien (id, ten_nhan_vien, ten_dang_nhap, mat_khau_hash, vai_tro, is_active)
            VALUES ({id}, 'Migration test actor', {"actor_" + id}, '', {role}, {active});
            """);
    }

    private static async Task<int> ScalarAsync(PetSpaDbContext db, string sql)
    {
        await db.Database.OpenConnectionAsync();
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Migration_WithoutActiveAdmin_RollsBackWithoutPartialSchemaOrSeed(bool inactiveAdmin)
    {
        await using var database = await PostgresTestDatabase.CreateAsync(PostgresTestDatabase.BeforeSprint3);
        await using var db = database.CreateContext();
        if (inactiveAdmin) await AddActorAsync(db, 7, "ADMIN", false);
        await AddActorAsync(db, 8, "STAFF", true);
        var error = await Assert.ThrowsAsync<PostgresException>(() => db.Database.MigrateAsync());
        Assert.Contains("active ADMIN", error.MessageText);
        Assert.Equal(0, await ScalarAsync(db, "SELECT count(*) FROM information_schema.tables WHERE table_name = 'email_outbox'"));
        Assert.Equal(0, await ScalarAsync(db, "SELECT count(*) FROM information_schema.columns WHERE table_name = 'khach_hang' AND column_name = 'muc_canh_bao'"));
        Assert.Equal(0, await db.QuyenSet.CountAsync());
        Assert.DoesNotContain(await db.Database.GetAppliedMigrationsAsync(), m => m.EndsWith("_Sprint3EnterpriseReadiness"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Migration_SeedsAllAdminsAndPreservesExistingThreshold_WhenSqlRunsAgain(bool existingThreshold)
    {
        await using var database = await PostgresTestDatabase.CreateAsync(PostgresTestDatabase.BeforeSprint3);
        await using var db = database.CreateContext();
        await AddActorAsync(db, 3, "ADMIN", true);
        await AddActorAsync(db, 9, "ADMIN", true);
        await AddActorAsync(db, 12, "ADMIN", false);
        await AddActorAsync(db, 15, "STAFF", true);
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO khach_hang (ho_ten, so_dien_thoai, email) VALUES ('Existing customer', '0901234567', '');
            """);
        if (existingThreshold)
            await db.Database.ExecuteSqlRawAsync("""
                INSERT INTO cau_hinh_he_thong (khoa, gia_tri, phien_ban, sua_boi_id)
                VALUES ('CUSTOMER_RISK_THRESHOLD', '5'::jsonb, 4, 9);
                """);

        Assert.Contains(db.Database.GetMigrations(), m => m.EndsWith("_Sprint3EnterpriseReadiness"));
        await db.Database.MigrateAsync();
        // Replay the actual upgrade SQL, not a second implementation of its seed.
        var assembly = db.GetService<IMigrationsAssembly>();
        var migrationType = assembly.Migrations.Single(m => m.Key.EndsWith("_Sprint3EnterpriseReadiness")).Value;
        var migration = assembly.CreateMigration(migrationType, db.Database.ProviderName!);
        await using var replay = await db.Database.BeginTransactionAsync();
        foreach (var operation in migration.UpOperations.OfType<SqlOperation>())
            await db.Database.ExecuteSqlRawAsync(operation.Sql);
        await replay.CommitAsync();

        Assert.Equal(new[] { "CUSTOMER_RISK_MANAGE", "REPORT_READ" }, await db.QuyenSet.OrderBy(x => x.MaQuyen).Select(x => x.MaQuyen).ToArrayAsync());
        var grants = await db.NhanVienQuyenSet.OrderBy(x => x.NhanVienId).ThenBy(x => x.MaQuyen).ToArrayAsync();
        Assert.Equal(6, grants.Length); // Every ADMIN, including an inactive one; STAFF never receives these grants.
        Assert.Equal(new[] { 3, 3, 9, 9, 12, 12 }, grants.Select(x => x.NhanVienId));
        Assert.All(grants, x => Assert.Equal(3, x.CapBoiId));
        var threshold = await db.CauHinhHeThongSet.SingleAsync(x => x.Khoa == "CUSTOMER_RISK_THRESHOLD");
        Assert.Equal(existingThreshold ? "5" : "2", threshold.GiaTri);
        Assert.Equal(existingThreshold ? 4 : 1, threshold.PhienBan);
        Assert.Equal(existingThreshold ? 9 : 3, threshold.SuaBoiId);
        Assert.Equal("NONE", await ScalarTextAsync(db, "SELECT muc_canh_bao FROM khach_hang"));
        Assert.False(db.Database.HasPendingModelChanges());
    }

    private static async Task<string?> ScalarTextAsync(PetSpaDbContext db, string sql)
    {
        await db.Database.OpenConnectionAsync();
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = sql;
        return (string?)await command.ExecuteScalarAsync();
    }

    [Fact]
    public async Task Outbox_EnforcesDedupeAndPendingCoalescing_AndRestrictsDeletes()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        // Minimal valid booking FK graph; no email worker or SMTP is involved.
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO khach_hang (id, ho_ten, so_dien_thoai, email) VALUES (1, 'Customer', '0901234567', '');
            INSERT INTO ca_lam_viec (id, ten_ca, gio_bat_dau, gio_ket_thuc, suc_chua_pet, tran_phut, is_active)
            VALUES (1, 'Shift', '08:00', '12:00', 10, 240, true);
            INSERT INTO khung_gio_dat_lich (id, ca_lam_viec_id, ngay, mo_nhan_khach, tong_slot, slot_da_dat, tran_phut, phut_da_giu)
            VALUES (1, 1, '2026-12-11', true, 10, 0, 240, 0);
            INSERT INTO don_dat_lich (id, request_id, fingerprint, tracking_code, trang_thai, ten_nguoi_dat,
                so_dien_thoai_snapshot, email_snapshot, bat_dau_du_kien, ket_thuc_du_kien, moc_cuoi_ca,
                tong_tam_tinh, chinh_sach_snapshot, khach_hang_id, khung_gio_id)
            VALUES (1, '00000000-0000-0000-0000-000000000001', 'fixture', 'ABCDEFGH', 'PENDING', 'Customer',
                '0901234567', '', now(), now(), now(), 0, jsonb_build_object(), 1, 1);
            INSERT INTO email_outbox (loai, nguoi_nhan, don_dat_lich_id, gui_luc_som_nhat)
            VALUES ('SERVICES_CHANGED', 'test@example.invalid', 1, now());
            """);
        Assert.Equal("PENDING", await ScalarTextAsync(db, "SELECT trang_thai FROM email_outbox"));
        Assert.Equal(0, await ScalarAsync(db, "SELECT so_lan_thu FROM email_outbox"));
        Assert.Equal("{}", await ScalarTextAsync(db, "SELECT payload::text FROM email_outbox"));
        var duplicate = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync("""
            INSERT INTO email_outbox (loai, nguoi_nhan, don_dat_lich_id, gui_luc_som_nhat)
            VALUES ('SERVICES_CHANGED', 'test@example.invalid', 1, now());
            """));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, duplicate.SqlState);
        foreach (var state in new[] { "SENDING", "FAILED", "DEAD", "SENT" })
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE email_outbox SET trang_thai = {state} WHERE trang_thai = 'PENDING';
                INSERT INTO email_outbox (loai, nguoi_nhan, don_dat_lich_id, gui_luc_som_nhat)
                VALUES ('SERVICES_CHANGED', 'test@example.invalid', 1, now());
                """);
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO email_outbox (loai, nguoi_nhan, dedupe_key, gui_luc_som_nhat)
            VALUES ('TRACKING_RESEND', 'test@example.invalid', 'dedupe', now());
            INSERT INTO email_outbox (loai, nguoi_nhan, gui_luc_som_nhat)
            VALUES ('TRACKING_RESEND', 'test@example.invalid', now()), ('TRACKING_RESEND', 'test@example.invalid', now());
            """);
        var dedupe = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync("""
            INSERT INTO email_outbox (loai, nguoi_nhan, dedupe_key, gui_luc_som_nhat)
            VALUES ('TRACKING_RESEND', 'test@example.invalid', 'dedupe', now());
            """));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, dedupe.SqlState);
        var delete = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync("DELETE FROM don_dat_lich WHERE id = 1"));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, delete.SqlState);
    }

    [Theory]
    [InlineData("INSERT INTO email_outbox (loai, nguoi_nhan, gui_luc_som_nhat, trang_thai) VALUES ('TEST', 'test@example.invalid', now(), 'UNKNOWN')")]
    [InlineData("INSERT INTO khach_hang (ho_ten, so_dien_thoai, email, muc_canh_bao) VALUES ('Test', '0901234567', '', 'UNKNOWN')")]
    public async Task Schema_RejectsUnknownStates(string sql)
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var error = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(sql));
        Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
    }
}
