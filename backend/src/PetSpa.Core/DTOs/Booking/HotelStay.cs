using System.ComponentModel.DataAnnotations;

namespace PetSpa.Core.DTOs.Booking;

public sealed class HotelStayQuery
{
    [Range(1, int.MaxValue)]
    public int Trang { get; init; } = 1;

    [Range(1, 100)]
    public int KichThuocTrang { get; init; } = 20;

    public string? Nhom { get; init; }
}

public sealed record HotelStay(
    int MaDon,
    int MaChiTietDon,
    string TenThuCung,
    string TenLoaiPhong,
    DateOnly NgayNhan,
    DateOnly NgayTra,
    DateTimeOffset? CheckInAt,
    string TrangThai,
    string? TenNhanVienPhuTrach,
    bool ChoTraLai,
    bool QuaHan,
    string TenKhachHang,
    string SoDienThoai);

public sealed record RoomHold(int MaDon, int MaChiTietDon, string TenThuCung);

public sealed record RoomCalendarCell(
    int MaLoaiPhong, string TenPhong, DateOnly Ngay, int TongSuat, int SuatConLai, IReadOnlyList<RoomHold> DangGiu);

public sealed record PageHotelStay(IReadOnlyList<HotelStay> Items, int Trang, int KichThuocTrang, int TongSo);
