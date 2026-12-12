using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace PetSpa.Core.DTOs.Booking;

public sealed record CustomerRiskBadgeDto(string Muc, string? LyDo);

public sealed record CustomerRiskItemDto(
    int MaKhachHang,
    string HoTen,
    string SoDienThoai,
    string Muc,
    string? LyDo,
    DateTimeOffset? CanhBaoAt,
    int SoNoShow90,
    int SoHuyMuon90);

public sealed record PageCustomerRiskItem(
    IReadOnlyList<CustomerRiskItemDto> Items,
    int Trang,
    int KichThuocTrang,
    int TongSo);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CustomerRiskFlagUpdateRequest : ContractCommand
{
    [JsonRequired, Required, RegularExpression("NONE|WARNING|BLOCKED")]
    public string Muc { get; init; } = string.Empty;

    [JsonRequired, Required, StringLength(500, MinimumLength = 1)]
    public string LyDo { get; init; } = string.Empty;

    protected override IEnumerable<ValidationResult> ValidateBusiness()
    {
        if (string.IsNullOrWhiteSpace(LyDo))
            yield return new ValidationResult("Lý do cảnh báo không được chỉ chứa khoảng trắng.", [nameof(LyDo)]);
    }
}
