namespace PetSpa.Core.DTOs.Overview;

public sealed record OverviewDto(
    DateOnly Ngay,
    int SoDonCho,
    int SoPetTrongTiem,
    int SoPetSanSang,
    decimal? DoanhThu);
