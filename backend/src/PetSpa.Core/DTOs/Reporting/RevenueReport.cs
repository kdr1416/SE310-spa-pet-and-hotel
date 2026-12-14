namespace PetSpa.Core.DTOs.Reporting;

public sealed record RevenueReport(
    RevenueOverview TongQuan,
    IReadOnlyList<RevenueBucket> Chuoi);

public sealed record RevenueOverview(
    decimal DoanhThu,
    RevenueByType DoanhThuTheoLoai,
    decimal ThucThu,
    decimal ThuCoc,
    decimal ThuHoaDon,
    decimal HoanCoc,
    RevenueDebtSnapshot CongNo,
    int SoHoaDon,
    decimal? GiaTriTrungBinh,
    RevenueComparisonSet SoSanhKyTruoc);

public sealed record RevenueByType(
    decimal Spa,
    decimal Hotel,
    decimal PhuPhi);

public sealed record RevenueDebtSnapshot(
    decimal Tong,
    int SoHoaDon);

public sealed record RevenueComparisonSet(
    PeriodComparison DoanhThu,
    PeriodComparison ThucThu,
    PeriodComparison ThuCoc,
    PeriodComparison ThuHoaDon,
    PeriodComparison HoanCoc,
    PeriodComparison SoHoaDon,
    PeriodComparison GiaTriTrungBinh);

public sealed record PeriodComparison(
    decimal? GiaTriKyTruoc,
    decimal? PhanTramThayDoi,
    DateOnly KyTruocTuNgay,
    DateOnly KyTruocDenNgay,
    bool KyChuaKetThuc);

public sealed record RevenueBucket(
    DateOnly KyTuNgay,
    DateOnly KyDenNgay,
    decimal DoanhThu,
    RevenueByType DoanhThuTheoLoai,
    decimal ThucThu,
    decimal ThuCoc,
    decimal ThuHoaDon,
    decimal HoanCoc,
    int SoHoaDon,
    decimal? GiaTriTrungBinh);
