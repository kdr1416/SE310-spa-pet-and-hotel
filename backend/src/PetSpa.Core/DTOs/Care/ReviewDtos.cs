using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace PetSpa.Core.DTOs.Care;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateTrackingReviewRequest(
    Guid RequestId,
    [Required, RegularExpression("[0-9]{10}")] string SoDienThoai,
    [Required, StringLength(8, MinimumLength = 8)] string TrackingCode,
    [Range(1, 5)] int SoSao,
    [StringLength(2000)] string? BinhLuan = null,
    int? MaChiTietDon = null,
    int? MaDichVuTrongDon = null);

public sealed record ReviewDto(
    int MaDanhGia,
    int MaDon,
    string TrackingCode,
    string TenKhachHang,
    string? TenThuCung,
    int SoSao,
    string? BinhLuan,
    DateTimeOffset CreatedAt);

public sealed record PageReview(
    IReadOnlyList<ReviewDto> Items,
    int Trang,
    int KichThuocTrang,
    int TongSo);

public sealed record PhotoExceptionResultDto(
    int MaNgoaiLeAnh,
    int MaChiTietDon,
    string LyDo,
    int NguoiDuyetId,
    string TenNguoiDuyet,
    DateTimeOffset DuyetAt);
