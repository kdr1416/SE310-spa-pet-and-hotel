using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace PetSpa.Api.Data.Seeding;

public static class DemoScheduleCommand
{
    public static async Task<int> RunAsync(IConfiguration config, string environment, string[] args,
        DateTimeOffset now, TextWriter output, CancellationToken ct = default)
    {
        var local = TimeZoneInfo.ConvertTimeBySystemTimeZoneId(now, "Asia/Ho_Chi_Minh");
        var today = DateOnly.FromDateTime(local.DateTime);
        var start = today;
        var days = 7;
        var seen = new HashSet<string>();
        for (var i = 0; i < args.Length; i++)
        {
            var key = args[i];
            if (!seen.Add(key)) return Usage(output);
            switch (key)
            {
                case "--apply": break;
                case "--days" when ++i < args.Length && int.TryParse(args[i], NumberStyles.None,
                    CultureInfo.InvariantCulture, out days) && days is >= 1 and <= 31: break;
                case "--start-date" when ++i < args.Length && DateOnly.TryParseExact(args[i], "yyyy-MM-dd",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out start) && start >= today: break;
                default: return Usage(output);
            }
        }
        if (start.DayNumber > DateOnly.MaxValue.DayNumber - days + 1) return Usage(output);

        try
        {
            var connection = new NpgsqlConnectionStringBuilder(config.GetConnectionString("DefaultConnection"));
            if (config.GetValue<bool>("SeedData:Enabled") || config.GetValue<bool>("CatalogSeed:Enabled")
                || !Allowed(connection, environment, config))
            {
                output.WriteLine("CONFIG: Kiểm tra môi trường, database demo và tắt cả hai cờ seed khởi động.");
                return 1;
            }

            await using var db = new PetSpaDbContext(new DbContextOptionsBuilder<PetSpaDbContext>()
                .UseNpgsql(connection.ConnectionString).Options);
            if ((await db.Database.GetPendingMigrationsAsync(ct)).Any())
            {
                output.WriteLine("SCHEMA: Database chưa đủ migration. Dừng để người vận hành kiểm tra.");
                return 1;
            }

            return await new DemoScheduleSeeder(db).PrepareAsync(start, days, seen.Contains("--apply"),
                local, output, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Provider exceptions may include connection details. Never echo them to the operator.
            output.WriteLine($"ERROR: {ex.GetType().Name}. Kiểm tra cấu hình và chạy preview lại.");
            return 1;
        }
    }

    private static bool Allowed(NpgsqlConnectionStringBuilder connection, string environment, IConfiguration config)
    {
        var name = connection.Database;
        var host = connection.Host;
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(host) || host.Contains(',')) return false;
        if (environment is "Development" or "Testing")
            return host is "localhost" or "127.0.0.1" or "::1" &&
                (name.StartsWith("petspa_demo_", StringComparison.Ordinal) ||
                 environment == "Testing" && name.StartsWith("petspa_test_", StringComparison.Ordinal));

        return environment == "Staging" && host == config["DemoSchedule:AllowedHost"]
            && name == config["DemoSchedule:AllowedDatabase"] && connection.Port == config.GetValue<int>("DemoSchedule:AllowedPort")
            && connection.SslMode is SslMode.Require or SslMode.VerifyCA or SslMode.VerifyFull;
    }

    private static int Usage(TextWriter output)
    {
        output.WriteLine("USAGE: prepare-demo [--start-date yyyy-MM-dd] [--days 1..31] [--apply]");
        return 1;
    }
}
