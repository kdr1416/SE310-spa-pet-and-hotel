using System.Text.Json;
using PetSpa.Core.Entities.Billing;
using PetSpa.Core.Entities.Booking;
using PetSpa.Core.Enums;

namespace PetSpa.Api.Services.Booking;

public static class BookedPetInfo
{
    public static (bool VaccinationRequired, SizeBand? CommittedSize, string? AllergyNote) ReadPolicy(ChiTietDon pet)
    {
        var requiredByCatalog = pet.DichVuTrongDonChiTietDonItems.Any(line =>
            line.TrangThai != OrderServiceState.HUY &&
            (line.DichVu?.YeuCauTiemChung == true ||
             line.ThanhPhanDichVuTrongDonDichVuTrongDonItems.Any(part => part.DichVu?.YeuCauTiemChung == true)));
        var snapshot = pet.DonDatLich?.ChinhSachSnapshot;
        if (string.IsNullOrWhiteSpace(snapshot))
            return (requiredByCatalog, null, null);

        try
        {
            using var document = JsonDocument.Parse(snapshot);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return (requiredByCatalog, null, null);

            var legacyRequired = requiredByCatalog ||
                (root.TryGetProperty("yeuCauTiemChung", out var legacy) && legacy.ValueKind == JsonValueKind.True);

            if (root.TryGetProperty("thuCung", out var pets) && pets.ValueKind == JsonValueKind.Array)
            {
                foreach (var entry in pets.EnumerateArray())
                {
                    if (entry.ValueKind != JsonValueKind.Object || !entry.TryGetProperty("maChiTietDon", out var id) ||
                        id.ValueKind != JsonValueKind.Number || !id.TryGetInt32(out var persistedId) || persistedId != pet.Id)
                        continue;

                    var required = entry.TryGetProperty("yeuCauTiemChung", out var vaccine) &&
                        vaccine.ValueKind is JsonValueKind.True or JsonValueKind.False ? vaccine.GetBoolean() : legacyRequired;
                    SizeBand? size = entry.TryGetProperty("sizeCamKet", out var frozen) &&
                        frozen.ValueKind == JsonValueKind.String && Enum.TryParse<SizeBand>(frozen.GetString(), out var parsed) &&
                        Enum.IsDefined(parsed) ? parsed : null;
                    var allergy = entry.TryGetProperty("ghiChuDiUng", out var note) &&
                        note.ValueKind == JsonValueKind.String ? note.GetString() : null;
                    return (required, size, allergy);
                }
            }
            return (legacyRequired, null, null);
        }
        catch (JsonException)
        {
            return (requiredByCatalog, null, null);
        }
    }

    public static HeSoCanNang? FindBand(List<HeSoCanNang> bands, decimal weight) =>
        bands.Find(band => weight >= band.CanNangTu && (band.CanNangDen is null || weight < band.CanNangDen));

    public static SizeBand? CommittedSize(ChiTietDon pet, List<HeSoCanNang> bands) =>
        ReadPolicy(pet).CommittedSize
        ?? pet.SizeChot
        ?? pet.DichVuTrongDonChiTietDonItems
            .Where(line => line.TrangThai != OrderServiceState.HUY)
            .Select(line => line.SizeChot)
            .FirstOrDefault(size => size.HasValue)
        ?? FindBand(bands, pet.CanNangKhaiBao)?.MaSize;

    public static string? ExpectedSize(ChiTietDon pet, List<HeSoCanNang> bands) =>
        pet.CheckInAt.HasValue ? null : CommittedSize(pet, bands)?.ToString();

    public static string? BookingAllergy(ChiTietDon pet)
    {
        var note = ReadPolicy(pet).AllergyNote?.Trim();
        if (string.IsNullOrEmpty(note))
            return null;
        var profile = pet.ThuCung?.GhiChuDiUng?.Trim();
        return string.Equals(note, profile, StringComparison.OrdinalIgnoreCase) ? null : note;
    }
}
