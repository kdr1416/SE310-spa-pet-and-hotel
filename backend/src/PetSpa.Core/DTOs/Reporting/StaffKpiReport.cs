namespace PetSpa.Core.DTOs.Reporting;

public sealed record ReportPeriodQuery(string? TuNgay, string? DenNgay, string? Nhom = null);

public sealed record StaffKpiReport(IReadOnlyList<StaffKpiItem> Items);

public sealed record StaffKpiItem(
    int MaNhanVien,
    string TenNhanVien,
    int SoCaApproved,
    int SoPetHoanTat,
    int PhutDichVu,
    decimal? PetTrenCa,
    decimal? TyLeDungHan);
