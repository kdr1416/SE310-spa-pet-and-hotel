using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using PetSpa.Api.Data;
using PetSpa.Api.Services.Billing;
using PetSpa.Api.Services.Identity;
using PetSpa.Api.Services.Storage;
using PetSpa.Core.Entities.Identity;
using PetSpa.Core.Entities.Scheduling;
using PetSpa.Core.Enums;
using PetSpa.Core.Interfaces.Billing;
using PetSpa.Tests.Care;
using PetSpa.Tests.Infrastructure;
using Xunit.Abstractions;

namespace PetSpa.Tests.Demo;

/// <summary>
/// Builds a demo database by replaying about six weeks of salon work through the real API with a movable clock,
/// so every price, deposit, slot counter and audit row comes from production code.
/// Runs only when PETSPA_DEMO_DATABASE is set; use scripts/demo-data.sh.
/// </summary>
public sealed class DemoDataGenerator(ITestOutputHelper output)
{
    private const int HistoryDays = 42, FutureDays = 21;
    private static readonly TimeSpan Hcm = TimeSpan.FromHours(7);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };

    private readonly Random _random = new(20261229);
    private readonly PriorityQueue<IAsyncEnumerator<DateTimeOffset>, (DateTimeOffset, int)> _queue = new();
    private readonly Dictionary<(DateOnly, int), List<int>> _duty = [];
    private readonly Dictionary<int, HttpClient> _staff = [];
    private readonly Dictionary<(DateOnly, int), int> _slots = [];
    private readonly Dictionary<string, int> _skipped = [];
    private CareTestSupport.Clock _clock = null!;
    private WebApplicationFactory<Program> _factory = null!;
    private Func<PetSpaDbContext> _db = null!;
    private HttpClient _admin = null!, _desk = null!, _guest = null!;
    private Shift[] _shifts = [];
    private List<Customer> _customers = [];
    private Dictionary<string, int> _services = [], _combos = [], _rooms = [];
    private DateTimeOffset _now;
    private int _sequence, _nextPet, _nextGuest;

    private sealed record Shift(int Id, TimeOnly Start, TimeOnly End);

    private sealed class Pet(string name, string species, string breed, string coat, decimal weight, string? allergy = null)
    {
        public string Name => name; public string Species => species; public string Breed => breed;
        public string Coat => coat; public decimal Weight => weight; public string? Allergy => allergy;
        public int? Id { get; set; }
    }

    private sealed class Customer(string name, string phone, string email, params Pet[] pets)
    {
        public string Name => name; public string Phone => phone; public string Email => email; public Pet[] Pets => pets;
        public int? Id { get; set; }
        public HashSet<DateOnly> Busy { get; } = [];
    }

    private sealed record Booking(int Id, string Code, int[] PetIds, int? DepositId, decimal DepositAmount);

    [Fact]
    public async Task Generate()
    {
        var name = Environment.GetEnvironmentVariable("PETSPA_DEMO_DATABASE");
        if (string.IsNullOrWhiteSpace(name)) return;
        Assert.Matches("^petspa_demo_[a-z0-9_]+$", name);
        _now = DateTimeOffset.Parse(Environment.GetEnvironmentVariable("PETSPA_DEMO_NOW")
            ?? throw new InvalidOperationException("Set PETSPA_DEMO_NOW, for example 2026-12-29T14:30:00+07:00."),
            System.Globalization.CultureInfo.InvariantCulture).ToOffset(Hcm);

        var connection = await CreateDatabaseAsync(name);
        _db = () => new PetSpaDbContext(new DbContextOptionsBuilder<PetSpaDbContext>().UseNpgsql(connection)
            .AddInterceptors(new ClockStamps(_clock)).Options);
        var first = DateOnly.FromDateTime(_now.DateTime).AddDays(-HistoryDays);
        _clock = new CareTestSupport.Clock(At(first, 8).AddDays(-7).ToUniversalTime());
        await using (var db = _db()) await db.Database.MigrateAsync();

        await using var root = new PostgresWebApplicationFactory(connection);
        await using var factory = _factory = CreateHost(root, first);
        await PrepareAsync(first);
        PlanRandomVisits(first);
        PlanScriptedVisits();
        await RunAsync();
        await FinishAsync();
        await VerifyAsync();
    }

    // ---- set-up ----------------------------------------------------------------------------------------------

    private static async Task<string> CreateDatabaseAsync(string name)
    {
        var server = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("PETSPA_TEST_POSTGRES")
            ?? throw new InvalidOperationException("Set PETSPA_TEST_POSTGRES; see backend/README.md."));
        Assert.Contains(server.Host, new[] { "localhost", "127.0.0.1", "::1" });
        await using var admin = new NpgsqlConnection(server.ConnectionString);
        await admin.OpenAsync();
        // Fails when the database exists: an old demo set is never overwritten silently.
        await using var create = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", admin);
        await create.ExecuteNonQueryAsync();
        server.Database = name;
        return server.ConnectionString;
    }

    private WebApplicationFactory<Program> CreateHost(PostgresWebApplicationFactory root, DateOnly first) =>
        root.WithWebHostBuilder(builder =>
        {
            string Password(string key) => Environment.GetEnvironmentVariable($"SeedData__{key}") is { Length: > 0 } value
                ? value : SeedApplicationFactory.NewPassword();
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["SeedData:Enabled"] = "true",
                ["SeedData:Date"] = first.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                ["SeedData:AdminPassword"] = Password("AdminPassword"),
                ["SeedData:Staff1Password"] = Password("Staff1Password"),
                ["SeedData:Staff2Password"] = Password("Staff2Password"),
                ["RateLimiting:PublicBooking:PermitLimit"] = "100000"
            }));
            builder.ConfigureTestServices(services =>
            {
                services.Replace(ServiceDescriptor.Singleton<TimeProvider>(_clock));
                services.Replace(ServiceDescriptor.Singleton<IFileStorageService>(new PhotoPool()));
                services.ConfigureDbContext<PetSpaDbContext>(options => options.AddInterceptors(new ClockStamps(_clock)));
            });
        });

    private async Task PrepareAsync(DateOnly first)
    {
        _guest = _factory.CreateClient();
        await using var db = _db();
        var admin = await db.NhanVienSet.SingleAsync(x => x.TenDangNhap == "admin");
        var desk = await db.NhanVienSet.Include(x => x.NhanVienQuyenNhanVienItems).SingleAsync(x => x.TenDangNhap == "staff1");
        var groomer = await db.NhanVienSet.Include(x => x.NhanVienQuyenNhanVienItems).SingleAsync(x => x.TenDangNhap == "staff2");
        desk.TenNhanVien = "Lê Thu Hà";
        groomer.TenNhanVien = "Trần Quốc Bảo";

        // The extra accounts share the password of the seeded account with the same job.
        NhanVien Clone(NhanVien source, string login, string name) => db.NhanVienSet.Add(new NhanVien
        {
            TenDangNhap = login, TenNhanVien = name, VaiTro = Role.STAFF, IsActive = true, MatKhauHash = source.MatKhauHash,
            NhanVienQuyenNhanVienItems = source.NhanVienQuyenNhanVienItems.Select(x => new NhanVienQuyen
            { MaQuyen = x.MaQuyen, CapBoiId = admin.Id, CapAt = _clock.UtcNow }).ToList()
        }).Entity;
        var desk2 = Clone(desk, "staff3", "Phạm Ngọc Mai");
        NhanVien[] groomers = [groomer, Clone(groomer, "staff4", "Võ Thanh Trúc"),
            Clone(groomer, "staff5", "Đặng Hoàng Long"), Clone(groomer, "staff6", "Bùi Khánh Vy")];
        await db.SaveChangesAsync();

        var settings = await db.CauHinhHeThongSet.SingleAsync(x => x.Khoa == "EXTENSION_SETTINGS");
        settings.GiaTri = "{\"otpEmail\":false,\"cocHotel\":true,\"giuCho\":true}";
        var shifts = await db.CaLamViecSet.OrderBy(x => x.GioBatDau).ToListAsync();
        foreach (var shift in shifts) shift.TranPhut = 720; // Four groomers share a shift, so 240 minutes would cap it too early.
        _shifts = shifts.Select(x => new Shift(x.Id, x.GioBatDau, x.GioKetThuc)).ToArray();

        var today = DateOnly.FromDateTime(_now.DateTime);
        var slots = (await db.KhungGioDatLichSet.ToListAsync()).ToDictionary(x => (x.Ngay, x.CaLamViecId));
        var taken = (await db.DangKyCaSet.ToListAsync()).Select(x => (x.NhanVienId, x.Ngay, x.CaLamViecId)).ToHashSet();
        for (var week = first; week <= today.AddDays(FutureDays); week = week.AddDays(7))
        {
            var window = new DotDangKyCa { TuNgay = week, DenNgay = week.AddDays(6), TaoBoiId = admin.Id,
                MoAt = At(week.AddDays(-10), 8).ToUniversalTime(), DongAt = At(week.AddDays(-4), 20).ToUniversalTime() };
            for (var day = week; day <= window.DenNgay; day = day.AddDays(1))
                foreach (var shift in shifts)
                {
                    if (!slots.ContainsKey((day, shift.Id)))
                        db.KhungGioDatLichSet.Add(slots[(day, shift.Id)] = new KhungGioDatLich
                        { Ngay = day, CaLamViecId = shift.Id, MoNhanKhach = true, TongSlot = shift.SucChuaPet });
                    slots[(day, shift.Id)].TranPhut = shift.TranPhut;
                    var team = groomers.Where((_, i) => (int)day.DayOfWeek != i + 1) // One weekday off each, Monday to Thursday.
                        .Append(shift == shifts[0] ? desk : desk2);
                    foreach (var person in team)
                    {
                        if (person != desk && person != desk2)
                            (_duty.TryGetValue((day, shift.Id), out var list) ? list : _duty[(day, shift.Id)] = []).Add(person.Id);
                        if (taken.Add((person.Id, day, shift.Id)))
                            db.DangKyCaSet.Add(new DangKyCa { Ngay = day, CaLamViecId = shift.Id, Dot = window, NhanVienId = person.Id,
                                TrangThai = ShiftRegistrationState.APPROVED, DuyetAt = window.DongAt, DuyetBoiId = admin.Id });
                    }
                }
        }
        await db.SaveChangesAsync();
        foreach (var (key, slot) in slots) _slots[key] = slot.Id;

        HttpClient Client(NhanVien person)
        {
            using var scope = _factory.Services.CreateScope();
            var client = _factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                scope.ServiceProvider.GetRequiredService<ITokenService>().GenerateToken(person).Token);
            return client;
        }
        _admin = Client(admin);
        _desk = Client(desk);
        foreach (var person in groomers) _staff[person.Id] = Client(person);

        await AddServiceAsync("Cắt và mài móng", "SPA_BASIC", 15, "Cắt, mài móng và vệ sinh kẽ chân.", 50, 60, 70, 80);
        await AddServiceAsync("Ủ dưỡng lông", "SPA_BASIC", 45, "Ủ dưỡng chất, giảm rụng và làm mềm lông.", 120, 160, 200, 250);
        _services = await db.DichVuSet.ToDictionaryAsync(x => x.TenDichVu, x => x.Id);
        await SendAsync(_admin, HttpMethod.Post, "/api/admin/combos", new
        {
            requestId = Guid.NewGuid(), tenCombo = "Combo Thư Giãn", moTa = "Tắm sấy, ủ dưỡng lông và chăm sóc móng.",
            maDichVu = new[] { _services["Tắm sấy vệ sinh"], _services["Ủ dưỡng lông"], _services["Cắt và mài móng"] },
            bangGia = Prices(280, 370, 460, 560), dangHoatDong = true
        });
        _combos = await db.ComboSet.ToDictionaryAsync(x => x.TenCombo, x => x.Id);
        _rooms = await db.LoaiPhongSet.ToDictionaryAsync(x => x.TenPhong, x => x.Id);
        _customers = BuildCustomers();
    }

    private Task<JsonNode> AddServiceAsync(string name, string type, int minutes, string note, params int[] prices) =>
        SendAsync(_admin, HttpMethod.Post, "/api/admin/services", new
        {
            requestId = Guid.NewGuid(), tenDichVu = name, loaiDichVu = type, thoiLuongPhut = minutes, yeuCauTiemChung = false,
            moTa = note, bangGia = Prices(prices), dangHoatDong = true
        });

    private static object[] Prices(params int[] thousands) =>
        new[] { "S", "M", "L", "XL" }.Select((size, i) => (object)new { maSize = size, donGia = thousands[i] * 1000m }).ToArray();

    private List<Customer> BuildCustomers()
    {
        string[] names =
        [
            "Nguyễn Thị Minh Anh", "Trần Gia Huy", "Lê Hoàng Nam", "Phạm Thảo Vy", "Hoàng Đức Thịnh", "Vũ Khánh Linh",
            "Đỗ Quang Vinh", "Bùi Phương Thảo", "Đặng Tuấn Kiệt", "Ngô Bảo Châu", "Dương Mỹ Duyên", "Lý Hải Đăng",
            "Phan Thanh Tâm", "Trịnh Quỳnh Như", "Đinh Công Minh", "Mai Thùy Dung", "Hồ Anh Khoa", "Cao Ngọc Hân",
            "Tạ Đình Phúc", "Lương Bích Ngọc", "Châu Nhật Minh", "Huỳnh Kim Ngân", "Tô Việt Hưng", "Võ Hồng Nhung",
            "Nguyễn Hữu Phước", "Trần Diệu Hiền", "Lê Trọng Nghĩa", "Phạm Tường Vi", "Hoàng Yến Nhi", "Vũ Minh Quân",
            "Đỗ Cẩm Tú", "Bùi Xuân Trường", "Đặng Thu Trang", "Ngô Chí Thanh", "Dương Hoài An", "Lý Mỹ Tâm",
            "Phan Quốc Đạt", "Trịnh Hà My", "Đinh Thanh Tùng", "Mai Lan Hương", "Hồ Sỹ Nguyên", "Cao Thanh Trúc"
        ];
        return names.Select((name, i) => new Customer(name, $"0900{100100 + i * 137}", $"khach{i + 1:00}@example.com",
            i % 3 == 0 ? [NextPet(), NextPet()] : [NextPet()])).ToList();
    }

    private Pet NextPet()
    {
        // Weights cover all four size bands for dogs and the realistic bands for cats.
        (string Breed, string Species, string Coat, decimal Weight)[] kinds =
        [
            ("Poodle Toy", "CHO", "Lông xoăn", 3.6m), ("Mèo Anh lông ngắn", "MEO", "Lông ngắn", 4.4m), ("Corgi", "CHO", "Lông ngắn dày", 12.5m),
            ("Golden Retriever", "CHO", "Lông dài", 29.5m), ("Mèo Ba Tư", "MEO", "Lông dài", 4.1m), ("Phốc sóc", "CHO", "Lông dài", 2.9m),
            ("Shiba Inu", "CHO", "Lông hai lớp", 10.2m), ("Husky", "CHO", "Lông hai lớp", 23.4m), ("Mèo ta", "MEO", "Lông ngắn", 3.8m),
            ("Samoyed", "CHO", "Lông dài", 22.6m), ("Mèo Maine Coon", "MEO", "Lông dài", 7.8m), ("Shih Tzu", "CHO", "Lông dài", 5.8m),
            ("Labrador", "CHO", "Lông ngắn", 31.0m), ("Mèo Munchkin", "MEO", "Lông ngắn", 3.2m), ("Schnauzer", "CHO", "Lông cứng", 7.4m),
            ("Border Collie", "CHO", "Lông dài", 18.7m), ("Mèo Ragdoll", "MEO", "Lông dài", 6.3m), ("Pug", "CHO", "Lông ngắn", 8.6m),
            ("Alaska", "CHO", "Lông hai lớp", 38.0m), ("Chihuahua", "CHO", "Lông ngắn", 2.3m), ("Beagle", "CHO", "Lông ngắn", 11.4m)
        ];
        string[] petNames =
        [
            "Mochi", "Bơ", "Đậu", "Lucky", "Miu", "Bông", "Kem", "Bin", "Mướp", "Tuyết", "Leo", "Gấu", "Max", "Sữa", "Xoài", "Milo",
            "Na", "Tôm", "Sumo", "Bắp", "Coca", "Mít", "Vàng", "Mimi", "Susu", "Nâu", "Cún", "Luna", "Bánh Bao", "Simba", "Ruby",
            "Khoai", "Moon", "Bella", "Tiger", "Chanh", "Daisy", "Oscar", "Mật", "Boss", "Cherry", "Rocky", "Nho", "Pate", "Lulu",
            "Ben", "Hạt Dẻ", "Nemo", "Ngô", "Zin", "Dưa", "Toby", "Bưởi", "Kiwi", "Su Hào", "Pepsi"
        ];
        string?[] allergies = [null, null, null, "Dị ứng sữa tắm hương liệu", null, null, "Không ăn được thịt gà", null, null, "Da nhạy cảm, tránh nước quá nóng"];
        var i = _nextPet++;
        var kind = kinds[i % kinds.Length];
        return new Pet(petNames[i % petNames.Length], kind.Species, kind.Breed, kind.Coat, kind.Weight, allergies[i % allergies.Length]);
    }

    /// <summary>Someone who found the shop online and has visited once.</summary>
    private Customer NewGuest()
    {
        var i = _nextGuest++;
        string[] surnames = ["Nguyễn", "Trần", "Lê", "Phạm", "Huỳnh", "Phan", "Vũ", "Đặng", "Bùi", "Đỗ", "Hồ"];
        string[] middles = ["Thanh", "Ngọc", "Minh", "Gia", "Hoài", "Thu", "Quang"];
        string[] given = ["Ánh", "Bình", "Cường", "Diễm", "Giang", "Hiếu", "Khôi", "Lâm", "Oanh", "Phong", "Quyên", "Sang", "Thắm"];
        return new Customer($"{surnames[i % surnames.Length]} {middles[i % middles.Length]} {given[i % given.Length]}",
            $"0900{300200 + i * 211}", $"online{i + 1:00}@example.com", NextPet());
    }

    // ---- planning --------------------------------------------------------------------------------------------

    private void PlanRandomVisits(DateOnly first)
    {
        var last = DateOnly.FromDateTime(_now.DateTime).AddDays(10);
        for (var day = first; day <= last; day = day.AddDays(1))
        {
            if (IsClosed(day)) continue;
            var weekend = day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
            // The shift in progress belongs to the scripted visits; random ones could use up its capacity.
            foreach (var shift in _shifts.Where(x => day != last.AddDays(-10) || !In(x, _now)))
                for (var i = _random.Next(weekend ? 3 : 2, weekend ? 7 : 5); i > 0; i--)
                    if (PickCustomer(day, day, i == 1) is { } guest) Start(SpaVisit(guest.Customer, guest.Pets, day, shift));
            for (var i = _random.Next(weekend ? 1 : 0, weekend ? 4 : 2); i > 0; i--)
            {
                var nights = _random.Next(10) == 0 ? 0 : _random.Next(1, 5);
                if (IsClosed(day.AddDays(nights)) || PickCustomer(day, day.AddDays(nights), false) is not { } guest) continue;
                Start(HotelStay(guest.Customer, guest.Pets, day, nights));
            }
        }
    }

    private void PlanScriptedVisits()
    {
        var today = DateOnly.FromDateTime(_now.DateTime);
        var shift = _shifts.SingleOrDefault(x => In(x, _now)) ?? throw new InvalidOperationException("PETSPA_DEMO_NOW must fall inside a shift.");
        var opened = At(today, shift.Start);
        foreach (var (stop, minutes) in new[] { ("WAITING", 12), ("IN_PROGRESS", 35), ("PAUSED", 50), ("READY", 55), ("UNPAID", 60), ("PAID", 60), ("ARRIVING", 0) })
        {
            var guest = PickCustomer(today, today, false)!.Value;
            var arrive = Max(_now.AddMinutes(-minutes), opened.AddMinutes(1));
            Start(SpaVisit(guest.Customer, guest.Pets, today, shift, arrive, stop));
        }
        foreach (var (from, nights, ready) in new[] { (-2, 2, true), (-2, 3, false), (-1, 3, false) })
        {
            var guest = PickCustomer(today.AddDays(from), today.AddDays(from + nights), false)!.Value;
            Start(HotelStay(guest.Customer, guest.Pets[..1], today.AddDays(from), nights, "COLLECT", keepReady: ready));
        }
        var early = PickCustomer(today.AddDays(-12), today.AddDays(-8), false)!.Value;
        Start(HotelStay(early.Customer, early.Pets[..1], today.AddDays(-12), 4, "EARLY"));
        var expired = PickCustomer(today.AddDays(-5), today.AddDays(-4), false)!.Value;
        Start(HotelStay(expired.Customer, expired.Pets[..1], today.AddDays(-5), 1, "EXPIRED"));
        foreach (var (offset, fate) in new[] { (2, "HELD"), (5, "CANCEL"), (7, "CANCEL"), (-8, "REFUNDED"), (-15, "REFUNDED"), (-23, "REFUNDED") })
        {
            var day = today.AddDays(offset);
            while (IsClosed(day) || IsClosed(day.AddDays(2))) day = day.AddDays(1);
            var guest = PickCustomer(day, day.AddDays(2), false)!.Value;
            Start(HotelStay(guest.Customer, guest.Pets[..1], day, 2, fate));
        }
        for (var i = 1; i <= 3; i++)
            if (!IsClosed(today.AddDays(i)) && PickCustomer(today.AddDays(i), today.AddDays(i), false) is { } pending)
                Start(SpaVisit(pending.Customer, pending.Pets, today.AddDays(i), _shifts[i % 2], stop: "PENDING"));
        var partial = _customers.Where(x => x.Pets.Length == 2 && !x.Busy.Contains(today.AddDays(-6))).First();
        partial.Busy.Add(today.AddDays(-6));
        Start(SpaVisit(partial, partial.Pets, today.AddDays(-6), _shifts[0], At(today.AddDays(-6), 8, 20), "ONE_CANCELLED"));

        var unreliable = new Customer("Đoàn Văn Lộc", "0900188188", "khach90@example.com", new Pet("Ki", "CHO", "Chó ta", "Lông ngắn", 9.2m));
        var blocked = new Customer("Quách Thế Sơn", "0900188199", "khach91@example.com", new Pet("Đen", "CHO", "Rottweiler", "Lông ngắn", 33.5m));
        foreach (var (person, count) in new[] { (unreliable, 2), (blocked, 3) })
            for (var i = 0; i < count; i++)
                Start(SpaVisit(person, person.Pets, today.AddDays(-30 + i * 7), _shifts[1], stop: "NO_SHOW"));
        Start(FlagCustomer(unreliable, "WARNING", "Hai lần đặt lịch nhưng không đến, cần gọi xác nhận trước giờ hẹn.", today.AddDays(-20)));
        Start(FlagCustomer(blocked, "BLOCKED", "Ba lần không đến và không nghe máy.", today.AddDays(-13)));
    }

    private bool IsClosed(DateOnly day) => day is { Month: 1, Day: 1 };

    private (Customer Customer, Pet[] Pets)? PickCustomer(DateOnly from, DateOnly to, bool allowTwo)
    {
        var days = Enumerable.Range(0, to.DayNumber - from.DayNumber + 1).Select(from.AddDays).ToArray();
        if (allowTwo && _random.Next(2) == 0 || _random.Next(5) == 0)
        {
            var guest = NewGuest();
            return (guest, guest.Pets);
        }
        // Squaring the draw favours the front of the list, which gives the shop regulars and occasional visitors.
        for (var attempt = 0; attempt < 60; attempt++)
        {
            var draw = _random.NextDouble();
            var customer = _customers[(int)(draw * draw * _customers.Count)];
            if (days.Any(customer.Busy.Contains)) continue;
            customer.Busy.UnionWith(days);
            return (customer, allowTwo ? customer.Pets : [customer.Pets[_random.Next(customer.Pets.Length)]]);
        }
        return null;
    }

    // ---- scenarios: each yields the next moment it needs to act -------------------------------------------------

    private async IAsyncEnumerable<DateTimeOffset> SpaVisit(
        Customer customer, Pet[] pets, DateOnly day, Shift shift, DateTimeOffset? arriveAt = null, string? stop = null)
    {
        var created = BookedAt(day, stop is null ? 6 : 2, stop == "PENDING");
        yield return created;
        var slot = _slots[(day, shift.Id)];
        var booking = await BookAsync(customer, pets, slot, day, pet => PickServices(pet, slot, stop is not null));
        if (booking is null || stop == "PENDING") yield break;

        var fate = stop ?? (_random.Next(100) switch { < 7 => "CUSTOMER_CANCELLED", < 10 => "STAFF_REJECTED", < 13 => "NO_SHOW", < 14 => "STAFF_CANCELLED", _ => "" });
        yield return stop is null ? Earlier(created.AddMinutes(_random.Next(15, 400)), At(day, shift.Start).AddMinutes(-20)) : created.AddMinutes(20);
        if (fate == "STAFF_REJECTED")
        {
            await CancelAsync(booking, fate, "Ca đã kín kỹ thuật viên phù hợp, đã gọi xin lỗi khách.");
            yield break;
        }
        await SendAsync(_desk, HttpMethod.Post, $"/api/internal/bookings/{booking.Id}/confirm", new { requestId = Guid.NewGuid() });
        if (fate is "CUSTOMER_CANCELLED" or "STAFF_CANCELLED")
        {
            yield return Earlier(_clock.UtcNow.AddHours(_random.Next(1, 20)), At(day, shift.Start).AddHours(-3));
            await CancelAsync(booking, fate, fate == "CUSTOMER_CANCELLED"
                ? Pick("Khách bận đột xuất.", "Bé đang mệt, khách xin dời dịp khác.", "Khách đổi kế hoạch đi xa.") : "Máy sấy gặp sự cố, tiệm chủ động hủy và xin lỗi khách.");
            yield break;
        }
        if (fate == "NO_SHOW")
        {
            yield return At(day, shift.End).AddMinutes(40);
            await CancelAsync(booking, fate, "Khách không liên hệ");
            yield break;
        }
        if (fate == "ARRIVING") yield break;

        yield return arriveAt ?? At(day, shift.Start).AddMinutes(_random.Next(3, 70));
        var groomer = OnDuty();
        for (var i = 0; i < pets.Length; i++) await CheckinAsync(booking.PetIds[i], pets[i], groomer);
        if (fate == "WAITING") yield break;
        if (fate == "ONE_CANCELLED")
        {
            var dropped = booking.PetIds[1];
            await SendAsync(_admin, HttpMethod.Post, $"/api/admin/booking-pets/{dropped}/cancel", new
            { requestId = Guid.NewGuid(), lyDo = "Bé hoảng sợ khi nghe máy sấy, khách xin không làm.", soDemDaO = 0, maThanhPhanDaLam = Array.Empty<int>() });
            await SendAsync(_admin, HttpMethod.Post, $"/api/internal/booking-pets/{dropped}/return-cancelled",
                new { requestId = Guid.NewGuid(), traTruocQuyetToan = true, lyDo = "Khách đưa bé về trước, chờ quyết toán bé còn lại." });
        }

        var working = booking.PetIds.Take(fate == "ONE_CANCELLED" ? 1 : pets.Length).ToArray();
        // Scripted visits must reach their target state before "now", so their steps are short.
        int Step(int low, int high) => stop is null or "ONE_CANCELLED" ? _random.Next(low, high) : 4;
        yield return Work(_clock.UtcNow.AddMinutes(Step(4, 15)));
        foreach (var id in working) await CareAsync(id, groomer, "START");
        if (fate == "IN_PROGRESS") yield break;
        if (fate == "PAUSED" || _random.Next(8) == 0)
        {
            yield return Work(_clock.UtcNow.AddMinutes(Step(10, 20)));
            await CareAsync(working[0], groomer, "PAUSE", Pick("Bé căng thẳng, cho nghỉ và uống nước.", "Chờ khách xác nhận kiểu cắt."));
            if (fate == "PAUSED") yield break;
            yield return Work(_clock.UtcNow.AddMinutes(Step(8, 15)));
            await CareAsync(working[0], groomer, "RESUME");
        }
        foreach (var id in working)
        {
            foreach (var (line, part) in await PartsAsync(id))
            {
                yield return Work(_clock.UtcNow.AddMinutes(Step(15, 30)));
                await CompleteAsync(line, part, groomer);
            }
            if (stop is null && _random.Next(7) == 0) await SellExtraAsync(id, groomer, slot);
            yield return Work(_clock.UtcNow.AddMinutes(Step(20, 45)));
            await CareAsync(id, groomer, "READY", photo: true);
        }
        if (stop is null && _random.Next(9) == 0)
            await FeeAsync(booking.Id, working[0], "Gỡ rối lông", 50_000m, "Lông rối nhiều ở nách và đuôi, đã báo khách.");
        if (fate == "READY") yield break;

        yield return _clock.UtcNow.AddMinutes(Step(5, 40));
        var invoice = await InvoiceAsync(booking.Id);
        if (fate == "UNPAID") yield break;
        if (stop is null && _random.Next(25) == 0)
        {
            await SendAsync(_admin, HttpMethod.Post, $"/api/internal/invoices/{invoice.Id}/withdraw",
                new { requestId = Guid.NewGuid(), lyDo = "Sót phụ phí khi lập hóa đơn, lập lại theo yêu cầu quầy." });
            await FeeAsync(booking.Id, working[0], "Nước hoa thú cưng", 30_000m, "Khách chọn thêm lúc nhận bé.");
            invoice = await InvoiceAsync(booking.Id);
        }
        yield return _clock.UtcNow.AddMinutes(Step(1, 8));
        await PayAsync(invoice);
        if (fate == "PAID") yield break;
        yield return _clock.UtcNow.AddMinutes(_random.Next(1, 6));
        foreach (var id in working) await HandoverAsync(id);
        if (_random.Next(100) < 45)
        {
            yield return _clock.UtcNow.AddHours(_random.Next(2, 30));
            await ReviewAsync(customer, booking);
        }
    }

    private async IAsyncEnumerable<DateTimeOffset> HotelStay(
        Customer customer, Pet[] pets, DateOnly day, int nights, string? fate = null, bool keepReady = false)
    {
        var last = day.AddDays(nights);
        var shift = _shifts[nights == 0 ? 0 : _random.Next(2)];
        var created = fate == "HELD" ? _now.AddMinutes(-6).ToUniversalTime()
            : fate == "CANCEL" ? _now.AddHours(-26).ToUniversalTime() : fate == "REFUNDED" ? At(day.AddDays(-6), 10, 15) : BookedAt(day, 8, false);
        yield return created;
        var slot = _slots[(day, shift.Id)];
        var room = _random.Next(3) == 0 ? "Phòng VIP" : "Phòng Tiêu Chuẩn";
        var booking = await BookAsync(customer, pets, slot, last,
            pet => _random.Next(2) == 0 ? PickServices(pet, slot, true) : [], _rooms[room],
            _slots[(last, _shifts[nights == 0 ? 1 : _random.Next(2)].Id)]);
        if (booking is null || fate == "HELD") yield break;
        if (fate == "EXPIRED")
        {
            yield return created.AddMinutes(32);
            using var scope = _factory.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<IDepositExpiryService>()
                .ExpireOverdueDepositsAsync(_clock.UtcNow, booking.Id, CancellationToken.None);
            yield break;
        }
        yield return created.AddMinutes(_random.Next(3, 25));
        if (booking.DepositId is { } deposit)
            await SendAsync(_desk, HttpMethod.Post, $"/api/internal/deposits/{deposit}/receipts",
                Payment(booking.DepositAmount, "COC", ("giaoDichAt", _clock.UtcNow), ("soTien", booking.DepositAmount)));
        yield return created.AddMinutes(_random.Next(26, 60));
        await SendAsync(_desk, HttpMethod.Post, $"/api/internal/bookings/{booking.Id}/confirm", new { requestId = Guid.NewGuid() });

        if (fate is "CANCEL" or "REFUNDED" || fate is null && _random.Next(12) == 0)
        {
            yield return Earlier(_clock.UtcNow.AddHours(_random.Next(2, 20)), At(day, shift.Start).AddHours(-30));
            await CancelAsync(booking, "CUSTOMER_CANCELLED", "Khách hoãn chuyến đi nên không cần gửi bé.");
            if (fate == "CANCEL") yield break; // Its refund stays open for the live demo.
            yield return _clock.UtcNow.AddHours(3);
            await RefundAsync(booking);
            yield break;
        }

        yield return At(day, shift.Start).AddMinutes(_random.Next(5, 50));
        var groomer = OnDuty();
        for (var i = 0; i < pets.Length; i++) await CheckinAsync(booking.PetIds[i], pets[i], groomer);
        yield return Work(_clock.UtcNow.AddMinutes(10));
        foreach (var id in booking.PetIds)
        {
            await CareAsync(id, groomer, "START");
            foreach (var (line, part) in await PartsAsync(id))
            {
                yield return Work(_clock.UtcNow.AddMinutes(25));
                await CompleteAsync(line, part, groomer);
            }
            foreach (var line in await PendingLinesAsync(id)) // Single sessions during a stay are ticked off one by one.
            {
                yield return Work(_clock.UtcNow.AddMinutes(20));
                await CompleteLineAsync(line, groomer);
            }
        }
        for (var night = 1; night <= nights; night++)
            foreach (var hour in new[] { 8, 15 })
            {
                if (night == nights && hour == 15) break;
                yield return At(day.AddDays(night), hour, _random.Next(10, 50));
                foreach (var id in booking.PetIds)
                {
                    groomer = await EnsureDutyAsync(id, groomer);
                    if (fate == "EARLY" && night == nights - 1)
                    {
                        var proof = await SendFormAsync(_staff[groomer], $"/api/internal/booking-pets/{id}/care-logs",
                            new { requestId = Guid.NewGuid(), xacNhanHoanTatSom = true, maDichVuDaLam = await PendingLinesAsync(id) }, "anh");
                        await SendAsync(_desk, HttpMethod.Post, $"/api/internal/booking-pets/{id}/early-ready", new
                        { requestId = Guid.NewGuid(), lyDo = "Khách về sớm một ngày, xin đón bé.", maNhatKy = (int)proof["maNhatKy"]!, maDichVuBo = Array.Empty<int>() });
                    }
                    else await SendFormAsync(_staff[groomer], $"/api/internal/booking-pets/{id}/care-logs", new
                    {
                        requestId = Guid.NewGuid(), ghiChu = Pick("Ăn hết khẩu phần, chơi ngoan.", "Đi vệ sinh bình thường, ngủ tốt.",
                            "Hơi nhớ nhà, đã dỗ và cho ăn thêm pate.", "Đi dạo 20 phút, tinh thần vui vẻ.", "Ăn hơi ít buổi sáng, đang theo dõi thêm.")
                    }, _random.Next(2) == 0 ? "anh" : null);
                }
                if (fate == "EARLY" && night == nights - 1) goto collect;
            }

        yield return nights == 0 ? At(day, 15, 10) : keepReady ? Max(At(last, 8, 55), _now.AddMinutes(-20)) : At(last, _random.Next(2) == 0 ? 9 : 14, _random.Next(5, 55));
        foreach (var id in booking.PetIds)
        {
            groomer = await EnsureDutyAsync(id, groomer);
            await CareAsync(id, groomer, "READY", photo: true);
        }
        if (keepReady) yield break;
    collect:
        yield return _clock.UtcNow.AddMinutes(_random.Next(20, 60));
        var invoice = await InvoiceAsync(booking.Id);
        await PayAsync(invoice);
        yield return _clock.UtcNow.AddMinutes(3);
        foreach (var id in booking.PetIds) await HandoverAsync(id);
        if (_random.Next(100) < 55)
        {
            yield return _clock.UtcNow.AddHours(_random.Next(3, 30));
            await ReviewAsync(customer, booking);
        }
    }

    private async IAsyncEnumerable<DateTimeOffset> FlagCustomer(Customer customer, string level, string reason, DateOnly day)
    {
        yield return At(day, 18, 30);
        await SendAsync(_admin, HttpMethod.Put, $"/api/admin/customers/{customer.Id}/risk-flag", new { requestId = Guid.NewGuid(), muc = level, lyDo = reason });
    }

    // ---- actions ---------------------------------------------------------------------------------------------

    private async Task<Booking?> BookAsync(Customer customer, Pet[] pets, int slot, DateOnly returnDay,
        Func<Pet, object[]> services, int? room = null, int? returnSlot = null)
    {
        var payload = new
        {
            requestId = Guid.NewGuid(), lienHe = new { hoTen = customer.Name, soDienThoai = customer.Phone, email = customer.Email },
            maKhungGio = slot, ngayTra = returnDay, maKhachHang = customer.Id, maKhungGioTra = returnSlot,
            ghiChu = _random.Next(5) == 0 ? Pick("Gọi trước khi bé xong 15 phút giúp mình.", "Bé sợ tiếng máy sấy lớn.", "Mình đến trễ khoảng 10 phút.") : null,
            thuCung = pets.Select(pet => new
            {
                canNangKhaiBao = pet.Weight, dichVu = services(pet), maLoaiPhong = room, maThuCung = pet.Id,
                tenThuCung = pet.Id is null ? pet.Name : null, loaiPet = pet.Id is null ? pet.Species : null, giong = pet.Id is null ? pet.Breed : null,
                loaiLong = pet.Id is null ? pet.Coat : null, ghiChuDiUng = pet.Id is null ? pet.Allergy : null,
                chamSocRieng = room is not null && _random.Next(3) == 0
                    ? _random.Next(2) == 0 ? (object)new { viec = new[] { "AN_RIENG" } }
                        : new { viec = new[] { "AN_RIENG", "UONG_THUOC" }, ghiChuThuoc = "Uống nửa viên men tiêu hóa sau bữa tối." }
                    : null
            }).ToArray()
        };
        // New customers book online; returning ones are booked at the desk against their saved profile.
        using var response = customer.Id is null
            ? await _guest.PostAsync("/api/bookings", Form(payload))
            : await _desk.PostAsJsonAsync("/api/internal/bookings", payload, Json);
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        if (response.StatusCode == HttpStatusCode.Conflict)
        {
            // A full shift is normal shop life, so that visit simply does not happen.
            var reason = $"{body["errorCode"]}: {body["message"]}";
            _skipped[reason] = _skipped.GetValueOrDefault(reason) + 1;
            return null;
        }
        Assert.True(response.IsSuccessStatusCode, $"{customer.Name} {(int)response.StatusCode} {body.ToJsonString()}");
        var data = body["data"]!;
        var details = data["thuCung"]!.AsArray();
        for (var i = 0; i < pets.Length; i++) pets[i].Id = (int)details[i]!["maThuCung"]!;
        if (customer.Id is null)
            await using (var db = _db()) customer.Id = await db.KhachHangSet.Where(x => x.SoDienThoai == customer.Phone).Select(x => x.Id).SingleAsync();
        return new Booking((int)data["maDon"]!, (string)data["trackingCode"]!, details.Select(x => (int)x!["maChiTietDon"]!).ToArray(),
            (int?)data["tienCoc"]?["maTienCoc"], (decimal?)data["tienCoc"]?["soTienYeuCau"] ?? 0);
    }

    private object[] PickServices(Pet pet, int slot, bool quick)
    {
        object Single(string name) => new { maDichVu = _services[name], maKhungGio = slot };
        object Combo(string name) => new { maCombo = _combos[name], maKhungGio = slot };
        return _random.Next(quick ? 6 : 10) switch
        {
            0 or 1 or 2 => [Single("Tắm sấy vệ sinh")],
            3 => [Single("Tắm sấy vệ sinh"), Single("Vệ sinh tai")],
            4 => [Single("Tắm sấy vệ sinh"), Single("Ủ dưỡng lông")],
            5 => [Single("Cắt và mài móng"), Single("Vệ sinh tai")],
            6 or 7 => [Combo("Combo Thư Giãn")],
            _ => [Combo("Combo Tắm Cắt Toàn Diện")]
        };
    }

    private Task CheckinAsync(int petId, Pet pet, int groomer) => SendFormAsync(_desk, $"/api/internal/booking-pets/{petId}/check-in", new
    {
        requestId = Guid.NewGuid(), canNangThucTe = pet.Weight + _random.Next(0, 3) * 0.1m, maNhanVien = groomer,
        tinhTrangLong = new[] { _random.Next(8) switch { 0 => "ROI_NANG", 1 or 2 => "ROI_NHE", 3 when pet.Species == "CHO" => "VE_RAN", _ => "BINH_THUONG" } },
        ghiChuSucKhoe = Pick("Khỏe mạnh, nhanh nhẹn.", "Mắt hơi ướt, đã báo khách.", "Khỏe mạnh.", "Móng dài, nên cắt."),
        quyetDinhGia = "SIZE_THUC_TE", xacNhanKhach = true, xacNhanGiayHopLe = true, lyDoXacMinh = "Đã xem sổ tiêm bản giấy, còn hạn."
    }, "anhTiepNhan");

    private Task CareAsync(int petId, int groomer, string action, string? note = null, bool photo = false) =>
        SendFormAsync(_staff[groomer], $"/api/internal/booking-pets/{petId}/care-actions",
            new { requestId = Guid.NewGuid(), hanhDong = action, ghiChu = note }, photo ? "anhThanhPham" : null);

    private Task CompleteAsync(int line, int part, int groomer) => SendAsync(_staff[groomer], HttpMethod.Post,
        $"/api/internal/order-services/{line}/components/{part}/complete", new { requestId = Guid.NewGuid() });

    private async Task SellExtraAsync(int petId, int groomer, int slot)
    {
        await using var db = _db();
        var ears = _services["Vệ sinh tai"];
        if (await db.DichVuTrongDonSet.AnyAsync(x => x.ChiTietDonId == petId && x.DichVuId == ears)) return;
        using var response = await _desk.PostAsJsonAsync($"/api/internal/booking-pets/{petId}/extra-services", new
        { requestId = Guid.NewGuid(), maDichVu = ears, maKhungGio = slot, lyDo = "Khách đồng ý làm thêm khi được tư vấn." }, Json);
        if (response.StatusCode == HttpStatusCode.Conflict) return; // The shift is full.
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        var line = await db.DichVuTrongDonSet.Where(x => x.ChiTietDonId == petId && x.LaPhatSinh).Select(x => x.Id).SingleAsync();
        await CompleteLineAsync(line, groomer);
    }

    private Task CompleteLineAsync(int line, int groomer) => SendAsync(_staff[groomer], HttpMethod.Post,
        $"/api/internal/extra-services/{line}/actions", new { requestId = Guid.NewGuid(), hanhDong = "COMPLETE" });

    private Task FeeAsync(int bookingId, int petId, string name, decimal amount, string reason) => SendAsync(_desk, HttpMethod.Post,
        $"/api/internal/bookings/{bookingId}/fees", new { requestId = Guid.NewGuid(), maChiTietDon = petId, tenPhuPhi = name, soTien = amount, lyDo = reason });

    private async Task<(int Id, decimal Due)> InvoiceAsync(int bookingId)
    {
        var invoice = await SendAsync(_desk, HttpMethod.Post, $"/api/internal/bookings/{bookingId}/invoices", new { requestId = Guid.NewGuid() });
        return ((int)invoice["maHoaDon"]!, (decimal)invoice["conPhaiTra"]!);
    }

    private Task PayAsync((int Id, decimal Due) invoice) => SendAsync(_desk, HttpMethod.Post, $"/api/internal/invoices/{invoice.Id}/checkout",
        Payment(invoice.Due, "HD", ("soTienThucNhan", invoice.Due), ("soTienDaTraLai", 0m)));

    private JsonObject Payment(decimal amount, string prefix, params (string Key, object Value)[] fields)
    {
        var payload = new JsonObject { ["requestId"] = Guid.NewGuid() };
        foreach (var (key, value) in fields) payload[key] = JsonSerializer.SerializeToNode(value, Json);
        var transfer = amount > 0 && _random.Next(100) < 55;
        payload["phuongThuc"] = transfer ? "BANK_TRANSFER" : "CASH";
        if (transfer)
        {
            payload[prefix == "COC" ? "maGiaoDich" : "thamChieu"] = $"{prefix}{_clock.UtcNow:yyMMdd}{++_sequence:0000}";
            payload["nganHang"] = Pick("Vietcombank", "MB Bank", "Techcombank", "ACB");
        }
        return payload;
    }

    private Task HandoverAsync(int petId) => SendAsync(_desk, HttpMethod.Post, $"/api/internal/booking-pets/{petId}/handover",
        new { requestId = Guid.NewGuid(), xacNhanDaNhan = true });

    private Task CancelAsync(Booking booking, string type, string reason) => SendAsync(_admin, HttpMethod.Post,
        $"/api/internal/bookings/{booking.Id}/cancel", new { requestId = Guid.NewGuid(), loaiHuy = type, lyDo = reason });

    private async Task RefundAsync(Booking booking)
    {
        await using var db = _db();
        foreach (var refund in await db.HoanCocSet.Where(x => x.TienCocId == booking.DepositId && x.TrangThai == RefundState.CHO_HOAN).Select(x => x.Id).ToListAsync())
            await SendFormAsync(_admin, $"/api/admin/refunds/{refund}/confirm", new
            { requestId = Guid.NewGuid(), phuongThuc = "BANK_TRANSFER", hoanAt = _clock.UtcNow, thamChieu = $"HOAN{_clock.UtcNow:yyMMdd}{++_sequence:0000}" });
    }

    private Task ReviewAsync(Customer customer, Booking booking)
    {
        var (stars, comment) = _random.Next(20) switch
        {
            0 => (2, "Chờ hơi lâu so với giờ hẹn, mong tiệm sắp xếp lại."),
            1 or 2 => (3, "Dịch vụ ổn, nhưng cuối tuần khá đông."),
            < 8 => (4, Pick("Bé sạch thơm, nhân viên nhẹ nhàng.", "Cắt đẹp, sẽ quay lại.", "Phòng sạch, có gửi ảnh mỗi ngày.")),
            _ => (5, Pick("Rất hài lòng, bé về nhà vui vẻ.", "Nhân viên thương bé, cập nhật liên tục.", "Lông mềm và thơm, giá hợp lý.", "Tiệm sạch, đúng giờ, sẽ giới thiệu bạn bè."))
        };
        return SendAsync(_guest, HttpMethod.Post, "/api/tracking/reviews",
            new { requestId = Guid.NewGuid(), soDienThoai = customer.Phone, trackingCode = booking.Code, soSao = stars, binhLuan = comment });
    }

    private async Task<List<(int Line, int Part)>> PartsAsync(int petId)
    {
        await using var db = _db();
        return (await db.ThanhPhanDichVuTrongDonSet.Where(x => x.DichVuTrongDon.ChiTietDonId == petId && x.TrangThai == OrderServiceState.CHO_THUC_HIEN)
            .OrderBy(x => x.Id).Select(x => new { x.DichVuTrongDonId, x.Id }).ToListAsync()).Select(x => (x.DichVuTrongDonId, x.Id)).ToList();
    }

    private async Task<int[]> PendingLinesAsync(int petId)
    {
        await using var db = _db();
        return await db.DichVuTrongDonSet.Where(x => x.ChiTietDonId == petId && x.TrangThai == OrderServiceState.CHO_THUC_HIEN).Select(x => x.Id).ToArrayAsync();
    }

    private int OnDuty()
    {
        var local = _clock.UtcNow.ToOffset(Hcm);
        var team = _duty[(DateOnly.FromDateTime(local.DateTime), _shifts.Single(x => In(x, local)).Id)];
        return team[_random.Next(team.Count)];
    }

    private async Task<int> EnsureDutyAsync(int petId, int groomer)
    {
        var local = _clock.UtcNow.ToOffset(Hcm);
        if (_duty[(DateOnly.FromDateTime(local.DateTime), _shifts.Single(x => In(x, local)).Id)].Contains(groomer)) return groomer;
        var next = OnDuty();
        await SendAsync(_desk, HttpMethod.Put, $"/api/internal/booking-pets/{petId}/assignment",
            new { requestId = Guid.NewGuid(), maNhanVien = next, lyDo = "Kỹ thuật viên trước nghỉ ca hôm nay." });
        return next;
    }

    // ---- engine ----------------------------------------------------------------------------------------------

    private void Start(IAsyncEnumerable<DateTimeOffset> scenario) => _queue.Enqueue(scenario.GetAsyncEnumerator(), (DateTimeOffset.MinValue, _queue.Count));

    private async Task RunAsync()
    {
        var order = 0;
        while (_queue.TryDequeue(out var scenario, out var due))
        {
            if (due.Item1 != DateTimeOffset.MinValue) _clock.UtcNow = due.Item1;
            if (!await scenario.MoveNextAsync()) { await scenario.DisposeAsync(); continue; }
            // Time never runs backwards, and whatever lies after "now" has not happened yet.
            var next = Max(scenario.Current.ToUniversalTime(), _clock.UtcNow);
            if (next > _now) await scenario.DisposeAsync();
            else _queue.Enqueue(scenario, (next, ++order));
        }
        _clock.UtcNow = _now.ToUniversalTime();
    }

    private async Task FinishAsync()
    {
        var today = DateOnly.FromDateTime(_now.DateTime);
        await using var db = _db();
        var admin = await db.NhanVienSet.SingleAsync(x => x.TenDangNhap == "admin");
        var from = today.AddDays(FutureDays + 7);
        var window = new DotDangKyCa { TuNgay = from, DenNgay = from.AddDays(6), TaoBoiId = admin.Id,
            MoAt = _now.AddDays(-1).ToUniversalTime(), DongAt = _now.AddDays(5).ToUniversalTime() };
        var i = 0;
        foreach (var person in _staff.Keys)
            for (var day = 0; day < 3; day++)
                db.DangKyCaSet.Add(new DangKyCa { Ngay = from.AddDays(day), CaLamViecId = _shifts[i++ % 2].Id, Dot = window,
                    NhanVienId = person, TrangThai = ShiftRegistrationState.PENDING });
        await db.SaveChangesAsync();
        if (Enumerable.Range(1, FutureDays).Select(today.AddDays).Where(IsClosed).ToArray() is [var holiday, ..])
            await SendAsync(_admin, HttpMethod.Put, $"/api/admin/holidays/{holiday:yyyy-MM-dd}",
                new { requestId = Guid.NewGuid(), nghiNhanKhach = true, lyDo = "Nghỉ Tết Dương lịch" });
        // The addresses are fictional, so nothing may be left for the live e-mail worker to send.
        await db.Database.ExecuteSqlRawAsync("UPDATE email_outbox SET trang_thai = 'SENT', sent_at = created_at, so_lan_thu = 1 WHERE trang_thai <> 'SENT'");
        await db.Database.ExecuteSqlRawAsync("UPDATE don_dat_lich SET email_delivery = 'SENT' WHERE email_delivery = 'QUEUED'");
    }

    private async Task VerifyAsync()
    {
        await using var db = _db();
        var bookings = await db.DonDatLichSet.GroupBy(x => x.TrangThai).Select(x => new { x.Key, Count = x.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count);
        var pets = await db.ChiTietDonSet.GroupBy(x => x.TrangThaiChamSoc).Select(x => new { x.Key, Count = x.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count);
        output.WriteLine("Đơn: " + string.Join(", ", bookings.Select(x => $"{x.Key}={x.Value}")));
        output.WriteLine("Thú cưng trong đơn: " + string.Join(", ", pets.Select(x => $"{x.Key}={x.Value}")));
        output.WriteLine("Bỏ qua: " + string.Join("; ", _skipped.Select(x => $"{x.Key} ×{x.Value}")));
        output.WriteLine($"Khách {await db.KhachHangSet.CountAsync()}, thú cưng {await db.ThuCungSet.CountAsync()}, đánh giá {await db.DanhGiaSet.CountAsync()}, " +
            $"hóa đơn {await db.HoaDonSet.CountAsync()}, doanh thu {await db.HoaDonSet.Where(x => x.TrangThai == InvoiceState.PAID).SumAsync(x => x.TongTien):N0}");

        Assert.All(Enum.GetValues<BookingState>(), state => Assert.True(bookings.GetValueOrDefault(state) > 0, $"Missing booking state {state}"));
        Assert.All(Enum.GetValues<PetCareState>(), state => Assert.True(pets.GetValueOrDefault(state) > 0, $"Missing care state {state}"));
        Assert.True(await db.HoaDonSet.AnyAsync(x => x.TrangThai == InvoiceState.UNPAID));
        Assert.True(await db.HoanCocSet.AnyAsync(x => x.TrangThai == RefundState.CHO_HOAN));
        Assert.True(await db.HoanCocSet.AnyAsync(x => x.TrangThai == RefundState.DA_HOAN));
        Assert.False(await db.DonDatLichSet.AnyAsync(x => x.KhungGio.Ngay == new DateOnly(2027, 1, 1)));
        Assert.False(await db.EmailOutboxSet.AnyAsync(x => x.TrangThai != EmailOutboxStatus.SENT));
        Assert.False(await db.DonDatLichSet.AnyAsync(x => x.CreatedAt > _now.ToUniversalTime()));
        // Invoice totals equal their lines, and slot counters equal the live reservations.
        Assert.False(await db.HoaDonSet.AnyAsync(x => x.TongTien != x.CtHoaDonHoaDonItems.Sum(line => line.ThanhTien)));
        var held = await db.DichVuTrongDonSet
            .Where(x => x.TrangThai != OrderServiceState.HUY && x.ChiTietDon.DonDatLich.TrangThai != BookingState.CANCELLED)
            .GroupBy(x => x.KhungGioId).Select(x => new { x.Key, Minutes = x.Sum(line => line.ThoiLuongSnapshot) }).ToDictionaryAsync(x => x.Key, x => x.Minutes);
        Assert.All(await db.KhungGioDatLichSet.ToListAsync(), slot => Assert.Equal(held.GetValueOrDefault(slot.Id), slot.PhutDaGiu));

        var stays = await SendAsync(_admin, HttpMethod.Get, "/api/internal/hotel-stays?nhom=DANG_O", null);
        Assert.True(stays["items"]!.AsArray().Count >= 3);
    }

    // ---- helpers ---------------------------------------------------------------------------------------------

    private DateTimeOffset BookedAt(DateOnly day, int maxDays, bool pending)
    {
        if (pending) return _now.AddMinutes(-_random.Next(20, 240)).ToUniversalTime();
        return At(day.AddDays(-_random.Next(1, maxDays + 1)), _random.Next(8, 21), _random.Next(60));
    }

    private bool In(Shift shift, DateTimeOffset at) => shift.Start <= TimeOnly.FromDateTime(at.ToOffset(Hcm).DateTime) && TimeOnly.FromDateTime(at.ToOffset(Hcm).DateTime) < shift.End;

    /// <summary>Moves a moment outside opening hours to the start of the next shift.</summary>
    private DateTimeOffset Work(DateTimeOffset at)
    {
        if (_shifts.Any(x => In(x, at))) return at;
        var local = at.ToOffset(Hcm);
        var day = DateOnly.FromDateTime(local.DateTime);
        var next = _shifts.FirstOrDefault(x => x.Start > TimeOnly.FromDateTime(local.DateTime));
        return next is null ? At(day.AddDays(1), _shifts[0].Start).AddMinutes(5) : At(day, next.Start).AddMinutes(5);
    }

    private string Pick(params string[] options) => options[_random.Next(options.Length)];
    private static DateTimeOffset At(DateOnly day, int hour, int minute = 0) => At(day, new TimeOnly(hour, minute));
    private static DateTimeOffset At(DateOnly day, TimeOnly time) => new(day.ToDateTime(time), Hcm);
    private static DateTimeOffset Max(DateTimeOffset a, DateTimeOffset b) => a > b ? a : b;
    private static DateTimeOffset Earlier(DateTimeOffset a, DateTimeOffset b) => a < b ? a : b;

    private static MultipartFormDataContent Form(object payload, string? photo = null)
    {
        var form = new MultipartFormDataContent { { new StringContent(JsonSerializer.Serialize(payload, Json), Encoding.UTF8, "application/json"), "payload" } };
        if (photo is null) return form;
        var file = new ByteArrayContent([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0x0D, 0x49, 0x48, 0x44, 0x52]);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(file, photo, "photo.png");
        return form;
    }

    private async Task<JsonNode> SendFormAsync(HttpClient client, string path, object payload, string? photo = null) =>
        await ReadAsync(await client.PostAsync(path, Form(payload, photo)), payload);

    private async Task<JsonNode> SendAsync(HttpClient client, HttpMethod method, string path, object? payload)
    {
        using var request = new HttpRequestMessage(method, path);
        if (payload is not null) request.Content = JsonContent.Create(payload, payload.GetType(), options: Json);
        return await ReadAsync(await client.SendAsync(request), payload);
    }

    private async Task<JsonNode> ReadAsync(HttpResponseMessage response, object? payload)
    {
        using (response)
        {
            var text = await response.Content.ReadAsStringAsync();
            Assert.True(response.IsSuccessStatusCode, $"{_clock.UtcNow.ToOffset(Hcm):dd/MM HH:mm} {response.RequestMessage?.Method} " +
                $"{response.RequestMessage?.RequestUri?.PathAndQuery}: {(int)response.StatusCode} {text} <= {JsonSerializer.Serialize(payload, Json)}");
            return JsonNode.Parse(text)!["data"]!;
        }
    }

    /// <summary>created_at and updated_at normally come from the database clock, which would date all history today.</summary>
    private sealed class ClockStamps(TimeProvider clock) : SaveChangesInterceptor
    {
        public override InterceptionResult<int> SavingChanges(DbContextEventData data, InterceptionResult<int> result)
        {
            Stamp(data.Context!);
            return result;
        }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData data, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            Stamp(data.Context!);
            return ValueTask.FromResult(result);
        }

        private void Stamp(DbContext db)
        {
            foreach (var entry in db.ChangeTracker.Entries().Where(x => x.State is EntityState.Added or EntityState.Modified))
                foreach (var property in entry.Properties.Where(x => x.Metadata.Name is "CreatedAt" or "UpdatedAt"))
                    if (entry.State == EntityState.Added && property.CurrentValue is null or DateTimeOffset { Ticks: 0 } ||
                        entry.State == EntityState.Modified && property.Metadata.Name == "UpdatedAt" && !property.IsModified)
                        property.CurrentValue = clock.GetUtcNow();
        }
    }

    /// <summary>Points every photo at one of a few shared files, so the live bucket needs only those.</summary>
    private sealed class PhotoPool : IFileStorageService
    {
        private int _next;
        public Task<string> UploadPhotoAsync(byte[] content, CancellationToken cancellationToken = default) =>
            Task.FromResult($"demo-{Interlocked.Increment(ref _next) % 6 + 1}.png");
        public Task DeleteAsync(string objectPath, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<Uri> CreateReadUrlAsync(string objectPath, CancellationToken cancellationToken = default) =>
            Task.FromResult(new Uri($"https://photo.test/{objectPath}"));
    }
}
