using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PetSpa.Api.Data;

namespace PetSpa.Api.Services.Booking;

// Single source of truth for hotel deposit config (Q-1). Mirrors OtpEmailSetting pattern.
public static class HotelDepositSetting
{
    public const decimal Rate = 0.30m;

    // Returns true only when EXTENSION_SETTINGS has both cocHotel=true and giuCho=true.
    // Any missing row, invalid JSON, non-object, or non-bool flag yields false.
    public static async Task<bool> RequiresAsync(PetSpaDbContext db, CancellationToken ct)
    {
        var raw = await db.CauHinhHeThongSet.Where(s => s.Khoa == "EXTENSION_SETTINGS")
            .Select(s => s.GiaTri).SingleOrDefaultAsync(ct);
        if (raw is null)
            return false;
        try
        {
            using var flags = JsonDocument.Parse(raw);
            if (flags.RootElement.ValueKind != JsonValueKind.Object)
                return false;
            var cocHotel = flags.RootElement.TryGetProperty("cocHotel", out var ch) && ch.ValueKind == JsonValueKind.True;
            var giuCho = flags.RootElement.TryGetProperty("giuCho", out var gc) && gc.ValueKind == JsonValueKind.True;
            return cocHotel && giuCho;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
