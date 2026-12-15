namespace PetSpa.Core.DTOs.Reporting;

public sealed record OperationsReportQuery(string? TuNgay, string? DenNgay, string? Nhom = null);

public sealed record OperationsReport(
    OperationsOverview TongQuan,
    IReadOnlyList<OperationsBucket> Chuoi,
    IReadOnlyList<OperationsHeatmapCell> Heatmap);

public sealed record OperationsOverview(
    OperationsNewBookings BookingMoi,
    int SoBooking,
    OperationsStatusBreakdown TheoTrangThai,
    OperationsCancellationBreakdown HuyTheoLoai,
    decimal? TyLeNoShow,
    decimal? TyLeHuy,
    OperationsSlotFill LapDaySlot,
    OperationsPetBreakdown SoPet,
    OperationsComparisonSet SoSanhKyTruoc);

public sealed record OperationsNewBookings(
    int Public,
    int Quay,
    int Tong);

public sealed record OperationsStatusBreakdown(
    int Pending,
    int Confirmed,
    int InProgress,
    int Completed,
    int Cancelled);

public sealed record OperationsCancellationBreakdown(
    int CustomerCancelled,
    int StaffRejected,
    int NoShow,
    int StaffCancelled,
    int Khac);

public sealed record OperationsSlotFill(
    decimal? TheoSlot,
    decimal? TheoPhut);

public sealed record OperationsPetBreakdown(
    int Spa,
    int Hotel,
    int Combo,
    int Khac);

public sealed record OperationsComparisonSet(
    OperationsPeriodComparison BookingMoi,
    OperationsPeriodComparison SoBooking,
    OperationsPeriodComparison TyLeNoShow,
    OperationsPeriodComparison TyLeHuy);

public sealed record OperationsPeriodComparison(
    decimal? GiaTriKyTruoc,
    decimal? PhanTramThayDoi,
    DateOnly KyTruocTuNgay,
    DateOnly KyTruocDenNgay,
    bool KyChuaKetThuc);

public sealed record OperationsBucket(
    DateOnly KyTuNgay,
    DateOnly KyDenNgay,
    OperationsNewBookings BookingMoi,
    int SoBooking,
    int SoNoShow,
    int SoHuy,
    OperationsPetBreakdown SoPet,
    decimal? TyLeNoShow,
    OperationsSlotFill LapDaySlot);

public sealed record OperationsHeatmapCell(
    int Thu,
    int MaCa,
    string TenCa,
    int SoPet);
