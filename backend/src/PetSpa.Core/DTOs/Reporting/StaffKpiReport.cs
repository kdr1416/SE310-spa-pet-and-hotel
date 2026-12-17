using System.Text.Json.Serialization;

namespace PetSpa.Core.DTOs.Reporting;

public sealed record ReportPeriodQuery(string? TuNgay, string? DenNgay, string? Nhom = null);

public sealed record StaffKpiReport(IReadOnlyList<StaffKpiItem> Items);

[JsonDerivedType(typeof(StaffKpiGroupedItem))]
public record StaffKpiItem(
    int MaNhanVien,
    string TenNhanVien,
    int SoCaApproved,
    int SoPetHoanTat,
    int PhutDichVu,
    decimal? PetTrenCa,
    decimal? TyLeDungHan);

public sealed record StaffKpiGroupedItem(
    int MaNhanVien,
    string TenNhanVien,
    int SoCaApproved,
    int SoPetHoanTat,
    int PhutDichVu,
    decimal? PetTrenCa,
    decimal? TyLeDungHan,
    IReadOnlyList<StaffKpiBucket> Chuoi)
    : StaffKpiItem(MaNhanVien, TenNhanVien, SoCaApproved, SoPetHoanTat, PhutDichVu, PetTrenCa, TyLeDungHan)
{
    // Attribution of booking-level reviews to individual staff is pending.
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public decimal? DiemDanhGiaTb => null;
}

public sealed record StaffKpiBucket(
    DateOnly KyTuNgay,
    DateOnly KyDenNgay,
    int SoCaApproved,
    int SoPetHoanTat,
    int PhutDichVu,
    decimal? PetTrenCa);
