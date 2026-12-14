using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace PetSpa.Core.DTOs.Booking;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ExtensionWriteRequest : ContractCommand
{
    [JsonRequired]
    public bool OtpEmail { get; init; }

    [JsonRequired]
    public bool CocHotel { get; init; }

    [JsonRequired]
    public bool GiuCho { get; init; }

    protected override IEnumerable<ValidationResult> ValidateBusiness()
    {
        if (CocHotel && !GiuCho)
            yield return new ValidationResult("Bật cọc Hotel yêu cầu bật giữ chỗ.", [nameof(CocHotel)]);
    }
}

public sealed record ExtensionSettingsDto(bool OtpEmail, bool CocHotel, bool GiuCho, int PhienBan);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class VaccinationOverrideRequest : ContractCommand
{
    [JsonRequired]
    public List<int> MaDichVuTrongDon { get; init; } = [];

    [JsonRequired]
    public bool YeuCau { get; init; }

    [JsonRequired, Required, StringLength(1000, MinimumLength = 1)]
    public string LyDo { get; init; } = string.Empty;

    [JsonRequired]
    public bool XacNhanDaThongBao { get; init; }

    protected override IEnumerable<ValidationResult> ValidateBusiness()
    {
        if (MaDichVuTrongDon is null || MaDichVuTrongDon.Count == 0)
            yield return new ValidationResult("Phải chọn ít nhất một dịch vụ trong đơn.", [nameof(MaDichVuTrongDon)]);
        else if (MaDichVuTrongDon.Any(id => id <= 0) || MaDichVuTrongDon.Distinct().Count() != MaDichVuTrongDon.Count)
            yield return new ValidationResult("Danh sách mã dịch vụ trong đơn phải dương và không trùng lặp.", [nameof(MaDichVuTrongDon)]);

        if (string.IsNullOrWhiteSpace(LyDo) || LyDo.Trim().Length > 1000)
            yield return new ValidationResult("Lý do phải từ 1 đến 1000 ký tự.", [nameof(LyDo)]);

        if (!XacNhanDaThongBao)
            yield return new ValidationResult("Phải xác nhận đã thông báo khách hàng.", [nameof(XacNhanDaThongBao)]);
    }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class FeeWaiverRequest : ContractCommand
{
    [JsonRequired]
    public decimal SoTienDuKien { get; init; }

    [JsonRequired, Required, StringLength(1000, MinimumLength = 1)]
    public string LyDo { get; init; } = string.Empty;

    protected override IEnumerable<ValidationResult> ValidateBusiness()
    {
        if (SoTienDuKien < 0m || SoTienDuKien > 99_999_999_999_999m || decimal.Truncate(SoTienDuKien) != SoTienDuKien)
            yield return new ValidationResult("Số tiền dự kiến phải là số nguyên VND không âm.", [nameof(SoTienDuKien)]);

        if (string.IsNullOrWhiteSpace(LyDo) || LyDo.Trim().Length > 1000)
            yield return new ValidationResult("Lý do phải từ 1 đến 1000 ký tự.", [nameof(LyDo)]);
    }
}
