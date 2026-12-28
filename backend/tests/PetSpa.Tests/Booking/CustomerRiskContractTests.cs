using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PetSpa.Api.Services.Booking;
using PetSpa.Core.DTOs.Booking;
using PetSpa.Core.Entities.Booking;
using PetSpa.Core.Entities.Scheduling;
using PetSpa.Core.Enums;
using PetSpa.Tests.Foundation;

namespace PetSpa.Tests.Booking;

public sealed class CustomerRiskContractTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2035-01-15T05:00:00Z");
    private const string Sentinel = "SENTINEL-RISK-REASON-99142";

    [Fact]
    public async Task E67_DefaultsToFlagged_PaginatesAfterFilter_SortsByCustomerId_AndRejectsInvalidQueryFields()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var ids = new List<int>();
        for (var i = 0; i < 3; i++)
            ids.Add((await AddCustomer(fixture, CustomerRiskLevel.WARNING, $"090123450{i}")).Id);
        var suggested = await AddCustomer(fixture);
        await AddViolation(fixture, suggested.Id, new DateOnly(2035, 1, 14), CancellationType.NO_SHOW);
        await AddViolation(fixture, suggested.Id, new DateOnly(2035, 1, 13), CancellationType.NO_SHOW);
        await AddCustomer(fixture);
        using var client = await fixture.AdminClientAsync();
        var data = (await GetJson(client, "/api/admin/customers/risk")).GetProperty("data");
        Assert.Equal(1, data.GetProperty("trang").GetInt32());
        Assert.Equal(20, data.GetProperty("kichThuocTrang").GetInt32());
        Assert.Equal(3, data.GetProperty("tongSo").GetInt32());
        Assert.Equal(ids, data.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("maKhachHang").GetInt32()));
        data = (await GetJson(client, "/api/admin/customers/risk?loai=FLAGGED&page=2&size=1")).GetProperty("data");
        Assert.Equal(2, data.GetProperty("trang").GetInt32());
        Assert.Equal(1, data.GetProperty("kichThuocTrang").GetInt32());
        Assert.Equal(3, data.GetProperty("tongSo").GetInt32());
        Assert.Equal(ids[1], Assert.Single(data.GetProperty("items").EnumerateArray()).GetProperty("maKhachHang").GetInt32());
        foreach (var (query, field) in new[] { ("loai=ALL", "loai"), ("loai=INVALID", "loai"), ("page=0", "page"), ("size=0", "size"), ("size=101", "size") })
        {
            using var response = await client.GetAsync("/api/admin/customers/risk?" + query);
            var json = await ReadJson(response, HttpStatusCode.BadRequest);
            Assert.Equal("VALIDATION_FAILED", json.GetProperty("errorCode").GetString());
            Assert.Equal(new[] { field }, json.GetProperty("errors").EnumerateArray().Select(x => x.GetProperty("field").GetString()));
        }
    }

    [Theory]
    [InlineData("0901234567", "090****567")]
    [InlineData("+84901234567", "090****567")]
    [InlineData("090-123-4567", "090****567")]
    [InlineData(" 84901234567 ", "090****567")]
    [InlineData(null, "****")]
    [InlineData("", "****")]
    [InlineData("12345678", "****")]
    [InlineData("090-12-34", "****")]
    [InlineData("+84-90-123", "****")]
    public async Task MaskPhone_NormalizesNonDigitsAndVietnamCountryCode(string? raw, string expected)
    {
        Assert.Equal(expected, CustomerRiskService.MaskPhone(raw));
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var customer = await AddCustomer(fixture, CustomerRiskLevel.WARNING, raw ?? "");
        using var client = await fixture.AdminClientAsync();
        var list = (await GetJson(client, "/api/admin/customers/risk?loai=FLAGGED")).GetProperty("data").GetProperty("items");
        var item = Assert.Single(list.EnumerateArray());
        Assert.Equal(expected, item.GetProperty("soDienThoai").GetString());
        using var response = await client.PutAsJsonAsync($"/api/admin/customers/{customer.Id}/risk-flag",
            new CustomerRiskFlagUpdateRequest { RequestId = Guid.NewGuid(), Muc = "WARNING", LyDo = Sentinel });
        var changed = (await ReadJson(response, HttpStatusCode.OK)).GetProperty("data");
        Assert.Equal(expected, changed.GetProperty("soDienThoai").GetString());
        if (!string.IsNullOrEmpty(raw))
        {
            Assert.DoesNotContain(raw, item.GetRawText());
            Assert.DoesNotContain(raw, changed.GetRawText());
        }
    }

    [Fact]
    public async Task E67_Suggested90DayWindow_EnforcesQ1BoundariesAndExact24h()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var k1 = await AddCustomer(fixture);
        var k2 = await AddCustomer(fixture);
        var observed = await AddCustomer(fixture, CustomerRiskLevel.WARNING);
        var k3 = await AddCustomer(fixture, CustomerRiskLevel.WARNING);
        var today = new DateOnly(2035, 1, 15);
        await AddViolation(fixture, k1.Id, today.AddDays(-89), CancellationType.NO_SHOW);
        var tomorrowStart = DateTimeOffset.Parse("2035-01-16T01:00:00Z");
        await AddViolation(fixture, k1.Id, today.AddDays(1), CancellationType.CUSTOMER_CANCELLED,
            tomorrowStart - TimeSpan.FromHours(24) + TimeSpan.FromSeconds(1), tomorrowStart);
        foreach (var id in new[] { k2.Id, observed.Id })
        {
            await AddViolation(fixture, id, today.AddDays(-90), CancellationType.NO_SHOW);
            await AddViolation(fixture, id, today.AddDays(1), CancellationType.NO_SHOW);
            await AddViolation(fixture, id, today.AddDays(1), CancellationType.CUSTOMER_CANCELLED,
                tomorrowStart.AddHours(-24), tomorrowStart);
            await AddViolation(fixture, id, today, CancellationType.CUSTOMER_CANCELLED, Now.AddMinutes(5), Now.AddHours(1));
        }
        await AddViolation(fixture, k3.Id, today.AddDays(-1), CancellationType.NO_SHOW);
        await AddViolation(fixture, k3.Id, today.AddDays(-2), CancellationType.NO_SHOW);
        using var client = await fixture.AdminClientAsync();
        var suggested = (await GetJson(client, "/api/admin/customers/risk?loai=SUGGESTED")).GetProperty("data").GetProperty("items");
        var only = Assert.Single(suggested.EnumerateArray());
        Assert.Equal(k1.Id, only.GetProperty("maKhachHang").GetInt32());
        Assert.Equal(1, only.GetProperty("soNoShow90").GetInt32());
        Assert.Equal(1, only.GetProperty("soHuyMuon90").GetInt32());
        var flagged = (await GetJson(client, "/api/admin/customers/risk?loai=FLAGGED")).GetProperty("data").GetProperty("items").EnumerateArray().ToArray();
        var zero = flagged.Single(x => x.GetProperty("maKhachHang").GetInt32() == observed.Id);
        Assert.Equal(0, zero.GetProperty("soNoShow90").GetInt32());
        Assert.Equal(0, zero.GetProperty("soHuyMuon90").GetInt32());
        Assert.Equal(2, flagged.Single(x => x.GetProperty("maKhachHang").GetInt32() == k3.Id).GetProperty("soNoShow90").GetInt32());
    }

    private static async Task<KhachHang> AddCustomer(FoundationFixture fixture, CustomerRiskLevel level = CustomerRiskLevel.NONE, string? phone = null)
    {
        await using var db = fixture.Database.CreateContext();
        var customer = new KhachHang
        {
            HoTen = "Risk contract", SoDienThoai = phone ?? ("09" + Random.Shared.Next(10000000, 99999999)),
            Email = "risk@example.test", MucCanhBao = level, LyDoCanhBao = level == CustomerRiskLevel.NONE ? null : Sentinel,
            CanhBaoAt = level == CustomerRiskLevel.NONE ? null : Now,
            CanhBaoBoiId = level == CustomerRiskLevel.NONE ? null : await db.NhanVienSet.Where(x => x.TenDangNhap == "admin").Select(x => x.Id).SingleAsync()
        };
        db.KhachHangSet.Add(customer);
        await db.SaveChangesAsync();
        return customer;
    }

    private static async Task AddViolation(FoundationFixture fixture, int customerId, DateOnly day, CancellationType type,
        DateTimeOffset? cancelled = null, DateTimeOffset? start = null)
    {
        await using var db = fixture.Database.CreateContext();
        var shift = await db.CaLamViecSet.OrderBy(x => x.Id).FirstAsync();
        var slot = await db.KhungGioDatLichSet.FirstOrDefaultAsync(x => x.Ngay == day && x.CaLamViecId == shift.Id);
        if (slot is null)
        {
            slot = new KhungGioDatLich { Ngay = day, CaLamViecId = shift.Id, TongSlot = 10, TranPhut = 600, MoNhanKhach = true };
            db.KhungGioDatLichSet.Add(slot);
            await db.SaveChangesAsync();
        }
        db.DonDatLichSet.Add(new DonDatLich
        {
            KhachHangId = customerId, KhungGioId = slot.Id, RequestId = Guid.NewGuid(), Fingerprint = "risk-contract",
            TrackingCode = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant(), TenNguoiDat = "Risk contract",
            SoDienThoaiSnapshot = "0901234567", EmailSnapshot = "risk@example.test",
            TrangThai = BookingState.CANCELLED, LoaiHuy = type, HuyAt = cancelled ?? Now,
            BatDauDuKien = start ?? Now.AddHours(1), KetThucDuKien = (start ?? Now).AddHours(4),
            MocCuoiCa = (start ?? Now).AddHours(4), ChinhSachSnapshot = "{}"
        });
        await db.SaveChangesAsync();
    }

    private static async Task<JsonElement> GetJson(HttpClient client, string url)
    {
        using var response = await client.GetAsync(url);
        return await ReadJson(response, HttpStatusCode.OK);
    }

    private static async Task<JsonElement> ReadJson(HttpResponseMessage response, HttpStatusCode expected)
    {
        var raw = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected, $"Expected HTTP {(int)expected}; actual {(int)response.StatusCode}: {raw}");
        using var json = JsonDocument.Parse(raw);
        return json.RootElement.Clone();
    }

    [Fact]
    public async Task E68_UpdateAndClear_RetainsMetadata_IsIdempotent_AndEnforcesAuth()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var customer = await AddCustomer(fixture);
        using var client = await fixture.AdminClientAsync();
        using var set = await client.PutAsJsonAsync($"/api/admin/customers/{customer.Id}/risk-flag",
            Flag("WARNING"));
        var setData = (await ReadJson(set, HttpStatusCode.OK)).GetProperty("data");
        Assert.Equal("WARNING", setData.GetProperty("muc").GetString());
        Assert.Equal(Sentinel, setData.GetProperty("lyDo").GetString());
        Assert.Equal(Now, setData.GetProperty("canhBaoAt").GetDateTimeOffset());
        await AssertAuditCount(fixture, customer.Id, 1);
        var t2 = Now.AddHours(1);
        fixture.Clock.UtcNow = t2;
        var clear = Flag("NONE");
        using var clearResponse = await client.PutAsJsonAsync($"/api/admin/customers/{customer.Id}/risk-flag", clear);
        var cleared = (await ReadJson(clearResponse, HttpStatusCode.OK)).GetProperty("data");
        Assert.Equal("NONE", cleared.GetProperty("muc").GetString());
        Assert.Equal(Sentinel, cleared.GetProperty("lyDo").GetString());
        Assert.Equal(t2, cleared.GetProperty("canhBaoAt").GetDateTimeOffset());
        fixture.Clock.UtcNow = Now.AddHours(2);
        using var retry = await client.PutAsJsonAsync($"/api/admin/customers/{customer.Id}/risk-flag", clear);
        var replay = (await ReadJson(retry, HttpStatusCode.OK)).GetProperty("data");
        Assert.Equal(t2, replay.GetProperty("canhBaoAt").GetDateTimeOffset());
        Assert.Equal(cleared.GetRawText(), replay.GetRawText());
        await AssertAuditCount(fixture, customer.Id, 2);
        using var conflict = await client.PutAsJsonAsync($"/api/admin/customers/{customer.Id}/risk-flag",
            new CustomerRiskFlagUpdateRequest { RequestId = clear.RequestId, Muc = "BLOCKED", LyDo = Sentinel });
        Assert.Equal("IDEMPOTENCY_CONFLICT", (await ReadJson(conflict, HttpStatusCode.Conflict)).GetProperty("errorCode").GetString());
        using var blank = await client.PutAsJsonAsync($"/api/admin/customers/{customer.Id}/risk-flag",
            new CustomerRiskFlagUpdateRequest { RequestId = Guid.NewGuid(), Muc = "NONE", LyDo = "   " });
        Assert.Equal("VALIDATION_FAILED", (await ReadJson(blank, HttpStatusCode.BadRequest)).GetProperty("errorCode").GetString());
        using var missing = await client.PutAsJsonAsync("/api/admin/customers/2147483647/risk-flag", Flag("WARNING"));
        Assert.Equal("NOT_FOUND", (await ReadJson(missing, HttpStatusCode.NotFound)).GetProperty("errorCode").GetString());
        using var staff = await StaffClient(fixture);
        using var deniedList = await staff.GetAsync("/api/admin/customers/risk");
        Assert.Equal(HttpStatusCode.Forbidden, deniedList.StatusCode);
        using var deniedSet = await staff.PutAsJsonAsync($"/api/admin/customers/{customer.Id}/risk-flag", Flag("WARNING"));
        Assert.Equal(HttpStatusCode.Forbidden, deniedSet.StatusCode);
        await using var db = fixture.Database.CreateContext();
        var first = await db.AuditLogSet.Where(x => x.DoiTuongId == customer.Id && x.HanhDong == "CUSTOMER_RISK_SET").OrderBy(x => x.Id).FirstAsync();
        Assert.Equal("NONE", JsonDocument.Parse(first.Truoc!).RootElement.GetProperty("muc").GetString());
        Assert.Equal("WARNING", JsonDocument.Parse(first.Sau!).RootElement.GetProperty("muc").GetString());
    }

    [Fact]
    public async Task E68_ConcurrentUpdatesOnSameCustomer_SerializeUnderRowLock_AndPreserveAuditChain()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var customer = await AddCustomer(fixture);
        var gate = new RiskGate(GateMode.BeforeCustomerLock);
        await using var host = GatedHost(fixture, gate);
        using var client = await AdminClient(fixture, host);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        gate.Armed = true;
        var a = client.PutAsJsonAsync($"/api/admin/customers/{customer.Id}/risk-flag", Flag("WARNING"), deadline.Token);
        var b = client.PutAsJsonAsync($"/api/admin/customers/{customer.Id}/risk-flag", Flag("BLOCKED"), deadline.Token);
        try
        {
            await gate.BothArrived.Task.WaitAsync(deadline.Token);
            gate.Release.TrySetResult();
            using var ra = await a.WaitAsync(deadline.Token);
            using var rb = await b.WaitAsync(deadline.Token);
            await ReadJson(ra, HttpStatusCode.OK);
            await ReadJson(rb, HttpStatusCode.OK);
            await AssertAuditChain(fixture, customer.Id);
        }
        finally { gate.Disarm(); }
    }

    private static CustomerRiskFlagUpdateRequest Flag(string level) =>
        new() { RequestId = Guid.NewGuid(), Muc = level, LyDo = Sentinel };

    private static async Task AssertAuditCount(FoundationFixture fixture, int customerId, int count)
    {
        await using var db = fixture.Database.CreateContext();
        Assert.Equal(count, await db.AuditLogSet.CountAsync(x => x.DoiTuongId == customerId && x.HanhDong == "CUSTOMER_RISK_SET"));
    }

    private static async Task AssertAuditChain(FoundationFixture fixture, int customerId)
    {
        await using var db = fixture.Database.CreateContext();
        var audits = await db.AuditLogSet.Where(x => x.DoiTuongId == customerId && x.HanhDong == "CUSTOMER_RISK_SET").OrderBy(x => x.Id).ToArrayAsync();
        Assert.Equal(2, audits.Length);
        using var before0 = JsonDocument.Parse(audits[0].Truoc!);
        using var after0 = JsonDocument.Parse(audits[0].Sau!);
        using var before1 = JsonDocument.Parse(audits[1].Truoc!);
        using var after1 = JsonDocument.Parse(audits[1].Sau!);
        Assert.Equal("NONE", before0.RootElement.GetProperty("muc").GetString());
        Assert.Equal(after0.RootElement.GetProperty("muc").GetString(), before1.RootElement.GetProperty("muc").GetString());
        var current = await db.KhachHangSet.SingleAsync(x => x.Id == customerId);
        Assert.Equal(current.MucCanhBao.ToString(), after1.RootElement.GetProperty("muc").GetString());
    }

    private static Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> GatedHost(FoundationFixture fixture, RiskGate gate, PausingStorage? storage = null) =>
        fixture.Host.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddDbContext<PetSpa.Api.Data.PetSpaDbContext>(options => options.AddInterceptors(gate));
            Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.Replace(services,
                ServiceDescriptor.Singleton<PetSpa.Api.Services.Storage.IFileStorageService>(storage ?? new PausingStorage()));
            Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.Replace(services,
                ServiceDescriptor.Singleton<IEmailSender>(new SilentEmail()));
        }));

    private static async Task<HttpClient> AdminClient(FoundationFixture fixture, Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> host)
    {
        using var source = await fixture.AdminClientAsync();
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = source.DefaultRequestHeaders.Authorization;
        return client;
    }

    private static async Task<HttpClient> StaffClient(FoundationFixture fixture)
    {
        await using var db = fixture.Database.CreateContext();
        var staff = await db.NhanVienSet.SingleAsync(x => x.TenDangNhap == "staff1");
        using var scope = fixture.Host.Services.CreateScope();
        var token = scope.ServiceProvider.GetRequiredService<PetSpa.Api.Services.Identity.ITokenService>().GenerateToken(staff).Token;
        var client = fixture.Host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private enum GateMode { AfterCustomerReadForRedRepro, BeforeCustomerLock, HoldCustomerRowLock, BeforeEarlyBlocked }

    private sealed class RiskGate(GateMode mode) : Microsoft.EntityFrameworkCore.Diagnostics.DbCommandInterceptor
    {
        public bool Armed { get; set; }
        public TaskCompletionSource BothArrived { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource HolderGranted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource WaiterSent { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int HolderPid { get; private set; }
        public int WaiterPid { get; private set; }
        public bool WaiterRead { get; private set; }
        private int arrivals;
        private int earlyClaimed;
        public TaskCompletionSource BArrived { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool FastPathWasNull { get; private set; }
        private static bool IsRowLock(System.Data.Common.DbCommand command) =>
            command.CommandText.Contains("FROM khach_hang", StringComparison.Ordinal) && command.CommandText.Contains("FOR UPDATE", StringComparison.Ordinal);
        private static bool IsCustomerRead(System.Data.Common.DbCommand command) =>
            command.CommandText.Contains("FROM khach_hang", StringComparison.Ordinal) && !command.CommandText.Contains("SELECT EXISTS", StringComparison.Ordinal);
        public void Disarm() { Armed = false; Release.TrySetResult(); }

        private async Task Arrive(CancellationToken ct)
        {
            if (Interlocked.Increment(ref arrivals) == 2) BothArrived.TrySetResult();
            await Release.Task.WaitAsync(TimeSpan.FromSeconds(20), ct);
        }

        public override async ValueTask<System.Data.Common.DbDataReader> ReaderExecutedAsync(
            System.Data.Common.DbCommand command, Microsoft.EntityFrameworkCore.Diagnostics.CommandExecutedEventData eventData,
            System.Data.Common.DbDataReader result, CancellationToken cancellationToken = default)
        {
            if (Armed && mode == GateMode.BeforeEarlyBlocked && command.CommandText.Contains("FROM don_dat_lich", StringComparison.Ordinal) && !result.HasRows)
                FastPathWasNull = true;
            if (Armed && mode == GateMode.AfterCustomerReadForRedRepro && IsCustomerRead(command))
                await Arrive(cancellationToken);
            return result;
        }

        public override async ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader>> ReaderExecutingAsync(
            System.Data.Common.DbCommand command, Microsoft.EntityFrameworkCore.Diagnostics.CommandEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (Armed && mode == GateMode.HoldCustomerRowLock && IsCustomerRead(command)
                && ((Npgsql.NpgsqlConnection)command.Connection!).ProcessID == WaiterPid)
                WaiterRead = true;
            if (Armed && mode == GateMode.BeforeEarlyBlocked && command.CommandText.Contains("FROM khach_hang", StringComparison.Ordinal)
                && command.CommandText.Contains("SELECT EXISTS", StringComparison.Ordinal) && Interlocked.CompareExchange(ref earlyClaimed, 1, 0) == 0)
            {
                BArrived.TrySetResult();
                await Release.Task.WaitAsync(TimeSpan.FromSeconds(20), cancellationToken);
            }
            return result;
        }

        public override async ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int>> NonQueryExecutingAsync(
            System.Data.Common.DbCommand command, Microsoft.EntityFrameworkCore.Diagnostics.CommandEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (Armed && IsRowLock(command))
            {
                if (mode == GateMode.BeforeCustomerLock) await Arrive(cancellationToken);
                if (mode == GateMode.HoldCustomerRowLock && HolderGranted.Task.IsCompleted)
                {
                    WaiterPid = ((Npgsql.NpgsqlConnection)command.Connection!).ProcessID;
                    WaiterSent.TrySetResult();
                }
            }
            return result;
        }

        public override async ValueTask<int> NonQueryExecutedAsync(
            System.Data.Common.DbCommand command, Microsoft.EntityFrameworkCore.Diagnostics.CommandExecutedEventData eventData,
            int result, CancellationToken cancellationToken = default)
        {
            if (Armed && mode == GateMode.HoldCustomerRowLock && IsRowLock(command) && !HolderGranted.Task.IsCompleted)
            {
                HolderPid = ((Npgsql.NpgsqlConnection)command.Connection!).ProcessID;
                HolderGranted.TrySetResult();
                await Release.Task.WaitAsync(TimeSpan.FromSeconds(20), cancellationToken);
            }
            return result;
        }
    }

    [Fact]
    public async Task E68_RowLock_ContentionBlocksSecondWriterUntilFirstCommits()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var customer = await AddCustomer(fixture);
        var gate = new RiskGate(GateMode.HoldCustomerRowLock);
        await using var host = GatedHost(fixture, gate);
        using var client = await AdminClient(fixture, host);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        gate.Armed = true;
        var holder = client.PutAsJsonAsync($"/api/admin/customers/{customer.Id}/risk-flag", Flag("WARNING"), deadline.Token);
        try
        {
            await gate.HolderGranted.Task.WaitAsync(deadline.Token);
            var waiter = client.PutAsJsonAsync($"/api/admin/customers/{customer.Id}/risk-flag", Flag("BLOCKED"), deadline.Token);
            await gate.WaiterSent.Task.WaitAsync(deadline.Token);
            await using var observer = new Npgsql.NpgsqlConnection(fixture.Database.ConnectionString);
            await observer.OpenAsync(deadline.Token);
            var observed = false;
            while (!observed)
            {
                await using var command = new Npgsql.NpgsqlCommand("SELECT $2 = ANY(pg_blocking_pids($1));", observer);
                command.Parameters.AddWithValue(gate.WaiterPid);
                command.Parameters.AddWithValue(gate.HolderPid);
                observed = (bool)(await command.ExecuteScalarAsync(deadline.Token))!;
                if (!observed) await Task.Delay(20, deadline.Token);
            }
            Assert.NotEqual(gate.HolderPid, gate.WaiterPid);
            Assert.False(waiter.IsCompleted);
            Assert.False(gate.WaiterRead);
            Console.WriteLine($"PostgreSQL contention observed: holderPid={gate.HolderPid}, waiterPid={gate.WaiterPid}; pg_blocking_pids matched.");
            gate.Release.TrySetResult();
            using var first = await holder.WaitAsync(deadline.Token);
            using var second = await waiter.WaitAsync(deadline.Token);
            await ReadJson(first, HttpStatusCode.OK);
            await ReadJson(second, HttpStatusCode.OK);
            Assert.True(gate.WaiterRead);
            await AssertAuditChain(fixture, customer.Id);
        }
        finally { gate.Disarm(); }
    }

    [Fact]
    public async Task PublicCreate_SequentialRetryAfterPostCommitBlock_ReturnsReplaySnapshot()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var scenario = await PublicScenario(fixture);
        var gate = new RiskGate(GateMode.BeforeEarlyBlocked);
        await using var host = GatedHost(fixture, gate);
        using var client = await AdminClient(fixture, host);
        var request = Payload(scenario);
        using var a = await SendBooking(client, "/api/bookings", request);
        var first = (await ReadJson(a, HttpStatusCode.Created)).GetProperty("data");
        await BlockCustomer(client, scenario.CustomerId);
        using var b = await SendBooking(client, "/api/bookings", request);
        var replay = (await ReadJson(b, HttpStatusCode.OK)).GetProperty("data");
        Assert.Equal(first.GetRawText(), replay.GetRawText());
        await AssertReservation(fixture, request.RequestId, scenario.SlotId, 1);
    }

    [Fact]
    public Task PublicCreate_InterleavedRetryAfterFastPathNull_AndPostCommitBlock_Returns200Replay() => InterleavedBlocked(false);

    [Fact]
    public Task PublicCreate_InterleavedConflictAfterFastPathNull_AndPostCommitBlock_Returns409Conflict() => InterleavedBlocked(true);

    private static async Task InterleavedBlocked(bool conflict)
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var scenario = await PublicScenario(fixture);
        var gate = new RiskGate(GateMode.BeforeEarlyBlocked);
        await using var host = GatedHost(fixture, gate);
        using var client = await AdminClient(fixture, host);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var request = Payload(scenario);
        gate.Armed = true;
        var pending = SendBooking(client, "/api/bookings", conflict ? request with { GhiChu = "Different payload" } : request, deadline.Token);
        try
        {
            await AwaitArrival(pending, gate.BArrived.Task, deadline.Token);
            Assert.True(gate.FastPathWasNull);
            using var a = await SendBooking(client, "/api/bookings", request, deadline.Token);
            var first = (await ReadJson(a, HttpStatusCode.Created)).GetProperty("data");
            await BlockCustomer(client, scenario.CustomerId, deadline.Token);
            gate.Release.TrySetResult();
            using var b = await pending.WaitAsync(deadline.Token);
            var second = await ReadJson(b, conflict ? HttpStatusCode.Conflict : HttpStatusCode.OK);
            if (conflict) Assert.Equal("IDEMPOTENCY_CONFLICT", second.GetProperty("errorCode").GetString());
            else Assert.Equal(first.GetRawText(), second.GetProperty("data").GetRawText());
            await AssertReservation(fixture, request.RequestId, scenario.SlotId, 1);
        }
        finally { gate.Disarm(); }
    }

    [Fact]
    public async Task PublicCreate_AdminBlocksDuringUpload_WithNullProofCustomerId_Returns403AndDeletesOrphanPhoto()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var scenario = await PublicScenario(fixture);
        var gate = new RiskGate(GateMode.BeforeEarlyBlocked);
        var storage = new PausingStorage { Pause = true };
        await using var host = GatedHost(fixture, gate, storage);
        using var client = await AdminClient(fixture, host);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var request = Payload(scenario, photo: true);
        await using (var db = fixture.Database.CreateContext())
        {
            var proof = await new BookingProofService(db).ResolveAsync(request, false, deadline.Token);
            Assert.NotNull(proof);
            Assert.Null(proof.CustomerId);
        }
        var pending = SendPhoto(client, request, deadline.Token);
        try
        {
            await AwaitArrival(pending, storage.UploadStarted.Task, deadline.Token);
            await BlockCustomer(client, scenario.CustomerId, deadline.Token);
            storage.Release.TrySetResult();
            using var response = await pending.WaitAsync(deadline.Token);
            var json = await ReadJson(response, HttpStatusCode.Forbidden);
            Assert.Equal("BOOKING_NOT_ALLOWED", json.GetProperty("errorCode").GetString());
            Assert.Equal("Vui lòng liên hệ quầy để đặt lịch.", json.GetProperty("message").GetString());
            await AssertReservation(fixture, request.RequestId, scenario.SlotId, 0);
            Assert.Equal(new[] { PausingStorage.Path }, storage.DeletedPaths);
        }
        finally { storage.Release.TrySetResult(); gate.Disarm(); }
    }

    private sealed record Scenario(int CustomerId, string Phone, int SlotId, int ServiceId, DateOnly Day);

    private static async Task<Scenario> PublicScenario(FoundationFixture fixture, CustomerRiskLevel level = CustomerRiskLevel.NONE)
    {
        var customer = await AddCustomer(fixture, level, "0901234567");
        await using var db = fixture.Database.CreateContext();
        var setting = await db.CauHinhHeThongSet.SingleAsync(x => x.Khoa == "EXTENSION_SETTINGS");
        setting.GiaTri = """{"otpEmail":false,"cocHotel":false,"giuCho":false}""";
        var day = new DateOnly(2035, 1, 16);
        var shift = await db.CaLamViecSet.OrderBy(x => x.Id).FirstAsync();
        var slot = new KhungGioDatLich { Ngay = day, CaLamViecId = shift.Id, MoNhanKhach = true, TongSlot = 10, TranPhut = 600 };
        db.KhungGioDatLichSet.Add(slot);
        var adminId = await db.NhanVienSet.Where(x => x.TenDangNhap == "admin").Select(x => x.Id).SingleAsync();
        db.DangKyCaSet.Add(new DangKyCa
        {
            NhanVienId = adminId, Ngay = day, CaLamViecId = shift.Id, TrangThai = ShiftRegistrationState.APPROVED,
            Dot = new DotDangKyCa { TuNgay = day, DenNgay = day, MoAt = Now.AddDays(-3), DongAt = Now.AddDays(-1), TaoBoiId = adminId }
        });
        await db.SaveChangesAsync();
        var serviceId = await db.DichVuSet.Where(x => x.TenDichVu == "Tắm sấy vệ sinh").Select(x => x.Id).SingleAsync();
        return new Scenario(customer.Id, customer.SoDienThoai, slot.Id, serviceId, day);
    }

    private static BookingCreate Payload(Scenario scenario, bool photo = false) => new(
        Guid.NewGuid(), new Contact("Risk contract", scenario.Phone, "risk@example.test"), scenario.SlotId, scenario.Day,
        [new PetSelection(4m, [new PetSpa.Core.DTOs.Availability.ServiceSelection { MaDichVu = scenario.ServiceId, MaKhungGio = scenario.SlotId }],
            TenThuCung: "Milo", LoaiPet: "CHO", VaccinationFileKey: photo ? "vaccine" : null)]);

    private static async Task BlockCustomer(HttpClient client, int id, CancellationToken ct = default)
    {
        using var response = await client.PutAsJsonAsync($"/api/admin/customers/{id}/risk-flag", Flag("BLOCKED"), ct);
        var json = await ReadJson(response, HttpStatusCode.OK);
        Assert.Equal("BLOCKED", json.GetProperty("data").GetProperty("muc").GetString());
    }

    private static async Task AssertReservation(FoundationFixture fixture, Guid requestId, int slotId, int count)
    {
        await using var db = fixture.Database.CreateContext();
        Assert.Equal(count, await db.DonDatLichSet.CountAsync(x => x.RequestId == requestId));
        var slot = await db.KhungGioDatLichSet.SingleAsync(x => x.Id == slotId);
        Assert.Equal(count, slot.SlotDaDat);
        Assert.Equal(count * 60, slot.PhutDaGiu);
    }

    private static async Task<HttpResponseMessage> SendPhoto(HttpClient client, BookingCreate request, CancellationToken ct)
    {
        using var content = new MultipartFormDataContent();
        content.Add(new StringContent(JsonSerializer.Serialize(request, WireJson), System.Text.Encoding.UTF8, "application/json"), "payload");
        var photo = new ByteArrayContent([0xff, 0xd8, 0xff, 0xe0, 0x00]);
        photo.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/jpeg");
        content.Add(photo, "vaccine", "vaccine.jpg");
        return await client.PostAsync("/api/bookings", content, ct);
    }

    private sealed class PausingStorage : PetSpa.Api.Services.Storage.IFileStorageService
    {
        public const string Path = "risk-contract-upload.jpg";
        public bool Pause { get; init; }
        public TaskCompletionSource UploadStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public List<string> DeletedPaths { get; } = [];
        public async Task<string> UploadPhotoAsync(byte[] content, CancellationToken cancellationToken = default)
        {
            UploadStarted.TrySetResult();
            if (Pause) await Release.Task.WaitAsync(TimeSpan.FromSeconds(20), cancellationToken);
            return Path;
        }
        public Task DeleteAsync(string objectPath, CancellationToken cancellationToken = default) { DeletedPaths.Add(objectPath); return Task.CompletedTask; }
        public Task<Uri> CreateReadUrlAsync(string objectPath, CancellationToken cancellationToken = default) => Task.FromResult(new Uri("https://example.test/risk-photo"));
    }

    private sealed class SilentEmail : IEmailSender
    {
        public Task SendTrackingCodeAsync(string recipient, string trackingCode, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task SendBookingConfirmedAsync(string recipient, string trackingCode, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task SendTrackingResendAsync(string recipient, string trackingCode, CancellationToken ct) => Task.CompletedTask;
        public Task SendRefundConfirmedAsync(string recipient, string trackingCode, int refundId, decimal amount, DateTimeOffset refundedAt, CancellationToken ct) => Task.CompletedTask;
    }
    private static readonly JsonSerializerOptions WireJson = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    private static Task<HttpResponseMessage> SendBooking(HttpClient client, string url, BookingCreate request, CancellationToken ct = default) =>
        client.PostAsJsonAsync(url, request, WireJson, ct);

    private static async Task AwaitArrival(Task<HttpResponseMessage> request, Task arrival, CancellationToken ct)
    {
        var timeout = Task.Delay(TimeSpan.FromSeconds(20), ct);
        var winner = await Task.WhenAny(request, arrival, timeout);
        if (winner == request)
        {
            using var response = await request;
            Assert.Fail($"Request completed before barrier arrival: HTTP {(int)response.StatusCode}; {await response.Content.ReadAsStringAsync()}");
        }
        if (winner == timeout) throw new TimeoutException("Test barrier did not arrive.");
        await arrival;
    }
    [Theory]
    [InlineData(CustomerRiskLevel.WARNING)]
    [InlineData(CustomerRiskLevel.BLOCKED)]
    public Task InternalProjections_ReturnCanhBaoForBothWarningAndBlocked_AcrossAllFiveEndpoints(CustomerRiskLevel level) =>
        InternalProjection(level, false);

    [Fact]
    public Task InternalProjections_ReturnExplicitJsonNull_ForClearedNoneCustomer_AcrossAllFiveEndpoints() =>
        InternalProjection(CustomerRiskLevel.NONE, true);

    private static async Task InternalProjection(CustomerRiskLevel level, bool clear)
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var scenario = await PublicScenario(fixture, level);
        var gate = new RiskGate(GateMode.BeforeEarlyBlocked);
        await using var host = GatedHost(fixture, gate);
        using var client = await AdminClient(fixture, host);
        if (clear)
        {
            using var set = await client.PutAsJsonAsync($"/api/admin/customers/{scenario.CustomerId}/risk-flag", Flag("WARNING"));
            await ReadJson(set, HttpStatusCode.OK);
            fixture.Clock.UtcNow = Now.AddMinutes(1);
            using var remove = await client.PutAsJsonAsync($"/api/admin/customers/{scenario.CustomerId}/risk-flag", Flag("NONE"));
            var removed = (await ReadJson(remove, HttpStatusCode.OK)).GetProperty("data");
            Assert.Equal(Sentinel, removed.GetProperty("lyDo").GetString());
            Assert.Equal(Now.AddMinutes(1), removed.GetProperty("canhBaoAt").GetDateTimeOffset());
        }
        var payload = Payload(scenario) with { MaKhachHang = scenario.CustomerId };
        using var create = await SendBooking(client, "/api/internal/bookings", payload);
        var created = (await ReadJson(create, HttpStatusCode.Created)).GetProperty("data");
        var bookingId = created.GetProperty("maDon").GetInt32();
        Assert.True(bookingId > 0);
        AssertBadge(created, level);
        int petId;
        await using (var db = fixture.Database.CreateContext())
        {
            var booking = await db.DonDatLichSet.Include(x => x.ChiTietDonDonDatLichItems).SingleAsync(x => x.Id == bookingId);
            Assert.Equal(scenario.CustomerId, booking.KhachHangId);
            booking.TrangThai = BookingState.IN_PROGRESS;
            var pet = Assert.Single(booking.ChiTietDonDonDatLichItems);
            pet.TrangThaiChamSoc = PetCareState.WAITING;
            pet.NhanVienId = await db.NhanVienSet.Where(x => x.TenDangNhap == "admin").Select(x => x.Id).SingleAsync();
            petId = pet.Id;
            await db.SaveChangesAsync();
        }
        var lookup = (await GetJson(client, "/api/internal/customers/lookup?soDienThoai=" + scenario.Phone)).GetProperty("data").EnumerateArray()
            .Single(x => x.GetProperty("maKhachHang").GetInt32() == scenario.CustomerId);
        AssertBadge(lookup, level);
        var list = (await GetJson(client, "/api/internal/bookings?trangThai=IN_PROGRESS")).GetProperty("data").GetProperty("items").EnumerateArray()
            .Single(x => x.GetProperty("maDon").GetInt32() == bookingId);
        AssertBadge(list, level);
        var detail = (await GetJson(client, $"/api/internal/bookings/{bookingId}")).GetProperty("data");
        Assert.Equal(bookingId, detail.GetProperty("maDon").GetInt32());
        AssertBadge(detail, level);
        var care = (await GetJson(client, "/api/internal/care-tasks")).GetProperty("data").GetProperty("items").EnumerateArray()
            .Single(x => x.GetProperty("maChiTietDon").GetInt32() == petId);
        AssertBadge(care, level);
    }

    private static void AssertBadge(JsonElement row, CustomerRiskLevel level)
    {
        Assert.True(row.TryGetProperty("canhBao", out var badge), "Explicit canhBao property is required.");
        if (level == CustomerRiskLevel.NONE) Assert.Equal(JsonValueKind.Null, badge.ValueKind);
        else
        {
            Assert.Equal(level.ToString(), badge.GetProperty("muc").GetString());
            Assert.Equal(Sentinel, badge.GetProperty("lyDo").GetString());
        }
    }

    [Fact]
    public async Task PublicCreate_WarningSucceedsWithoutRiskFields()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var scenario = await PublicScenario(fixture, CustomerRiskLevel.WARNING);
        await using var host = GatedHost(fixture, new RiskGate(GateMode.BeforeEarlyBlocked));
        using var client = host.CreateClient();
        var request = Payload(scenario);
        using var response = await SendBooking(client, "/api/bookings", request);
        var json = await ReadJson(response, HttpStatusCode.Created);
        Assert.True(json.GetProperty("success").GetBoolean());
        await using var db = fixture.Database.CreateContext();
        var booking = await db.DonDatLichSet.SingleAsync(x => x.RequestId == request.RequestId);
        Assert.Equal(booking.Id, json.GetProperty("data").GetProperty("maDon").GetInt32());
        AssertPublicPrivacy(json);
    }

    [Fact]
    public async Task PublicCreate_BlockedReturnsGeneric403WithoutRiskFields()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var scenario = await PublicScenario(fixture, CustomerRiskLevel.BLOCKED);
        await using var host = GatedHost(fixture, new RiskGate(GateMode.BeforeEarlyBlocked));
        using var client = host.CreateClient();
        var request = Payload(scenario);
        using var response = await SendBooking(client, "/api/bookings", request);
        var json = await ReadJson(response, HttpStatusCode.Forbidden);
        Assert.False(json.GetProperty("success").GetBoolean());
        Assert.Equal("BOOKING_NOT_ALLOWED", json.GetProperty("errorCode").GetString());
        Assert.Equal("Vui lòng liên hệ quầy để đặt lịch.", json.GetProperty("message").GetString());
        Assert.DoesNotContain("BLOCKED", json.GetRawText());
        await AssertReservation(fixture, request.RequestId, scenario.SlotId, 0);
        AssertPublicPrivacy(json);
    }

    [Fact]
    public Task TrackingLookup_ValidPairReturnsSuccessWithoutRiskFields() => TrackingPrivacy(false);

    [Fact]
    public Task TrackingCancel_EligibleBookingReturnsSuccessWithoutRiskFields() => TrackingPrivacy(true);

    private static async Task TrackingPrivacy(bool cancel)
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var scenario = await PublicScenario(fixture, CustomerRiskLevel.WARNING);
        await using var host = GatedHost(fixture, new RiskGate(GateMode.BeforeEarlyBlocked));
        using var admin = await AdminClient(fixture, host);
        var request = Payload(scenario) with { MaKhachHang = scenario.CustomerId };
        using var create = await SendBooking(admin, "/api/internal/bookings", request);
        var created = (await ReadJson(create, HttpStatusCode.Created)).GetProperty("data");
        var bookingId = created.GetProperty("maDon").GetInt32();
        var tracking = created.GetProperty("trackingCode").GetString();
        await using (var before = fixture.Database.CreateContext())
        {
            var booking = await before.DonDatLichSet.SingleAsync(x => x.Id == bookingId);
            Assert.Equal(BookingState.CONFIRMED, booking.TrangThai);
            Assert.True(booking.BatDauDuKien - Now >= TimeSpan.FromHours(2));
        }
        using var client = host.CreateClient();
        using var response = cancel
            ? await client.PostAsJsonAsync("/api/tracking/cancel", new { soDienThoai = scenario.Phone, trackingCode = tracking, requestId = Guid.NewGuid(), lyDo = "Customer cancelled" })
            : await client.PostAsJsonAsync("/api/tracking/lookup", new { soDienThoai = scenario.Phone, trackingCode = tracking });
        var json = await ReadJson(response, HttpStatusCode.OK);
        Assert.True(json.GetProperty("success").GetBoolean());
        Assert.Equal(bookingId, json.GetProperty("data").GetProperty("maDon").GetInt32());
        Assert.Equal(tracking, json.GetProperty("data").GetProperty("trackingCode").GetString());
        await using var db = fixture.Database.CreateContext();
        var persisted = await db.DonDatLichSet.SingleAsync(x => x.Id == bookingId);
        Assert.Equal(cancel ? BookingState.CANCELLED : BookingState.CONFIRMED, persisted.TrangThai);
        if (cancel)
        {
            var audit = await db.AuditLogSet.SingleAsync(x => x.HanhDong == "TRACKING_CANCEL" && x.DoiTuongId == bookingId);
            Assert.Null(audit.ActorId);
            Assert.Equal("CUSTOMER", audit.ActorLoai);
        }
        AssertPublicPrivacy(json);
    }

    private static void AssertPublicPrivacy(JsonElement json)
    {
        Assert.DoesNotContain(Sentinel, json.GetRawText());
        void Visit(JsonElement node)
        {
            if (node.ValueKind == JsonValueKind.Object)
                foreach (var property in node.EnumerateObject())
                {
                    Assert.NotEqual("canhBao", property.Name);
                    Visit(property.Value);
                }
            else if (node.ValueKind == JsonValueKind.Array)
                foreach (var item in node.EnumerateArray()) Visit(item);
        }
        Visit(json);
    }

    [Fact]
    public async Task Bug6C01_DuplicatePhonePublicBooking_ResolvesWarningAcrossE05E06E10aE10bE38_AndExposesMocCuoiCa()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var scenario = await PublicScenario(fixture, CustomerRiskLevel.WARNING);
        await using var host = GatedHost(fixture, new RiskGate(GateMode.BeforeEarlyBlocked));
        using var publicClient = host.CreateClient();
        using var admin = await AdminClient(fixture, host);

        // Public E04 with same phone & different name/email creates a new NONE KhachHang row
        var publicReq = Payload(scenario) with { LienHe = new Contact("Khách Trùng SĐT", scenario.Phone, "dup-smoke@example.test") };
        using var publicRes = await SendBooking(publicClient, "/api/bookings", publicReq);
        var publicJson = await ReadJson(publicRes, HttpStatusCode.Created);
        AssertPublicPrivacy(publicJson);
        var bookingId = publicJson.GetProperty("data").GetProperty("maDon").GetInt32();

        int petId;
        await using (var db = fixture.Database.CreateContext())
        {
            var booking = await db.DonDatLichSet.Include(x => x.ChiTietDonDonDatLichItems).SingleAsync(x => x.Id == bookingId);
            Assert.NotEqual(scenario.CustomerId, booking.KhachHangId);
            booking.TrangThai = BookingState.IN_PROGRESS;
            var pet = Assert.Single(booking.ChiTietDonDonDatLichItems);
            pet.TrangThaiChamSoc = PetCareState.WAITING;
            pet.NhanVienId = await db.NhanVienSet.Where(x => x.TenDangNhap == "admin").Select(x => x.Id).SingleAsync();
            petId = pet.Id;
            await db.SaveChangesAsync();
        }

        var lookupItems = (await GetJson(admin, "/api/internal/customers/lookup?soDienThoai=" + scenario.Phone))
            .GetProperty("data").EnumerateArray().ToArray();
        Assert.Equal(2, lookupItems.Length);
        foreach (var item in lookupItems) AssertBadge(item, CustomerRiskLevel.WARNING);

        var e10a = (await GetJson(admin, "/api/internal/bookings?trangThai=IN_PROGRESS"))
            .GetProperty("data").GetProperty("items").EnumerateArray()
            .Single(x => x.GetProperty("maDon").GetInt32() == bookingId);
        AssertBadge(e10a, CustomerRiskLevel.WARNING);
        Assert.True(e10a.TryGetProperty("mocCuoiCa", out var mocA) && mocA.ValueKind == JsonValueKind.String);

        var e10b = (await GetJson(admin, $"/api/internal/bookings/{bookingId}")).GetProperty("data");
        AssertBadge(e10b, CustomerRiskLevel.WARNING);
        Assert.True(e10b.TryGetProperty("mocCuoiCa", out var mocB) && mocB.ValueKind == JsonValueKind.String);

        var e38 = (await GetJson(admin, "/api/internal/care-tasks"))
            .GetProperty("data").GetProperty("items").EnumerateArray()
            .Single(x => x.GetProperty("maChiTietDon").GetInt32() == petId);
        AssertBadge(e38, CustomerRiskLevel.WARNING);

        var internalReq = Payload(scenario);
        using var e05Res = await SendBooking(admin, "/api/internal/bookings", internalReq);
        var e05Data = (await ReadJson(e05Res, HttpStatusCode.Created)).GetProperty("data");
        AssertBadge(e05Data, CustomerRiskLevel.WARNING);
        Assert.True(e05Data.TryGetProperty("mocCuoiCa", out var moc05) && moc05.ValueKind == JsonValueKind.String);
    }

    [Fact]
    public async Task E67_E68_PhoneGroupingAndSync_RespectsPrecedence_ExcludesFlaggedFromSuggested_AndReplaysAfterSoftDelete()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var phoneFlagged = "0903331111";
        var khWarn = await AddCustomer(fixture, CustomerRiskLevel.WARNING, phoneFlagged);
        var khBlock = await AddCustomer(fixture, CustomerRiskLevel.BLOCKED, phoneFlagged);
        var khSiblingNone = await AddCustomer(fixture, CustomerRiskLevel.NONE, phoneFlagged);

        var phoneSuggested = "0903332222";
        var khSug1 = await AddCustomer(fixture, CustomerRiskLevel.NONE, phoneSuggested);
        var khSug2 = await AddCustomer(fixture, CustomerRiskLevel.NONE, phoneSuggested);
        await AddViolation(fixture, khSug1.Id, new DateOnly(2035, 1, 14), CancellationType.NO_SHOW);
        await AddViolation(fixture, khSug2.Id, new DateOnly(2035, 1, 13), CancellationType.NO_SHOW);
        await AddViolation(fixture, khSiblingNone.Id, new DateOnly(2035, 1, 12), CancellationType.NO_SHOW);
        await AddViolation(fixture, khSiblingNone.Id, new DateOnly(2035, 1, 11), CancellationType.NO_SHOW);

        using var client = await fixture.AdminClientAsync();
        var flaggedData = (await GetJson(client, "/api/admin/customers/risk?loai=FLAGGED")).GetProperty("data");
        Assert.Equal(1, flaggedData.GetProperty("tongSo").GetInt32());
        var repFlagged = Assert.Single(flaggedData.GetProperty("items").EnumerateArray());
        Assert.Equal(khBlock.Id, repFlagged.GetProperty("maKhachHang").GetInt32());
        Assert.Equal("BLOCKED", repFlagged.GetProperty("muc").GetString());
        Assert.Equal(2, repFlagged.GetProperty("soNoShow90").GetInt32());

        var suggestedData = (await GetJson(client, "/api/admin/customers/risk?loai=SUGGESTED")).GetProperty("data");
        Assert.Equal(1, suggestedData.GetProperty("tongSo").GetInt32());
        var repSug = Assert.Single(suggestedData.GetProperty("items").EnumerateArray());
        Assert.Equal(khSug1.Id, repSug.GetProperty("maKhachHang").GetInt32());
        Assert.Equal(2, repSug.GetProperty("soNoShow90").GetInt32());

        // Clear via sibling NONE row khSiblingNone -> syncs all 3 rows, writes 1 AuditLog with Truoc.muc == BLOCKED
        var clearReq = Flag("NONE");
        using var clearRes = await client.PutAsJsonAsync($"/api/admin/customers/{khSiblingNone.Id}/risk-flag", clearReq);
        await ReadJson(clearRes, HttpStatusCode.OK);
        await using (var db = fixture.Database.CreateContext())
        {
            var rows = await db.KhachHangSet.Where(x => x.SoDienThoai == phoneFlagged).ToListAsync();
            Assert.Equal(3, rows.Count);
            Assert.All(rows, r => Assert.Equal(CustomerRiskLevel.NONE, r.MucCanhBao));
            var audit = await db.AuditLogSet.SingleAsync(x => x.HanhDong == "CUSTOMER_RISK_SET" && x.RequestId == clearReq.RequestId);
            Assert.Equal("BLOCKED", JsonDocument.Parse(audit.Truoc!).RootElement.GetProperty("muc").GetString());
            Assert.Equal("NONE", JsonDocument.Parse(audit.Sau!).RootElement.GetProperty("muc").GetString());
            rows.Single(r => r.Id == khSiblingNone.Id).DeletedAt = Now.AddMinutes(5);
            await db.SaveChangesAsync();
        }

        // Replay after soft-delete still returns 200 OK without new AuditLog
        using var replayRes = await client.PutAsJsonAsync($"/api/admin/customers/{khSiblingNone.Id}/risk-flag", clearReq);
        await ReadJson(replayRes, HttpStatusCode.OK);
        await AssertAuditCount(fixture, khSiblingNone.Id, 1);

        // Empty RequestId -> 400
        using var emptyReqRes = await client.PutAsJsonAsync($"/api/admin/customers/{khWarn.Id}/risk-flag",
            new CustomerRiskFlagUpdateRequest { RequestId = Guid.Empty, Muc = "WARNING", LyDo = Sentinel });
        Assert.Equal("VALIDATION_FAILED", (await ReadJson(emptyReqRes, HttpStatusCode.BadRequest)).GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task ReadEndpoints_ExecuteConstantSqlQueries_ZeroNPlusOne()
    {
        async Task<(int E06, int E10a, int E38, int E67Flagged, int E67Suggested)> MeasureAsync(int distinctPhones)
        {
            await using var fixture = await FoundationTestSupport.CreateAsync(Now);
            var counter = new SqlQueryCounter();
            await using var host = fixture.Host.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
                s.AddDbContext<PetSpa.Api.Data.PetSpaDbContext>(o => o.AddInterceptors(counter))));
            using var client = await AdminClient(fixture, host);

            var today = new DateOnly(2035, 1, 15);
            await using (var db = fixture.Database.CreateContext())
            {
                var shift = await db.CaLamViecSet.OrderBy(x => x.Id).FirstAsync();
                var adminId = await db.NhanVienSet.Where(x => x.TenDangNhap == "admin").Select(x => x.Id).SingleAsync();
                var slot = new KhungGioDatLich { Ngay = today.AddDays(1), CaLamViecId = shift.Id, MoNhanKhach = true, TongSlot = 20, TranPhut = 1200 };
                db.KhungGioDatLichSet.Add(slot);
                await db.SaveChangesAsync();

                for (var i = 0; i < distinctPhones; i++)
                {
                    var phone = $"09110000{i:D2}";
                    var kh = new KhachHang
                    {
                        HoTen = $"N1-{i}", SoDienThoai = phone, Email = $"n{i}@example.test",
                        MucCanhBao = CustomerRiskLevel.WARNING, LyDoCanhBao = Sentinel, CanhBaoAt = Now, CanhBaoBoiId = adminId
                    };
                    var pet = new ThuCung { KhachHang = kh, TenThuCung = $"Pet-{i}", LoaiPet = PetType.CHO, CanNang = 4m };
                    var booking = new DonDatLich
                    {
                        KhachHang = kh, KhungGioId = slot.Id, RequestId = Guid.NewGuid(), Fingerprint = $"n1-{i}",
                        TrackingCode = $"N1{i:D6}", TenNguoiDat = kh.HoTen, SoDienThoaiSnapshot = phone, EmailSnapshot = kh.Email,
                        TrangThai = BookingState.IN_PROGRESS, BatDauDuKien = Now.AddDays(1), KetThucDuKien = Now.AddDays(1).AddHours(2),
                        MocCuoiCa = Now.AddDays(1).AddHours(4), ChinhSachSnapshot = "{}"
                    };
                    booking.ChiTietDonDonDatLichItems.Add(new ChiTietDon
                    {
                        ThuCung = pet, TenPetSnapshot = pet.TenThuCung, CanNangKhaiBao = 4m,
                        TrangThaiChamSoc = PetCareState.WAITING, NhanVienId = adminId
                    });
                    db.DonDatLichSet.Add(booking);

                    var sug = new KhachHang { HoTen = $"Sug-{i}", SoDienThoai = $"09220000{i:D2}", Email = $"s{i}@example.test" };
                    db.KhachHangSet.Add(sug);
                    await db.SaveChangesAsync();
                    await AddViolation(fixture, sug.Id, today.AddDays(-1), CancellationType.NO_SHOW);
                    await AddViolation(fixture, sug.Id, today.AddDays(-2), CancellationType.NO_SHOW);
                }
            }

            async Task<int> CountGet(string url)
            {
                counter.Reset();
                await GetJson(client, url);
                return counter.Count;
            }

            return (
                await CountGet("/api/internal/customers/lookup?soDienThoai=0911000000"),
                await CountGet("/api/internal/bookings?trangThai=IN_PROGRESS&kichThuocTrang=20"),
                await CountGet("/api/internal/care-tasks?kichThuocTrang=20"),
                await CountGet("/api/admin/customers/risk?loai=FLAGGED&page=1&size=20"),
                await CountGet("/api/admin/customers/risk?loai=SUGGESTED&page=1&size=20")
            );
        }

        var one = await MeasureAsync(1);
        var five = await MeasureAsync(5);
        Assert.Equal(one.E06, five.E06);
        Assert.Equal(one.E10a, five.E10a);
        Assert.Equal(one.E38, five.E38);
        Assert.Equal(one.E67Flagged, five.E67Flagged);
        Assert.Equal(one.E67Suggested, five.E67Suggested);
    }

    private sealed class SqlQueryCounter : Microsoft.EntityFrameworkCore.Diagnostics.DbCommandInterceptor
    {
        private int count;
        public int Count => Volatile.Read(ref count);
        public void Reset() => Interlocked.Exchange(ref count, 0);
        public override ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader>> ReaderExecutingAsync(
            System.Data.Common.DbCommand command, Microsoft.EntityFrameworkCore.Diagnostics.CommandEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref count);
            return ValueTask.FromResult(result);
        }
    }
}

