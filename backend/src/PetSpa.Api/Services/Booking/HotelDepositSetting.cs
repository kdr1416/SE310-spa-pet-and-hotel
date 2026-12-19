using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PetSpa.Api.Data;

namespace PetSpa.Api.Services.Booking;

public enum HotelDepositMode { Off, Required, Invalid }

// Single reader of EXTENSION_SETTINGS.cocHotel/giuCho for E02, E30r and E04/internal booking (S3-UX Q-1).
// Missing row or missing key keeps the seeded default (off); a broken value is Invalid, never silently off.
public static class HotelDepositSetting
{
    public const decimal Rate = 0.30m;

    public static async Task<HotelDepositMode> ReadAsync(PetSpaDbContext db, CancellationToken ct)
    {
        var raw = await db.CauHinhHeThongSet.Where(s => s.Khoa == "EXTENSION_SETTINGS")
            .Select(s => s.GiaTri).SingleOrDefaultAsync(ct);
        if (raw is null)
            return HotelDepositMode.Off;
        try
        {
            using var flags = JsonDocument.Parse(raw);
            if (flags.RootElement.ValueKind != JsonValueKind.Object)
                return HotelDepositMode.Invalid;
            var cocHotel = Flag(flags.RootElement, "cocHotel");
            var giuCho = Flag(flags.RootElement, "giuCho");
            if (cocHotel is null || giuCho is null)
                return HotelDepositMode.Invalid;
            return cocHotel.Value && giuCho.Value ? HotelDepositMode.Required : HotelDepositMode.Off;
        }
        catch (JsonException)
        {
            return HotelDepositMode.Invalid;
        }
    }

    private static bool? Flag(JsonElement root, string name) =>
        !root.TryGetProperty(name, out var value) ? false : value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => null
        };
}
