using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.Configuration;
using Npgsql;
using PetSpa.Api.Data;
using PetSpa.Core.Entities.Booking;
using PetSpa.Core.Entities.Notification;
using PetSpa.Tests.Infrastructure;

namespace PetSpa.Tests;

public class Sprint3SchemaMigrationTests
{
    [Fact]
    public async Task Migration_EmptyDatabase_SucceedsWithPermissionsButNoActorDependentSeed()
    {
        await using var database = await PostgresTestDatabase.CreateAsync(PostgresTestDatabase.BeforeSprint3);
        await using var db = database.CreateContext();
        await db.Database.MigrateAsync();
        Assert.Equal(0, await db.NhanVienSet.CountAsync());
        Assert.Equal(new[] { "CUSTOMER_RISK_MANAGE", "REPORT_READ" },
            await db.QuyenSet.OrderBy(x => x.MaQuyen).Select(x => x.MaQuyen).ToArrayAsync());
        Assert.Equal(0, await db.NhanVienQuyenSet.CountAsync());
        Assert.False(await db.CauHinhHeThongSet.AnyAsync(x => x.Khoa == "CUSTOMER_RISK_THRESHOLD"));
        Assert.Contains(await db.Database.GetAppliedMigrationsAsync(), m => m.EndsWith("_Sprint3EnterpriseReadiness"));
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task Migration_OnlyInactiveAdmins_SeedsGrantsAndThresholdWithLowestIdActor()
    {
        await using var database = await PostgresTestDatabase.CreateAsync(PostgresTestDatabase.BeforeSprint3);
        await using var db = database.CreateContext();
        await AddActorAsync(db, 7, "ADMIN", false);
        await AddActorAsync(db, 11, "ADMIN", false);
        await AddActorAsync(db, 1, "STAFF", true);
        await db.Database.MigrateAsync();
        var grants = await db.NhanVienQuyenSet.OrderBy(x => x.NhanVienId).ToArrayAsync();
        Assert.Equal(new[] { 7, 7, 11, 11 }, grants.Select(x => x.NhanVienId));
        Assert.All(grants, x => Assert.Equal(7, x.CapBoiId));
        var threshold = await db.CauHinhHeThongSet.SingleAsync(x => x.Khoa == "CUSTOMER_RISK_THRESHOLD");
        Assert.Equal("2", threshold.GiaTri);
        Assert.Equal(7, threshold.SuaBoiId);
    }

    [Fact]
    public async Task StagingBootstrap_AfterLatestMigration_CreatesAdminAndCompletesSeed()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        using (var host = SeedApplicationFactory.Create(database.ConnectionString,
                   SeedApplicationFactory.NewPassword(), environment: "Staging").WithWebHostBuilder(builder =>
                   builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                       new Dictionary<string, string?> { ["DepositExpiry:BackgroundEnabled"] = "false" }))))
            _ = host.Services;
        await using var db = database.CreateContext();
        var admin = await db.NhanVienSet.SingleAsync(x => x.IsActive && x.VaiTro == PetSpa.Core.Enums.Role.ADMIN);
        Assert.Equal("2", (await db.CauHinhHeThongSet.SingleAsync(x => x.Khoa == "CUSTOMER_RISK_THRESHOLD")).GiaTri);
        Assert.Equal(26, await db.QuyenSet.CountAsync());
        Assert.Equal(26, await db.NhanVienQuyenSet.CountAsync(x => x.NhanVienId == admin.Id));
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
    public async Task Migration_SeedsAllAdminsAndPreservesExistingThreshold_WhenSqlRunsAgain(bool existingThreshold)
    {
        await using var database = await PostgresTestDatabase.CreateAsync(PostgresTestDatabase.BeforeSprint3);
        await using var db = database.CreateContext();
        await AddActorAsync(db, 1, "ADMIN", false);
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
        Assert.Equal(8, grants.Length); // Every ADMIN, including an inactive one; STAFF never receives these grants.
        Assert.Equal(new[] { 1, 1, 3, 3, 9, 9, 12, 12 }, grants.Select(x => x.NhanVienId));
        Assert.All(grants, x => Assert.Equal(3, x.CapBoiId));
        var threshold = await db.CauHinhHeThongSet.SingleAsync(x => x.Khoa == "CUSTOMER_RISK_THRESHOLD");
        Assert.Equal(existingThreshold ? "5" : "2", threshold.GiaTri);
        Assert.Equal(existingThreshold ? 4 : 1, threshold.PhienBan);
        Assert.Equal(existingThreshold ? 9 : 3, threshold.SuaBoiId);
        Assert.Equal("NONE", await ScalarTextAsync(db, "SELECT muc_canh_bao FROM khach_hang"));
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task Migration_ReplayedSeed_PreservesExistingGrantActorAndTimestamp()
    {
        await using var database = await PostgresTestDatabase.CreateAsync(PostgresTestDatabase.BeforeSprint3);
        await using var db = database.CreateContext();
        await AddActorAsync(db, 3, "ADMIN", true);
        await AddActorAsync(db, 9, "ADMIN", true);
        await db.Database.MigrateAsync();

        // Seed selects actor 3 and now(); preserve a deliberately different audit history.
        var originalTimestamp = new DateTimeOffset(2025, 1, 2, 3, 4, 5, TimeSpan.Zero);
        var grant = await db.NhanVienQuyenSet.SingleAsync(x => x.NhanVienId == 9 && x.MaQuyen == "REPORT_READ");
        grant.CapBoiId = 9;
        grant.CapAt = originalTimestamp;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var assembly = db.GetService<IMigrationsAssembly>();
        var type = assembly.Migrations.Single(m => m.Key.EndsWith("_Sprint3EnterpriseReadiness")).Value;
        var migration = assembly.CreateMigration(type, db.Database.ProviderName!);
        await using var replay = await db.Database.BeginTransactionAsync();
        foreach (var operation in migration.UpOperations.OfType<SqlOperation>())
            await db.Database.ExecuteSqlRawAsync(operation.Sql);
        await replay.CommitAsync();

        var preserved = await db.NhanVienQuyenSet.AsNoTracking()
            .SingleAsync(x => x.NhanVienId == 9 && x.MaQuyen == "REPORT_READ");
        Assert.Equal(9, preserved.CapBoiId);
        Assert.Equal(originalTimestamp, preserved.CapAt);
        Assert.Equal(4, await db.NhanVienQuyenSet.CountAsync());
    }

    private static async Task<string?> ScalarTextAsync(PetSpaDbContext db, string sql)
    {
        await db.Database.OpenConnectionAsync();
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = sql;
        return (string?)await command.ExecuteScalarAsync();
    }

    [Fact]
    public async Task HotelDayStayMigration_UpDownUp_KeepsExistingBookingAndPrices()
    {
        await using var database = await PostgresTestDatabase.CreateAsync(PostgresTestDatabase.BeforeHotelDayStay);
        await using var db = database.CreateContext();
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO khach_hang (id, ho_ten, so_dien_thoai, email) VALUES (1, 'Customer', '0901234567', '');
            INSERT INTO thu_cung (id, khach_hang_id, ten_thu_cung, loai_pet, can_nang) VALUES (1, 1, 'Pet', 'CHO', 4.5);
            INSERT INTO loai_phong (id, ten_phong, gia_moi_dem, so_luong_phong, is_active) VALUES (1, 'Room', 250000, 5, true);
            INSERT INTO ca_lam_viec (id, ten_ca, gio_bat_dau, gio_ket_thuc, suc_chua_pet, tran_phut, is_active)
            VALUES (1, 'Shift', '08:00', '12:00', 10, 240, true);
            INSERT INTO khung_gio_dat_lich (id, ca_lam_viec_id, ngay, mo_nhan_khach, tong_slot, slot_da_dat, tran_phut, phut_da_giu)
            VALUES (1, 1, '2026-12-11', true, 10, 0, 240, 0), (2, 1, '2026-12-13', true, 10, 0, 240, 0);
            INSERT INTO don_dat_lich (id, request_id, fingerprint, tracking_code, trang_thai, ten_nguoi_dat,
                so_dien_thoai_snapshot, email_snapshot, bat_dau_du_kien, ket_thuc_du_kien, moc_cuoi_ca,
                tong_tam_tinh, chinh_sach_snapshot, khach_hang_id, khung_gio_id)
            VALUES (1, '00000000-0000-0000-0000-000000000001', 'fixture', 'ABCDEFGH', 'CONFIRMED', 'Customer',
                '0901234567', '', '2026-12-11T08:00:00+07', '2026-12-13T12:00:00+07', '2026-12-11T12:00:00+07',
                500000, jsonb_build_object('cocHotel', true), 1, 1);
            INSERT INTO chi_tiet_don (id, don_dat_lich_id, thu_cung_id, ten_pet_snapshot, can_nang_khai_bao, nhan_som,
                loai_phong_id, gia_phong_cam_ket, so_dem_chot)
            VALUES (1, 1, 1, 'Pet', 4.5, false, 1, 250000, 2);
            """);
        const string newColumns = """
            SELECT count(*) FROM information_schema.columns WHERE table_schema = 'public'
              AND (table_name, column_name) IN (('don_dat_lich', 'ca_tra_id'),
                ('chi_tiet_don', 'phi_cham_soc_moi_dem'), ('chi_tiet_don', 'viec_cham_soc'))
            """;
        // Every pre-existing column of the old rows, minus the three new ones.
        const string oldRows = """
            SELECT ((to_jsonb(d) - 'ca_tra_id')::text || (to_jsonb(c) - 'phi_cham_soc_moi_dem' - 'viec_cham_soc')::text)
            FROM don_dat_lich d JOIN chi_tiet_don c ON c.don_dat_lich_id = d.id
            """;
        var before = await ScalarTextAsync(db, oldRows);
        Assert.Equal(0, await ScalarAsync(db, newColumns));
        var migrator = db.GetService<IMigrator>();

        await migrator.MigrateAsync();
        Assert.Equal(3, await ScalarAsync(db, newColumns));
        Assert.Equal(1, await ScalarAsync(db, """
            SELECT count(*) FROM don_dat_lich d JOIN chi_tiet_don c ON c.don_dat_lich_id = d.id
            WHERE d.ca_tra_id IS NULL AND c.phi_cham_soc_moi_dem IS NULL AND c.viec_cham_soc IS NULL
            """));
        Assert.Equal(before, await ScalarTextAsync(db, oldRows));
        Assert.False(db.Database.HasPendingModelChanges());

        await db.Database.ExecuteSqlRawAsync("""
            UPDATE don_dat_lich SET ca_tra_id = 2;
            UPDATE chi_tiet_don SET phi_cham_soc_moi_dem = 50000, viec_cham_soc = jsonb_build_object('viec', jsonb_build_array('AN_RIENG'));
            """);
        var missingShift = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlRawAsync("UPDATE don_dat_lich SET ca_tra_id = 999"));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, missingShift.SqlState);
        var usedShift = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlRawAsync("DELETE FROM khung_gio_dat_lich WHERE id = 2"));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, usedShift.SqlState);
        var negativeFee = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlRawAsync("UPDATE chi_tiet_don SET phi_cham_soc_moi_dem = -1"));
        Assert.Equal(PostgresErrorCodes.CheckViolation, negativeFee.SqlState);

        await migrator.MigrateAsync(PostgresTestDatabase.BeforeHotelDayStay);
        Assert.Equal(0, await ScalarAsync(db, newColumns));
        Assert.Equal(before, await ScalarTextAsync(db, oldRows));

        await migrator.MigrateAsync();
        Assert.Equal(3, await ScalarAsync(db, newColumns));
        Assert.Equal(before, await ScalarTextAsync(db, oldRows));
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
    [InlineData("PENDING")]
    [InlineData("SENDING")]
    [InlineData("SENT")]
    [InlineData("FAILED")]
    [InlineData("DEAD")]
    public async Task OutboxStatus_EnumRoundTripsAsExistingDatabaseString(string expected)
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var property = typeof(EmailOutbox).GetProperty(nameof(EmailOutbox.TrangThai))!;
        Assert.True(property.PropertyType.IsEnum);
        var row = new EmailOutbox { Loai = "TRACKING_RESEND", NguoiNhan = "test@example.invalid", GuiLucSomNhat = DateTimeOffset.UtcNow };
        property.SetValue(row, Enum.Parse(property.PropertyType, expected));
        db.EmailOutboxSet.Add(row);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        Assert.Equal(expected, (await db.EmailOutboxSet.SingleAsync()).TrangThai.ToString());
        Assert.Equal(expected, await ScalarTextAsync(db, "SELECT trang_thai FROM email_outbox"));
    }

    [Theory]
    [InlineData("NONE")]
    [InlineData("WARNING")]
    [InlineData("BLOCKED")]
    public async Task CustomerRiskLevel_EnumRoundTripsAsExistingDatabaseString(string expected)
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var property = typeof(KhachHang).GetProperty(nameof(KhachHang.MucCanhBao))!;
        Assert.True(property.PropertyType.IsEnum);
        var row = new KhachHang { HoTen = "Customer", SoDienThoai = "0901234567", Email = "" };
        property.SetValue(row, Enum.Parse(property.PropertyType, expected));
        db.KhachHangSet.Add(row);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        Assert.Equal(expected, (await db.KhachHangSet.SingleAsync()).MucCanhBao.ToString());
        Assert.Equal(expected, await ScalarTextAsync(db, "SELECT muc_canh_bao FROM khach_hang"));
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
