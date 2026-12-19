using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace PetSpa.Core.DTOs.Care;

public class FurConditionItem
{
    public string Ma { get; set; } = string.Empty;
    public string Ten { get; set; } = string.Empty;
    public bool DangHoatDong { get; set; }
    public bool ChoPhepPhuPhiGoRoi { get; set; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class FurConditionInput
{
    [JsonRequired, Required, StringLength(40, MinimumLength = 1)]
    public string Ma { get; init; } = string.Empty;

    [JsonRequired, Required, StringLength(100, MinimumLength = 1)]
    public string Ten { get; init; } = string.Empty;

    [JsonRequired]
    public bool DangHoatDong { get; init; }

    [JsonRequired]
    public bool ChoPhepPhuPhiGoRoi { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class FurConditionsWriteRequest : ContractCommand
{
    [JsonRequired]
    public List<FurConditionInput> Items { get; init; } = [];

    protected override IEnumerable<ValidationResult> ValidateBusiness()
    {
        if (Items is null || Items.Count is < 1 or > 50)
        {
            yield return new ValidationResult("Danh sách tình trạng lông phải có từ 1 đến 50 mục.", [nameof(Items)]);
            yield break;
        }

        var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < Items.Count; i++)
        {
            var item = Items[i];
            if (item is null)
            {
                yield return new ValidationResult("Mục tình trạng lông không được null.", [nameof(Items)]);
                yield break;
            }

            var ma = item.Ma.Trim();
            var ten = item.Ten.Trim();
            if (ma.Length is < 1 or > 40)
                yield return new ValidationResult("Mã tình trạng lông phải từ 1 đến 40 ký tự.", [$"Items[{i}].Ma"]);
            if (ten.Length is < 1 or > 100)
                yield return new ValidationResult("Tên tình trạng lông phải từ 1 đến 100 ký tự.", [$"Items[{i}].Ten"]);
            if (ma.Length > 0 && !codes.Add(ma))
                yield return new ValidationResult("Mã tình trạng lông không được trùng lặp.", [$"Items[{i}].Ma"]);
        }

        if (!Items.Any(item => item is not null && item.DangHoatDong))
            yield return new ValidationResult("Phải có ít nhất một tình trạng lông đang hoạt động.", [nameof(Items)]);
    }
}
