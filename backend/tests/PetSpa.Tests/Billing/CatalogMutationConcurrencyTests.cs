using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Billing;
using PetSpa.Tests.Foundation;
using static PetSpa.Tests.Billing.CatalogPostgresSupport;

namespace PetSpa.Tests.Billing;

public sealed class CatalogMutationConcurrencyTests
{
    [Fact]
    public async Task ConcurrentComboPatches_CommitRequestedSetsAndReplayOwnSnapshots()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(new(2035, 1, 1, 1, 30, 0, TimeSpan.Zero));
        var data = await SeedAsync(fixture);
        var gate = new Gate();
        const BarrierMode mode = BarrierMode.BeforeCompositionLock;
        await using var hostA = WithBarrier(fixture, new CatalogBarrier(gate, "A", mode));
        await using var hostB = WithBarrier(fixture, new CatalogBarrier(gate, "B", mode));
        using var clientA = await ClientAsync(fixture, hostA);
        using var clientB = await ClientAsync(fixture, hostB, data.SecondActor);
        var a = new ComboPatchRequest { RequestId = Guid.NewGuid(), MaDichVu = [data.A, data.B] };
        var b = new ComboPatchRequest { RequestId = Guid.NewGuid(), MaDichVu = [data.A, data.C] };
        using var ct = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var first = clientA.PatchAsJsonAsync($"/api/admin/combos/{data.Combo}", a, Json, ct.Token);
        var second = clientB.PatchAsJsonAsync($"/api/admin/combos/{data.Combo}", b, Json, ct.Token);
        try
        {
            await gate.BothArrived.Task.WaitAsync(Deadline, ct.Token);
            Assert.Equal(2, gate.Arrivals.Count);
            gate.Disarm();
            using var responseA = await first.WaitAsync(Deadline);
            using var responseB = await second.WaitAsync(Deadline);
            Assert.Equal(HttpStatusCode.OK, responseA.StatusCode);
            Assert.Equal(HttpStatusCode.OK, responseB.StatusCode);
            var bodyA = (await responseA.Content.ReadFromJsonAsync<ApiResponse<CatalogComboDto>>())!.Data!;
            var bodyB = (await responseB.Content.ReadFromJsonAsync<ApiResponse<CatalogComboDto>>())!.Data!;
            Assert.Equal(new[] { data.A, data.B }, bodyA.ThanhPhan.Select(x => x.MaDichVu).Order());
            Assert.Equal(new[] { data.A, data.C }, bodyB.ThanhPhan.Select(x => x.MaDichVu).Order());
            await using var db = fixture.Database.CreateContext();
            var final = await db.ChiTietComboSet.Where(x => x.ComboId == data.Combo).Select(x => x.DichVuId).OrderBy(x => x).ToArrayAsync();
            Assert.True(final.SequenceEqual(new[] { data.A, data.B }) || final.SequenceEqual(new[] { data.A, data.C }),
                $"Expected requested pair, actual: {string.Join(',', final)}");
            Assert.Equal(2, await db.AuditLogSet.CountAsync(x => x.RequestId == a.RequestId || x.RequestId == b.RequestId));
            using var replayA = await clientA.PatchAsJsonAsync($"/api/admin/combos/{data.Combo}", a, Json);
            using var replayB = await clientB.PatchAsJsonAsync($"/api/admin/combos/{data.Combo}", b, Json);
            Assert.Equal(HttpStatusCode.OK, replayA.StatusCode);
            Assert.Equal(HttpStatusCode.OK, replayB.StatusCode);
            var ownA = (await replayA.Content.ReadFromJsonAsync<ApiResponse<CatalogComboDto>>())!.Data!;
            var ownB = (await replayB.Content.ReadFromJsonAsync<ApiResponse<CatalogComboDto>>())!.Data!;
            Assert.Equal(bodyA.ThanhPhan.Select(x => x.MaDichVu), ownA.ThanhPhan.Select(x => x.MaDichVu));
            Assert.Equal(bodyB.ThanhPhan.Select(x => x.MaDichVu), ownB.ThanhPhan.Select(x => x.MaDichVu));
            Assert.Equal(2, await db.AuditLogSet.CountAsync(x => x.RequestId == a.RequestId || x.RequestId == b.RequestId));
        }
        finally
        {
            gate.Disarm();
            await ct.CancelAsync();
            try { using var r = await first; } catch (OperationCanceledException) { }
            try { using var r = await second; } catch (OperationCanceledException) { }
        }
    }
}
