using System.Security.Cryptography;
using System.Text.Json;
using PetSpa.Core.Entities.Identity;

namespace PetSpa.Api.Services.Identity;

internal static class EmployeeVersion
{
    private static long Microseconds(DateTimeOffset value) => value.UtcTicks / 10;
    internal static string Compute(NhanVien employee) => "\"p1-" + Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
    {
        employee.Id, Role = employee.VaiTro.ToString(), employee.IsActive,
        UpdatedAt = Microseconds(employee.UpdatedAt),
        Grants = employee.NhanVienQuyenNhanVienItems.OrderBy(g => g.MaQuyen, StringComparer.Ordinal)
            .Select(g => new { g.MaQuyen, g.CapBoiId, CapAt = Microseconds(g.CapAt), CreatedAt = Microseconds(g.CreatedAt), UpdatedAt = Microseconds(g.UpdatedAt) })
    }))) + "\"";
    internal static DateTimeOffset NextUpdatedAt(DateTimeOffset previous, DateTimeOffset now)
    {
        var ticks = Math.Max(now.UtcTicks / 10 * 10, previous.UtcTicks / 10 * 10 + 10);
        return new DateTimeOffset(ticks, TimeSpan.Zero);
    }
}
