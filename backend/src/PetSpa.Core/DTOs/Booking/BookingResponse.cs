using PetSpa.Core.DTOs.Billing;
using PetSpa.Core.DTOs.Care;

namespace PetSpa.Core.DTOs.Booking;

public sealed record BookingResponse(
    int MaDon,
    string TrackingCode,
    string TrangThai,
    DateTimeOffset BatDauDuKien,
    DateTimeOffset KetThucDuKien,
    Contact LienHe,
    decimal TongTamTinh,
    IReadOnlyList<BookingPet> ThuCung,
    DepositDto? TienCoc,
    InvoiceResponseDto? HoaDon,
    string EmailDelivery,
    IReadOnlyList<FeeDto>? PhuPhi = null,
    int? MaKhungGioTra = null,
    string? TenCaTra = null);

public sealed record InternalBookingDetailResponse(
    int MaDon,
    string TrackingCode,
    string TrangThai,
    DateTimeOffset BatDauDuKien,
    DateTimeOffset KetThucDuKien,
    Contact LienHe,
    decimal TongTamTinh,
    IReadOnlyList<InternalBookingPet> ThuCung,
    DepositDto? TienCoc,
    InvoiceResponseDto? HoaDon,
    string EmailDelivery,
    bool ChoPhepGhiNhanTienMuon,
    IReadOnlyList<FeeDto>? PhuPhi = null,
    CustomerRiskBadgeDto? CanhBao = null,
    DateTimeOffset? MocCuoiCa = null,
    int? MaKhungGioTra = null,
    string? TenCaTra = null);

public sealed record InternalBookingResponse(
    int MaDon,
    string TrackingCode,
    string TrangThai,
    DateTimeOffset BatDauDuKien,
    DateTimeOffset KetThucDuKien,
    Contact LienHe,
    decimal TongTamTinh,
    IReadOnlyList<BookingPet> ThuCung,
    DepositDto? TienCoc,
    InvoiceResponseDto? HoaDon,
    string EmailDelivery,
    IReadOnlyList<FeeDto>? PhuPhi = null,
    CustomerRiskBadgeDto? CanhBao = null,
    DateTimeOffset? MocCuoiCa = null,
    int? MaKhungGioTra = null,
    string? TenCaTra = null)
{
    public static InternalBookingResponse FromBooking(
        BookingResponse booking, CustomerRiskBadgeDto? canhBao, DateTimeOffset? mocCuoiCa = null) => new(
        booking.MaDon, booking.TrackingCode, booking.TrangThai, booking.BatDauDuKien, booking.KetThucDuKien,
        booking.LienHe, booking.TongTamTinh, booking.ThuCung, booking.TienCoc, booking.HoaDon,
        booking.EmailDelivery, booking.PhuPhi, canhBao, mocCuoiCa, booking.MaKhungGioTra, booking.TenCaTra);
}
