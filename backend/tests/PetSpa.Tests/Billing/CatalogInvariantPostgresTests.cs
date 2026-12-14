using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PetSpa.Core.DTOs.Billing;
using PetSpa.Tests.Foundation;
using static PetSpa.Tests.Billing.CatalogPostgresSupport;

namespace PetSpa.Tests.Billing;

public sealed class CatalogInvariantPostgresTests
{
    private static readonly DateTimeOffset Now = new(2035, 1, 1, 1, 30, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("create", true)]
    [InlineData("create", false)]
    [InlineData("reactivate", true)]
    [InlineData("reactivate", false)]
    [InlineData("replace", true)]
    [InlineData("replace", false)]
    public async Task CompositionInvariant_BothCommitOrders(string action, bool serviceFirst)
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var data = await PrepareAsync(fixture, action);
        using var client = await fixture.AdminClientAsync();
        var comboRequest = Guid.NewGuid();
        var serviceRequest = Guid.NewGuid();
        using var first = await SendAsync(client, data, action, serviceFirst, serviceFirst ? serviceRequest : comboRequest);
        using var second = await SendAsync(client, data, action, !serviceFirst, serviceFirst ? comboRequest : serviceRequest);
        await AssertOutcomeAsync(fixture, data, action, serviceFirst, first, second, comboRequest, serviceRequest);
    }

    [Theory]
    [InlineData("create", true)]
    [InlineData("create", false)]
    [InlineData("reactivate", true)]
    [InlineData("reactivate", false)]
    [InlineData("replace", true)]
    [InlineData("replace", false)]
    public async Task CompositionLock_ContentionProtectsRace(string action, bool serviceFirst)
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var data = await PrepareAsync(fixture, action);
        var gate = new Gate();
        await using var firstHost = WithBarrier(fixture, new CatalogBarrier(gate, "holder", BarrierMode.HoldCompositionLock, holder: true));
        await using var secondHost = WithBarrier(fixture, new CatalogBarrier(gate, "waiter", BarrierMode.HoldCompositionLock));
        using var firstClient = await ClientAsync(fixture, firstHost);
        using var secondClient = await ClientAsync(fixture, secondHost, data.SecondActor);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var comboRequest = Guid.NewGuid();
        var serviceRequest = Guid.NewGuid();
        var first = SendAsync(firstClient, data, action, serviceFirst, serviceFirst ? serviceRequest : comboRequest, deadline.Token);
        Task<HttpResponseMessage>? second = null;
        try
        {
            await gate.HolderGranted.Task.WaitAsync(Deadline, deadline.Token);
            second = SendAsync(secondClient, data, action, !serviceFirst, serviceFirst ? comboRequest : serviceRequest, deadline.Token);
            await gate.WaiterSent.Task.WaitAsync(Deadline, deadline.Token);
            using var observe = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token);
            observe.CancelAfter(Deadline);
            await WaitForCompositionLockWaiterAsync(fixture.Database.ConnectionString, CompositionKey, gate.HolderPid, gate.WaiterPid, observe.Token);
            Assert.NotEqual(gate.HolderPid, gate.WaiterPid);
            Assert.False(second.IsCompleted);
            Assert.Equal(0, gate.WaiterProtectedQueries);
            gate.Disarm();
            using var firstResponse = await first.WaitAsync(Deadline);
            using var secondResponse = await second.WaitAsync(Deadline);
            await AssertOutcomeAsync(fixture, data, action, serviceFirst, firstResponse, secondResponse, comboRequest, serviceRequest);
        }
        finally
        {
            gate.Disarm();
            await deadline.CancelAsync();
            try { using var response = await first; } catch (OperationCanceledException) { }
            if (second is not null) { try { using var response = await second; } catch (OperationCanceledException) { } }
        }
    }

    [Fact]
    public async Task InactiveDraft_AllowsInactiveMemberButCannotReactivateWithoutReplacement()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var data = await PrepareAsync(fixture, "reactivate");
        await using (var db = fixture.Database.CreateContext())
        {
            (await db.DichVuSet.SingleAsync(x => x.Id == data.B)).IsActive = false;
            await db.SaveChangesAsync();
        }
        using var client = await fixture.AdminClientAsync();
        using var draft = await client.PatchAsJsonAsync($"/api/admin/combos/{data.Combo}", new ComboPatchRequest
        { RequestId = Guid.NewGuid(), TenCombo = "Inactive draft edited" }, Json);
        Assert.Equal(HttpStatusCode.OK, draft.StatusCode);
        using var reactivate = await client.PatchAsJsonAsync($"/api/admin/combos/{data.Combo}", new ComboPatchRequest
        { RequestId = Guid.NewGuid(), DangHoatDong = true }, Json);
        await AssertErrorAsync(reactivate, HttpStatusCode.BadRequest, "VALIDATION_FAILED", "maDichVu");
    }

    [Fact]
    public async Task LegacyAudit_RepairsOrDisablesInvalidCombosWithoutRewritingBookedSnapshots()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var data = await PrepareAsync(fixture, "reactivate");
        int emptyCombo;
        int bookingId;
        await using (var db = fixture.Database.CreateContext())
        {
            (await db.ComboSet.SingleAsync(x => x.Id == data.Combo)).IsActive = true;
            (await db.DichVuSet.SingleAsync(x => x.Id == data.B)).IsActive = false;
            var empty = new PetSpa.Core.Entities.Billing.Combo { TenCombo = "Legacy empty", IsActive = true };
            db.ComboSet.Add(empty);
            var booking = await fixture.AddBookingAsync(db);
            var line = booking.ChiTietDonDonDatLichItems.Single().DichVuTrongDonChiTietDonItems.Single();
            booking.ChiTietDonDonDatLichItems.Single().TrangThaiChamSoc = PetSpa.Core.Enums.PetCareState.CANCELLED;
            line.TenSnapshot = "Booked combo";
            line.GiaChot = 200000m;
            line.SizeChot = PetSpa.Core.Enums.SizeBand.M;
            line.TrangThai = PetSpa.Core.Enums.OrderServiceState.HOAN_TAT;
            booking.TongTamTinh = 200000m;
            line.DichVuId = null;
            line.ComboId = data.Combo;
            line.ThanhPhanDichVuTrongDonDichVuTrongDonItems.Add(new PetSpa.Core.Entities.Billing.ThanhPhanDichVuTrongDon
            { DichVuId = data.B, TenSnapshot = "Booked B", GiaLeSizeSnapshot = "{\"M\":200000}", ThoiLuongSnapshot = 60, TrangThai = PetSpa.Core.Enums.OrderServiceState.HOAN_TAT });
            await db.SaveChangesAsync();
            emptyCombo = empty.Id;
            bookingId = booking.Id;
        }
        var before = await BookingSnapshotAsync(fixture, bookingId);
        var violations = await AuditAsync(fixture);
        Assert.Contains((data.Combo, (int?)data.B, "INACTIVE_SERVICE"), violations);
        Assert.Contains((emptyCombo, (int?)null, "EMPTY_COMPOSITION"), violations);
        using var client = await fixture.AdminClientAsync();
        using var repair = await client.PatchAsJsonAsync($"/api/admin/combos/{data.Combo}",
            new ComboPatchRequest { RequestId = Guid.NewGuid(), MaDichVu = [data.A], TenCombo = "Current renamed combo", BangGia = Prices().Select(p => new SizePriceInput { MaSize = p.MaSize, DonGia = 500000m }).ToList() }, Json);
        using var disable = await client.PatchAsJsonAsync($"/api/admin/combos/{emptyCombo}",
            new ComboPatchRequest { RequestId = Guid.NewGuid(), DangHoatDong = false }, Json);
        Assert.Equal(HttpStatusCode.OK, repair.StatusCode);
        Assert.Equal(HttpStatusCode.OK, disable.StatusCode);
        using var renameService = await client.PatchAsJsonAsync($"/api/admin/services/{data.B}",
            new ServicePatchRequest { RequestId = Guid.NewGuid(), TenDichVu = "Current renamed B" }, Json);
        Assert.Equal(HttpStatusCode.OK, renameService.StatusCode);
        Assert.Empty(await AuditAsync(fixture));
        Assert.Equal(before, await BookingSnapshotAsync(fixture, bookingId));
        using var catalog = await client.GetAsync("/api/catalog");
        Assert.Equal(HttpStatusCode.OK, catalog.StatusCode);
        using var json = JsonDocument.Parse(await catalog.Content.ReadAsStringAsync());
        var combos = json.RootElement.GetProperty("data").GetProperty("combo").EnumerateArray().ToArray();
        Assert.DoesNotContain(combos, x => x.GetProperty("maCombo").GetInt32() == emptyCombo);
        using var invoice = await client.PostAsJsonAsync($"/api/internal/bookings/{bookingId}/invoices", new { requestId = Guid.NewGuid() });
        Assert.True(invoice.StatusCode == HttpStatusCode.Created, await invoice.Content.ReadAsStringAsync());
        using var invoiceJson = JsonDocument.Parse(await invoice.Content.ReadAsStringAsync());
        var invoiceData = invoiceJson.RootElement.GetProperty("data");
        Assert.Equal(200000m, invoiceData.GetProperty("tongTien").GetDecimal());
        var invoiceLine = Assert.Single(invoiceData.GetProperty("dongTien").EnumerateArray());
        Assert.Equal("Booked combo", invoiceLine.GetProperty("tenKhoan").GetString());
        Assert.Equal(200000m, invoiceLine.GetProperty("donGia").GetDecimal());
        Assert.Equal("M", invoiceLine.GetProperty("size").GetString());
        Assert.Equal("Thành phần combo đã làm: Booked B", invoiceLine.GetProperty("dienGiai").GetString());
        var repaired = combos.Single(x => x.GetProperty("maCombo").GetInt32() == data.Combo);
        Assert.Equal(new[] { data.A }, repaired.GetProperty("thanhPhan").EnumerateArray().Select(x => x.GetProperty("maDichVu").GetInt32()));
    }

    private static async Task<string> BookingSnapshotAsync(FoundationFixture fixture, int bookingId)
    {
        await using var db = fixture.Database.CreateContext();
        return JsonSerializer.Serialize(new
        {
            Booking = await db.DonDatLichSet.Where(x => x.Id == bookingId).Select(x => new { x.ChinhSachSnapshot, x.TongTamTinh }).SingleAsync(),
            Lines = await db.DichVuTrongDonSet.Where(x => x.ChiTietDon.DonDatLichId == bookingId)
                .Select(x => new { x.TenSnapshot, x.BangGiaSizeSnapshot, x.ThoiLuongSnapshot, x.SizeChot, x.GiaChot,
                    Parts = x.ThanhPhanDichVuTrongDonDichVuTrongDonItems.OrderBy(p => p.Id)
                        .Select(p => new { p.DichVuId, p.TenSnapshot, p.GiaLeSizeSnapshot, p.ThoiLuongSnapshot }).ToArray() }).ToListAsync()
        });
    }

    private static async Task<List<(int Combo, int? Service, string Reason)>> AuditAsync(FoundationFixture fixture)
    {
        var script = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "TestData", "audit-active-combos.sql"));
        await using var connection = new Npgsql.NpgsqlConnection(fixture.Database.ConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var readOnly = new Npgsql.NpgsqlCommand("SET TRANSACTION READ ONLY", connection, transaction))
            await readOnly.ExecuteNonQueryAsync();
        await using var command = new Npgsql.NpgsqlCommand(script, connection, transaction);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<(int, int?, string)>();
        while (await reader.ReadAsync()) rows.Add((reader.GetInt32(0), reader.IsDBNull(1) ? null : reader.GetInt32(1), reader.GetString(2)));
        return rows;
    }
    private static async Task<(int A, int B, int C, int Combo, int SecondActor)> PrepareAsync(FoundationFixture fixture, string action)
    {
        var data = await SeedAsync(fixture, comboActive: action != "reactivate");
        if (action == "reactivate")
        {
            await using var db = fixture.Database.CreateContext();
            db.ChiTietComboSet.Add(new PetSpa.Core.Entities.Billing.ChiTietCombo { ComboId = data.Combo, DichVuId = data.B });
            await db.SaveChangesAsync();
        }
        return data;
    }

    private static Task<HttpResponseMessage> SendAsync(HttpClient client, (int A, int B, int C, int Combo, int SecondActor) data,
        string action, bool service, Guid requestId, CancellationToken ct = default)
    {
        if (service) return client.PatchAsJsonAsync($"/api/admin/services/{data.B}",
            new ServicePatchRequest { RequestId = requestId, DangHoatDong = false }, Json, ct);
        if (action == "create") return client.PostAsJsonAsync("/api/admin/combos", new ComboWriteRequest
        { RequestId = requestId, TenCombo = "New valid composition", MaDichVu = [data.A, data.B], BangGia = Prices(), DangHoatDong = true }, Json, ct);
        return client.PatchAsJsonAsync($"/api/admin/combos/{data.Combo}", action == "reactivate"
            ? new ComboPatchRequest { RequestId = requestId, DangHoatDong = true }
            : new ComboPatchRequest { RequestId = requestId, MaDichVu = [data.A, data.B] }, Json, ct);
    }

    private static async Task AssertOutcomeAsync(FoundationFixture fixture, (int A, int B, int C, int Combo, int SecondActor) data,
        string action, bool serviceFirst, HttpResponseMessage first, HttpResponseMessage second, Guid comboRequest, Guid serviceRequest)
    {
        Assert.Equal(!serviceFirst && action == "create" ? HttpStatusCode.Created : HttpStatusCode.OK, first.StatusCode);
        if (serviceFirst) await AssertErrorAsync(second, HttpStatusCode.BadRequest, "VALIDATION_FAILED", "maDichVu");
        else await AssertErrorAsync(second, HttpStatusCode.Conflict, "INVALID_TRANSITION");
        await using var db = fixture.Database.CreateContext();
        Assert.Equal(!serviceFirst, await db.DichVuSet.Where(x => x.Id == data.B).Select(x => x.IsActive).SingleAsync());
        Assert.False(await db.ComboSet.AnyAsync(x => x.IsActive &&
            (!x.ChiTietComboComboItems.Any() || x.ChiTietComboComboItems.Any(c => !c.DichVu.IsActive))));
        Assert.Equal(serviceFirst ? 0 : 1, await db.AuditLogSet.CountAsync(x => x.RequestId == comboRequest));
        Assert.Equal(serviceFirst ? 1 : 0, await db.AuditLogSet.CountAsync(x => x.RequestId == serviceRequest));
    }

    private static async Task AssertErrorAsync(HttpResponseMessage response, HttpStatusCode status, string errorCode, string? field = null)
    {
        Assert.Equal(status, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.False(json.RootElement.GetProperty("success").GetBoolean());
        Assert.Equal(errorCode, json.RootElement.GetProperty("errorCode").GetString());
        if (field is not null) Assert.Contains(json.RootElement.GetProperty("errors").EnumerateArray(), x => x.GetProperty("field").GetString() == field);
    }
}
