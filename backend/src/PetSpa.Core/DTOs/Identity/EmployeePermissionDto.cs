using System.Text.RegularExpressions;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace PetSpa.Core.DTOs.Identity;

public sealed record PageEmployee(IReadOnlyList<Employee> Items, int Trang, int KichThuocTrang, int TongSo);
public sealed record PermissionItem(string MaQuyen, string TenQuyen, bool ChiAdmin);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class RoleWriteRequest : ContractCommand
{
    [JsonRequired] public string VaiTro { get; init; } = string.Empty;
    [JsonRequired] public string LyDo { get; init; } = string.Empty;
    protected override IEnumerable<ValidationResult> ValidateBusiness()
    {
        if (VaiTro is not ("ADMIN" or "STAFF")) yield return new("Vai trò phải là ADMIN hoặc STAFF.", [nameof(VaiTro)]);
        if (string.IsNullOrWhiteSpace(LyDo) || LyDo.Trim().Length > 1000) yield return new("Lý do phải có 1 đến 1000 ký tự sau khi bỏ khoảng trắng đầu/cuối.", [nameof(LyDo)]);
    }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class PermissionsWriteRequest : ContractCommand
{
    [JsonRequired] public List<string> Quyen { get; init; } = null!;
    [JsonRequired] public string LyDo { get; init; } = string.Empty;
    protected override IEnumerable<ValidationResult> ValidateBusiness()
    {
        if (string.IsNullOrWhiteSpace(LyDo) || LyDo.Trim().Length > 1000)
            yield return new("Lý do phải có 1 đến 1000 ký tự sau khi bỏ khoảng trắng đầu/cuối.", [nameof(LyDo)]);
        if (Quyen is null) { yield return new("Danh sách quyền là bắt buộc.", [nameof(Quyen)]); yield break; }
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < Quyen.Count; index++)
        {
            var code = Quyen[index]; var field = $"{nameof(Quyen)}[{index}]";
            if (string.IsNullOrWhiteSpace(code) || code.Length > 60 || !Regex.IsMatch(code, @"\A[A-Z][A-Z0-9]*(?:_[A-Z0-9]+)*\z", RegexOptions.CultureInvariant))
                yield return new("Mã quyền phải là UPPER_SNAKE_CASE, từ 1 đến 60 ký tự, không có khoảng trắng.", [field]);
            else if (!seen.Add(code)) yield return new("Không được lặp mã quyền.", [field]);
        }
    }
}
