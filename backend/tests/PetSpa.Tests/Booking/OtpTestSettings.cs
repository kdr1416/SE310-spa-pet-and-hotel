using Microsoft.EntityFrameworkCore;
using PetSpa.Api.Data;
using PetSpa.Core.Entities.Scheduling;

namespace PetSpa.Tests.Booking;

// Test helper: set EXTENSION_SETTINGS (raw JSON, so corrupt values can be seeded too).
internal static class OtpTestSettings
{
    public const string On = "{\"otpEmail\":true,\"cocHotel\":false,\"giuCho\":false}";
    public const string Off = "{\"otpEmail\":false,\"cocHotel\":false,\"giuCho\":false}";

    public static async Task SetAsync(PetSpaDbContext db, string json)
    {
        var row = await db.CauHinhHeThongSet.SingleOrDefaultAsync(x => x.Khoa == "EXTENSION_SETTINGS");
        if (row is null)
        {
            var adminId = await db.NhanVienSet.Select(n => n.Id).OrderBy(i => i).FirstAsync();
            db.CauHinhHeThongSet.Add(new CauHinhHeThong { Khoa = "EXTENSION_SETTINGS", GiaTri = json, PhienBan = 1, SuaBoiId = adminId });
        }
        else
        {
            row.GiaTri = json;
        }
        await db.SaveChangesAsync();
    }
}
