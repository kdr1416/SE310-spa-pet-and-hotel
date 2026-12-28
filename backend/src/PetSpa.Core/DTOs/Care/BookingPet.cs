using PetSpa.Core.DTOs.Booking;

namespace PetSpa.Core.DTOs.Care;

public class BookingPet
{
    public int MaChiTietDon { get; set; }
    public int MaThuCung { get; set; }
    public string TenThuCung { get; set; } = string.Empty;
    public string TrangThai { get; set; } = string.Empty;
    public decimal? CanNangChot { get; set; }
    public string? SizeThucTe { get; set; }
    public string? SizeChot { get; set; }
    public List<string>? TinhTrangLong { get; set; }
    public int? MaLoaiPhong { get; set; }
    public string? TenNhanVienPhuTrach { get; set; }
    public List<OrderService> DichVu { get; set; } = new();
    public List<CareLog> NhatKy { get; set; } = new();
    public bool NhanSom { get; set; }
    public DateTimeOffset? BanGiaoAt { get; set; }
    public DateTimeOffset? TraLaiAt { get; set; }
    public PrivateCareInfo? ChamSocRieng { get; set; }
}

public sealed record PrivateCareInfo(IReadOnlyList<string> Viec, decimal PhiMoiDem);

// The medicine note is internal, so no public type may use this record.
public sealed record InternalPrivateCareInfo(IReadOnlyList<string> Viec, decimal PhiMoiDem, string? GhiChuThuoc);

// E10b uses a distinct nested type so public bookings never acquire internal fields.
public sealed class InternalBookingPet
{
    public int MaChiTietDon { get; set; }
    public int MaThuCung { get; set; }
    public string TenThuCung { get; set; } = string.Empty;
    public string TrangThai { get; set; } = string.Empty;
    public decimal? CanNangChot { get; set; }
    public string? SizeThucTe { get; set; }
    public string? SizeChot { get; set; }
    public List<string>? TinhTrangLong { get; set; }
    public int? MaLoaiPhong { get; set; }
    public string? TenNhanVienPhuTrach { get; set; }
    public List<InternalOrderService> DichVu { get; set; } = new();
    public List<CareLog> NhatKy { get; set; } = new();
    public bool NhanSom { get; set; }
    public DateTimeOffset? BanGiaoAt { get; set; }
    public DateTimeOffset? TraLaiAt { get; set; }
    public int? SoDemChot { get; set; }
    public DateTimeOffset? CheckInAt { get; set; }
    public int? MaBangChungSanSang { get; set; }
    public string? LoaiPet { get; set; }
    public string? SizeDuKien { get; set; }
    public string? GhiChuDiUng { get; set; }
    public string? GhiChuDiUngTheoDon { get; set; }
    public InternalPrivateCareInfo? ChamSocRieng { get; set; }
}

public sealed class InternalOrderService : OrderService
{
    public required bool LaPhatSinh { get; init; }
}

public sealed class CareTaskBookingPet
{
    public int MaChiTietDon { get; set; }
    public int MaThuCung { get; set; }
    public string TenThuCung { get; set; } = string.Empty;
    public string TrangThai { get; set; } = string.Empty;
    public decimal? CanNangChot { get; set; }
    public string? SizeThucTe { get; set; }
    public string? SizeChot { get; set; }
    public List<string>? TinhTrangLong { get; set; }
    public int? MaLoaiPhong { get; set; }
    public string? TenNhanVienPhuTrach { get; set; }
    public List<InternalOrderService> DichVu { get; set; } = new();
    public List<CareLog> NhatKy { get; set; } = new();
    public bool NhanSom { get; set; }
    public DateTimeOffset? BanGiaoAt { get; set; }
    public DateTimeOffset? TraLaiAt { get; set; }
    public CustomerRiskBadgeDto? CanhBao { get; set; }
    public string? TenLoaiPhong { get; set; }
    public string? TenCa { get; set; }
    public TimeOnly? GioBatDauCa { get; set; }
    public TimeOnly? GioKetThucCa { get; set; }
    public DateTimeOffset? MocCuoiCa { get; set; }
    public string? LoaiPet { get; set; }
    public string? TenKhachHang { get; set; }
    public string? SoDienThoaiCuoi4 { get; set; }
    public string? TrackingCode { get; set; }
    public int? MaNhanVienPhuTrach { get; set; }
    public string? GhiChuDiUng { get; set; }
    public string? GhiChuSucKhoe { get; set; }
    public DateOnly? NgayTraHotel { get; set; }
    public int? MaKhungGioTra { get; set; }
    public string? TenCaTra { get; set; }
    public InternalPrivateCareInfo? ChamSocRieng { get; set; }
}

public class OrderService
{
    public int MaDichVuTrongDon { get; set; }
    public int? MaDichVu { get; set; }
    public int? MaCombo { get; set; }
    public int MaKhungGio { get; set; }
    public string TenDichVu { get; set; } = string.Empty;
    public string TrangThai { get; set; } = string.Empty;
    public string? SizeChot { get; set; }
    public decimal? GiaChot { get; set; }
    public DateOnly? Ngay { get; set; }
    public string? TenCa { get; set; }
    public List<Component> ThanhPhan { get; set; } = new();
}

public class Component
{
    public int MaThanhPhan { get; set; }
    public int MaDichVu { get; set; }
    public string TenDichVu { get; set; } = string.Empty;
    public string TrangThai { get; set; } = string.Empty;
    public DateTimeOffset? HoanTatAt { get; set; }
}

public class CareLog
{
    public int MaNhatKy { get; set; }
    public string LoaiNhatKy { get; set; } = string.Empty;
    public string? GhiChu { get; set; }
    public string? AnhUrl { get; set; }
    public decimal? CanNangTheoDoi { get; set; }
    public string TenTacGia { get; set; } = string.Empty;
    public DateTimeOffset GhiNhanAt { get; set; }
}
