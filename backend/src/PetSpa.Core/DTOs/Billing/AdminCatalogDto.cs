using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;
using PetSpa.Core.Enums;

namespace PetSpa.Core.DTOs.Billing;

internal static class AdminCatalogValidation
{
    private const decimal MaxVnd = 99_999_999_999_999m;

    public static IEnumerable<ValidationResult> ValidateSizePrices(
        IReadOnlyList<SizePriceInput>? prices, string memberName)
    {
        if (prices is null) yield break;
        if (prices.Count != 4)
        {
            yield return new ValidationResult("Bảng giá phải có đủ đúng 4 khoảng size (S, M, L, XL).", [memberName]);
            yield break;
        }

        var seen = new HashSet<SizeBand>();
        foreach (var item in prices)
        {
            if (item is null || !Enum.TryParse<SizeBand>(item.MaSize, false, out var band) ||
                band.ToString() != item.MaSize)
            {
                yield return new ValidationResult("Mã size phải thuộc S, M, L, XL.", [memberName]);
                yield break;
            }
            if (!seen.Add(band))
            {
                yield return new ValidationResult("Không được trùng mã size trong bảng giá.", [memberName]);
                yield break;
            }
            if (item.DonGia < 0m || item.DonGia > MaxVnd || decimal.Truncate(item.DonGia) != item.DonGia)
            {
                yield return new ValidationResult("Đơn giá phải là số nguyên VND không âm.", [memberName]);
                yield break;
            }
        }
    }

    public static IEnumerable<ValidationResult> ValidateComboServiceIds(
        IReadOnlyList<int>? serviceIds, string memberName)
    {
        if (serviceIds is null) yield break;
        if (serviceIds.Count is < 1 or > 50)
        {
            yield return new ValidationResult("Combo phải gồm từ 1 đến 50 dịch vụ.", [memberName]);
            yield break;
        }
        if (serviceIds.Any(id => id <= 0))
        {
            yield return new ValidationResult("Mã dịch vụ phải lớn hơn 0.", [memberName]);
            yield break;
        }
        if (serviceIds.Distinct().Count() != serviceIds.Count)
        {
            yield return new ValidationResult("Không được lặp lại cùng một dịch vụ trong combo.", [memberName]);
        }
    }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class SizePriceInput
{
    [JsonRequired, Required, RegularExpression("S|M|L|XL")]
    public string MaSize { get; init; } = string.Empty;

    [JsonRequired]
    public decimal DonGia { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ServiceWriteRequest : ContractCommand
{
    [JsonRequired, Required, StringLength(150, MinimumLength = 1)]
    public string TenDichVu { get; init; } = string.Empty;

    [JsonRequired, Required, StringLength(40, MinimumLength = 1)]
    public string LoaiDichVu { get; init; } = string.Empty;

    [JsonRequired, Range(1, int.MaxValue)]
    public int ThoiLuongPhut { get; init; }

    [JsonRequired]
    public bool YeuCauTiemChung { get; init; }

    [JsonRequired]
    public List<SizePriceInput> BangGia { get; init; } = [];

    [StringLength(2000, MinimumLength = 0)]
    public string? MoTa { get; init { field = value ?? throw new JsonException("MoTa không được null."); } }

    [JsonRequired]
    public bool DangHoatDong { get; init; }

    protected override IEnumerable<ValidationResult> ValidateBusiness()
    {
        if (string.IsNullOrWhiteSpace(TenDichVu))
            yield return new ValidationResult("Tên dịch vụ không được để trống.", [nameof(TenDichVu)]);
        if (string.IsNullOrWhiteSpace(LoaiDichVu))
            yield return new ValidationResult("Loại dịch vụ không được để trống.", [nameof(LoaiDichVu)]);
        foreach (var error in AdminCatalogValidation.ValidateSizePrices(BangGia, nameof(BangGia)))
            yield return error;
    }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ServicePatchRequest : ContractCommand
{
    [StringLength(150, MinimumLength = 1)]
    public string? TenDichVu { get; init { field = value ?? throw new JsonException("TenDichVu không được null."); } }

    [Range(1, int.MaxValue)]
    public int? ThoiLuongPhut { get; init { field = value ?? throw new JsonException("ThoiLuongPhut không được null."); } }

    public bool? YeuCauTiemChung { get; init { field = value ?? throw new JsonException("YeuCauTiemChung không được null."); } }

    public List<SizePriceInput>? BangGia { get; init { field = value ?? throw new JsonException("BangGia không được null."); } }

    [StringLength(2000, MinimumLength = 0)]
    public string? MoTa { get; init { field = value ?? throw new JsonException("MoTa không được null."); } }

    public bool? DangHoatDong { get; init { field = value ?? throw new JsonException("DangHoatDong không được null."); } }

    protected override IEnumerable<ValidationResult> ValidateBusiness()
    {
        if (TenDichVu is null && ThoiLuongPhut is null && YeuCauTiemChung is null &&
            BangGia is null && MoTa is null && DangHoatDong is null)
        {
            yield return new ValidationResult("Cần ít nhất một trường thay đổi.");
            yield break;
        }
        if (TenDichVu is not null && string.IsNullOrWhiteSpace(TenDichVu))
            yield return new ValidationResult("Tên dịch vụ không được chỉ chứa khoảng trắng.", [nameof(TenDichVu)]);
        foreach (var error in AdminCatalogValidation.ValidateSizePrices(BangGia, nameof(BangGia)))
            yield return error;
    }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ComboWriteRequest : ContractCommand
{
    [JsonRequired, Required, StringLength(150, MinimumLength = 1)]
    public string TenCombo { get; init; } = string.Empty;

    [JsonRequired]
    public List<int> MaDichVu { get; init; } = [];

    [JsonRequired]
    public List<SizePriceInput> BangGia { get; init; } = [];

    [StringLength(2000, MinimumLength = 0)]
    public string? MoTa { get; init { field = value ?? throw new JsonException("MoTa không được null."); } }

    [JsonRequired]
    public bool DangHoatDong { get; init; }

    protected override IEnumerable<ValidationResult> ValidateBusiness()
    {
        if (string.IsNullOrWhiteSpace(TenCombo))
            yield return new ValidationResult("Tên combo không được để trống.", [nameof(TenCombo)]);
        foreach (var error in AdminCatalogValidation.ValidateComboServiceIds(MaDichVu, nameof(MaDichVu)))
            yield return error;
        foreach (var error in AdminCatalogValidation.ValidateSizePrices(BangGia, nameof(BangGia)))
            yield return error;
    }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ComboPatchRequest : ContractCommand
{
    [StringLength(150, MinimumLength = 1)]
    public string? TenCombo { get; init { field = value ?? throw new JsonException("TenCombo không được null."); } }

    public List<int>? MaDichVu { get; init { field = value ?? throw new JsonException("MaDichVu không được null."); } }

    public List<SizePriceInput>? BangGia { get; init { field = value ?? throw new JsonException("BangGia không được null."); } }

    [StringLength(2000, MinimumLength = 0)]
    public string? MoTa { get; init { field = value ?? throw new JsonException("MoTa không được null."); } }

    public bool? DangHoatDong { get; init { field = value ?? throw new JsonException("DangHoatDong không được null."); } }

    protected override IEnumerable<ValidationResult> ValidateBusiness()
    {
        if (TenCombo is null && MaDichVu is null && BangGia is null && MoTa is null && DangHoatDong is null)
        {
            yield return new ValidationResult("Cần ít nhất một trường thay đổi.");
            yield break;
        }
        if (TenCombo is not null && string.IsNullOrWhiteSpace(TenCombo))
            yield return new ValidationResult("Tên combo không được chỉ chứa khoảng trắng.", [nameof(TenCombo)]);
        foreach (var error in AdminCatalogValidation.ValidateComboServiceIds(MaDichVu, nameof(MaDichVu)))
            yield return error;
        foreach (var error in AdminCatalogValidation.ValidateSizePrices(BangGia, nameof(BangGia)))
            yield return error;
    }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class SizeBandInput
{
    [JsonRequired, Required, RegularExpression("S|M|L|XL")]
    public string MaSize { get; init; } = string.Empty;

    [JsonRequired]
    public decimal TuKg { get; init; }

    public decimal? DenKg { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class SizeWriteRequest : ContractCommand
{
    [JsonRequired]
    public List<SizeBandInput> KhoangSize { get; init; } = [];

    protected override IEnumerable<ValidationResult> ValidateBusiness()
    {
        if (KhoangSize is null || KhoangSize.Count != 4)
        {
            yield return new ValidationResult("Phải cấu hình đủ đúng 4 khoảng size (S, M, L, XL).", [nameof(KhoangSize)]);
            yield break;
        }

        var map = new Dictionary<SizeBand, SizeBandInput>();
        foreach (var item in KhoangSize)
        {
            if (item is null || !Enum.TryParse<SizeBand>(item.MaSize, false, out var band) ||
                band.ToString() != item.MaSize)
            {
                yield return new ValidationResult("Mã size phải thuộc S, M, L, XL.", [nameof(KhoangSize)]);
                yield break;
            }
            if (!map.TryAdd(band, item))
            {
                yield return new ValidationResult("Không được trùng mã size.", [nameof(KhoangSize)]);
                yield break;
            }
            if (item.TuKg < 0m || item.TuKg > 999.99m || decimal.Round(item.TuKg, 2) != item.TuKg)
            {
                yield return new ValidationResult("Cân nặng bắt đầu không hợp lệ.", [nameof(KhoangSize)]);
                yield break;
            }
            if (item.DenKg is { } max && (max <= item.TuKg || max > 999.99m || decimal.Round(max, 2) != max))
            {
                yield return new ValidationResult("Cân nặng kết thúc không hợp lệ.", [nameof(KhoangSize)]);
                yield break;
            }
        }

        var ordered = new[] { SizeBand.S, SizeBand.M, SizeBand.L, SizeBand.XL };
        if (map[SizeBand.S].TuKg != 0m)
        {
            yield return new ValidationResult("Khoảng size S phải bắt đầu từ 0 kg.", [nameof(KhoangSize)]);
            yield break;
        }

        for (var i = 0; i < 3; i++)
        {
            var current = map[ordered[i]];
            var next = map[ordered[i + 1]];
            if (!current.DenKg.HasValue || current.DenKg.Value != next.TuKg)
            {
                yield return new ValidationResult("Các khoảng size S, M, L, XL phải liên tục, không hở và không chồng lấn.", [nameof(KhoangSize)]);
                yield break;
            }
        }

        if (map[SizeBand.XL].DenKg is not null)
        {
            yield return new ValidationResult("Khoảng size XL không có giới hạn trên (denKg phải là null).", [nameof(KhoangSize)]);
        }
    }
}
