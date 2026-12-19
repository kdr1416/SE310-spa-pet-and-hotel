using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PetSpa.Api.Data;

namespace PetSpa.Api.Services.Booking;

public enum OtpEmailMode { On, Off, Invalid }

// Single reader of EXTENSION_SETTINGS.otpEmail for E39-E41 and E04: only an explicit true issues or accepts OTP.
public static class OtpEmailSetting
{
    public static async Task<OtpEmailMode> ReadAsync(PetSpaDbContext db, CancellationToken ct)
    {
        var raw = await db.CauHinhHeThongSet.Where(s => s.Khoa == "EXTENSION_SETTINGS")
            .Select(s => s.GiaTri).SingleOrDefaultAsync(ct);
        if (raw is null)
            return OtpEmailMode.Off;
        try
        {
            using var flags = JsonDocument.Parse(raw);
            if (flags.RootElement.ValueKind != JsonValueKind.Object)
                return OtpEmailMode.Invalid;
            if (!flags.RootElement.TryGetProperty("otpEmail", out var option))
                return OtpEmailMode.Off;
            return option.ValueKind switch
            {
                JsonValueKind.True => OtpEmailMode.On,
                JsonValueKind.False => OtpEmailMode.Off,
                _ => OtpEmailMode.Invalid
            };
        }
        catch (JsonException)
        {
            return OtpEmailMode.Invalid;
        }
    }
}
