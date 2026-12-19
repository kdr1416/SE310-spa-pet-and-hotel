using Microsoft.EntityFrameworkCore;
using PetSpa.Api.Data;
namespace PetSpa.Api.Services.Identity;
internal static class EmployeePermissionLock
{
    internal static async Task AcquireAsync(PetSpaDbContext db, CancellationToken ct)
    {
        // Match bootstrap/demo order before the P1-wide actor/target/invariant lock.
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(2026110302)", ct);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(2026121753)", ct);
    }
}
