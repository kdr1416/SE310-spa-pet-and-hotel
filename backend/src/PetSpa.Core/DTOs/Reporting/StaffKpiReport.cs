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
    IReadOnlyList<StaffKpiBucket> Chuoi,
    // Average stars of reviews attributed to this employee; null when none (always serialized).
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] decimal? DiemDanhGiaTb)
    : StaffKpiItem(MaNhanVien, TenNhanVien, SoCaApproved, SoPetHoanTat, PhutDichVu, PetTrenCa, TyLeDungHan);

public sealed record StaffKpiBucket(
    DateOnly KyTuNgay,
    DateOnly KyDenNgay,
    int SoCaApproved,
    int SoPetHoanTat,
    int PhutDichVu,
    decimal? PetTrenCa);
