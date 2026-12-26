using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;
using PetSpa.Core.DTOs.Billing;

namespace PetSpa.Core.DTOs.Scheduling;

public sealed record ShiftDto(
    int MaCa,
    string TenCa,
    TimeOnly GioBatDau,
    TimeOnly GioKetThuc,
    int SucChuaPet,
    int TranPhut,
    bool DangHoatDong);

public sealed record SlotDto(
    int MaKhungGio,
    DateOnly Ngay,
    int MaCa,
    bool MoNhanKhach,
    int TongSlot,
    int SlotDaDat,
    int PhutDaGiu,
    int TranPhut,
    int? PhutConLai = null);

public sealed record HolidayDto(
    DateOnly Ngay,
    bool NghiNhanKhach,
    string LyDo);

public sealed record ExtensionSettingsDto(
    bool OtpEmail,
    bool CocHotel,
    bool GiuCho,
    int PhienBan);

public sealed record CapacitySettingsDto(
    IReadOnlyList<ShiftDto> Ca,
    IReadOnlyList<CatalogRoomTypeDto> LoaiPhong,
    IReadOnlyList<HolidayDto> NgayNghi,
    ExtensionSettingsDto Extension);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class RoomPatchRequest : ContractCommand
{
    private const decimal MaxVnd = 99_999_999_999_999m;

    [StringLength(150, MinimumLength = 1)]
    public string? TenPhong { get; init { field = value ?? throw new JsonException("TenPhong không được null."); } }

    public decimal? GiaMoiDem { get; init { field = value ?? throw new JsonException("GiaMoiDem không được null."); } }

    [Range(0, int.MaxValue)]
    public int? SoLuongPhong { get; init { field = value ?? throw new JsonException("SoLuongPhong không được null."); } }

    public bool? DangHoatDong { get; init { field = value ?? throw new JsonException("DangHoatDong không được null."); } }

    protected override IEnumerable<ValidationResult> ValidateBusiness()
    {
        if (TenPhong is null && GiaMoiDem is null && SoLuongPhong is null && DangHoatDong is null)
        {
            yield return new ValidationResult("Cần ít nhất một trường thay đổi.");
            yield break;
        }

        if (TenPhong is not null && string.IsNullOrWhiteSpace(TenPhong))
            yield return new ValidationResult("Tên phòng không được chỉ chứa khoảng trắng.", [nameof(TenPhong)]);

        if (GiaMoiDem is { } price && (price < 0m || price > MaxVnd || decimal.Truncate(price) != price))
            yield return new ValidationResult("Giá mỗi đêm phải là số nguyên VND không âm.", [nameof(GiaMoiDem)]);
    }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ShiftWriteRequest : ContractCommand
{
    [JsonRequired, Required, StringLength(150, MinimumLength = 1)]
    public string TenCa { get; init; } = string.Empty;

    [JsonRequired]
    public TimeOnly GioBatDau { get; init; }

    [JsonRequired]
    public TimeOnly GioKetThuc { get; init; }

    [JsonRequired, Range(0, int.MaxValue)]
    public int SucChuaPet { get; init; }

    [JsonRequired, Range(0, int.MaxValue)]
    public int TranPhut { get; init; }

    [JsonRequired]
    public bool DangHoatDong { get; init; }

    protected override IEnumerable<ValidationResult> ValidateBusiness()
    {
        if (string.IsNullOrWhiteSpace(TenCa))
            yield return new ValidationResult("Tên ca không được để trống.", [nameof(TenCa)]);

        if (GioBatDau >= GioKetThuc)
            yield return new ValidationResult("Giờ bắt đầu phải trước giờ kết thúc.", [nameof(GioBatDau), nameof(GioKetThuc)]);
    }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class SlotWriteRequest : ContractCommand
{
    [JsonRequired]
    public bool MoNhanKhach { get; init; }

    [JsonRequired, Range(0, int.MaxValue)]
    public int TongSlot { get; init; }

    [JsonRequired, Range(0, int.MaxValue)]
    public int TranPhut { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class HolidayWriteRequest : ContractCommand
{
    [JsonRequired]
    public bool NghiNhanKhach { get; init; }

    [JsonRequired, Required, StringLength(1000, MinimumLength = 1)]
    public string LyDo { get; init; } = string.Empty;

    protected override IEnumerable<ValidationResult> ValidateBusiness()
    {
        if (string.IsNullOrWhiteSpace(LyDo))
            yield return new ValidationResult("Lý do ngày nghỉ không được chỉ chứa khoảng trắng.", [nameof(LyDo)]);
    }
}
