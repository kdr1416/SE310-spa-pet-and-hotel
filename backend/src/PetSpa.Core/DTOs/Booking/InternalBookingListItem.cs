using PetSpa.Core.DTOs.Billing;
using PetSpa.Core.DTOs.Care;

namespace PetSpa.Core.DTOs.Booking;

// E10a uses a distinct list item + pet type so BookingPet and InternalBookingResponse stay unchanged.
public sealed class InternalBookingListPet : BookingPet
{
    public string? LoaiPet { get; set; }
    public string? SizeDuKien { get; set; }
}

public sealed record InternalBookingListItem(
    int MaDon,
    string TrackingCode,
    string TrangThai,
    DateTimeOffset BatDauDuKien,
    DateTimeOffset KetThucDuKien,
    Contact LienHe,
    decimal TongTamTinh,
    IReadOnlyList<InternalBookingListPet> ThuCung,
    DepositDto? TienCoc,
    InvoiceResponseDto? HoaDon,
    string EmailDelivery,
    IReadOnlyList<FeeDto>? PhuPhi = null,
    CustomerRiskBadgeDto? CanhBao = null,
    DateTimeOffset? MocCuoiCa = null,
    int? MaKhungGioTra = null,
    string? TenCaTra = null);
