using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Data.Common;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using PetSpa.Api.Data;
using PetSpa.Api.Services.Identity;
using PetSpa.Core.DTOs.Billing;
using PetSpa.Core.Entities.Billing;
using PetSpa.Core.Entities.Identity;
using PetSpa.Core.Enums;
using PetSpa.Tests.Foundation;

namespace PetSpa.Tests.Billing;

internal static class CatalogPostgresSupport
{
    public static readonly System.Text.Json.JsonSerializerOptions Json = new(System.Text.Json.JsonSerializerDefaults.Web) { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };
    public static readonly long CompositionKey = BinaryPrimitives.ReadInt64BigEndian(
        SHA256.HashData(Encoding.UTF8.GetBytes("catalog-admin:composition:v1")));
    public static readonly TimeSpan Deadline = TimeSpan.FromSeconds(20);
    public enum BarrierMode { BeforeComponentServiceRead, BeforeCompositionLock, HoldCompositionLock }

    internal sealed class Gate
    {
        public TaskCompletionSource BothArrived { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource HolderGranted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource WaiterSent { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public ConcurrentDictionary<string, int> Arrivals { get; } = new();
        public int HolderPid { get; set; }
        public int WaiterPid { get; set; }
        public int WaiterProtectedQueries;
        public bool Armed { get; set; } = true;
        public void Disarm() { Armed = false; Release.TrySetResult(); }
    }

    internal sealed class CatalogBarrier(Gate gate, string label, BarrierMode mode, bool holder = false) : DbCommandInterceptor
    {
        private bool waitingForLock;
        private static bool IsComposition(DbCommand command) => command.CommandText.Contains("pg_advisory_xact_lock", StringComparison.Ordinal)
            && command.Parameters.Cast<DbParameter>().Any(p => p.Value is long value && value == CompositionKey);
        private async Task ArriveAsync(DbCommand command, CancellationToken ct)
        {
            gate.Arrivals.TryAdd(label, ((NpgsqlConnection)command.Connection!).ProcessID);
            if (gate.Arrivals.Count == 2) gate.BothArrived.TrySetResult();
            await gate.Release.Task.WaitAsync(Deadline, ct);
        }
        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (!gate.Armed) return result;
            if (waitingForLock && (command.CommandText.Contains("FROM combo AS", StringComparison.Ordinal)
                || command.CommandText.Contains("FROM dich_vu AS", StringComparison.Ordinal)))
                Interlocked.Increment(ref gate.WaiterProtectedQueries);
            if (mode == BarrierMode.BeforeComponentServiceRead
                && command.CommandText.Contains("FROM dich_vu AS", StringComparison.Ordinal)
                && command.CommandText.Contains("ANY", StringComparison.Ordinal))
                await ArriveAsync(command, cancellationToken);
            return result;
        }
        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (!gate.Armed || !IsComposition(command)) return result;
            if (mode == BarrierMode.BeforeCompositionLock) await ArriveAsync(command, cancellationToken);
            if (mode == BarrierMode.HoldCompositionLock && !holder)
            {
                gate.WaiterPid = ((NpgsqlConnection)command.Connection!).ProcessID;
                waitingForLock = true;
                gate.WaiterSent.TrySetResult(); // do not block: the SQL must reach PostgreSQL
            }
            return result;
        }
        public override async ValueTask<int> NonQueryExecutedAsync(DbCommand command, CommandExecutedEventData eventData,
            int result, CancellationToken cancellationToken = default)
        {
            if (!gate.Armed || !IsComposition(command)) return result;
            waitingForLock = false;
            if (mode == BarrierMode.HoldCompositionLock && holder)
            {
                gate.HolderPid = ((NpgsqlConnection)command.Connection!).ProcessID;
                gate.HolderGranted.TrySetResult();
                await gate.Release.Task.WaitAsync(Deadline, cancellationToken);
            }
            return result;
        }
    }

    public static WebApplicationFactory<Program> WithBarrier(FoundationFixture fixture, CatalogBarrier barrier) =>
        fixture.Host.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddDbContext<PetSpaDbContext>(options => options.AddInterceptors(barrier))));

    public static async Task<HttpClient> ClientAsync(FoundationFixture fixture, WebApplicationFactory<Program> host, int? actorId = null)
    {
        await using var db = fixture.Database.CreateContext();
        var actor = actorId.HasValue ? await db.NhanVienSet.SingleAsync(x => x.Id == actorId)
            : await db.NhanVienSet.SingleAsync(x => x.TenDangNhap == "admin");
        using var scope = fixture.Host.Services.CreateScope();
        var token = scope.ServiceProvider.GetRequiredService<ITokenService>().GenerateToken(actor).Token;
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    public static List<SizePriceInput> Prices() => Enum.GetValues<SizeBand>()
        .Select(band => new SizePriceInput { MaSize = band.ToString(), DonGia = 100000m + (int)band * 50000m }).ToList();

    public static async Task<(int A, int B, int C, int Combo, int SecondActor)> SeedAsync(FoundationFixture fixture, bool comboActive = true)
    {
        await using var db = fixture.Database.CreateContext();
        var admin = await db.NhanVienSet.SingleAsync(x => x.TenDangNhap == "admin");
        var actor = new NhanVien { TenDangNhap = "catalog_second", TenNhanVien = "Second admin", VaiTro = Role.ADMIN, IsActive = true };
        var services = new[] { "Composition A", "Composition B", "Composition C" }.Select(name => new DichVu
        { TenDichVu = name, IsActive = true, ThoiLuongPhut = 60, LoaiDichVu = "SPA" }).ToArray();
        db.NhanVienSet.Add(actor);
        db.DichVuSet.AddRange(services);
        await db.SaveChangesAsync();
        db.NhanVienQuyenSet.Add(new NhanVienQuyen { NhanVienId = actor.Id, MaQuyen = "SYSTEM_CONFIG", CapBoiId = admin.Id });
        var combo = new Combo { TenCombo = "Composition fixture", IsActive = comboActive };
        combo.ChiTietComboComboItems.Add(new ChiTietCombo { DichVuId = services[0].Id });
        foreach (var size in await db.HeSoCanNangSet.ToListAsync())
        {
            combo.BangGiaSizeComboItems.Add(new BangGiaSize { SizeId = size.Id, DonGia = 100000m });
            foreach (var service in services) service.BangGiaSizeDichVuItems.Add(new BangGiaSize { SizeId = size.Id, DonGia = 150000m });
        }
        db.ComboSet.Add(combo);
        await db.SaveChangesAsync();
        return (services[0].Id, services[1].Id, services[2].Id, combo.Id, actor.Id);
    }

    public static async Task WaitForCompositionLockWaiterAsync(string connectionString, long key, int holderPid, int waiterPid, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand("""
            SELECT EXISTS (
                SELECT 1 FROM pg_locks h JOIN pg_locks w
                  ON h.database = w.database AND h.classid = w.classid AND h.objid = w.objid AND h.objsubid = w.objsubid
                WHERE h.locktype = 'advisory' AND w.locktype = 'advisory'
                  AND h.database = (SELECT oid FROM pg_database WHERE datname = current_database())
                  AND h.classid::bigint = $1 AND h.objid::bigint = $2 AND h.objsubid = 1
                  AND h.pid = $3 AND h.granted AND w.pid = $4 AND NOT w.granted)
            """, connection);
        command.Parameters.AddWithValue((long)(uint)((ulong)key >> 32));
        command.Parameters.AddWithValue((long)(uint)key);
        command.Parameters.AddWithValue(holderPid);
        command.Parameters.AddWithValue(waiterPid);
        while (!(bool)(await command.ExecuteScalarAsync(ct))!) await Task.Delay(20, ct);
    }
}
