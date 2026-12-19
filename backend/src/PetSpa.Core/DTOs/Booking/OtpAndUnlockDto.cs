using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Text.Json.Serialization;

namespace PetSpa.Core.DTOs.Booking;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class OtpSendRequest : ContractCommand
{
    [JsonRequired, Required, RegularExpression("BOOKING|EXISTING_PETS")]
    public string MucDich { get; init; } = string.Empty;

    [JsonRequired, Required, RegularExpression("^[0-9]{10}$")]
    public string SoDienThoai { get; init; } = string.Empty;

    [JsonRequired, Required, EmailAddress, StringLength(254)]
    public string Email { get; init; } = string.Empty;
}

public sealed record OtpChallengeDto(Guid ChallengeId, DateTimeOffset HetHanAt, int GuiLaiSau);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class OtpVerifyRequest
{
    [JsonRequired]
    public Guid ChallengeId { get; init; }

    [JsonRequired, Required, RegularExpression("^[0-9]{6}$")]
    public string MaOtp { get; init; } = string.Empty;
}

public sealed record OtpProofDto(string Proof, string MucDich, DateTimeOffset HetHanAt);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class VerifiedPetQueryRequest
{
    [JsonRequired, Required, StringLength(512, MinimumLength = 16)]
    public string PetProof { get; init; } = string.Empty;
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class TrackingUnlockRequest : ContractCommand
{
    [JsonRequired, Required, RegularExpression("^[0-9]{10}$")]
    public string SoDienThoai { get; init; } = string.Empty;

    [JsonRequired, Required, StringLength(64, MinimumLength = 1)]
    public string Ip { get; init; } = string.Empty;

    [JsonRequired, Required, StringLength(1000, MinimumLength = 1)]
    public string LyDo { get; init; } = string.Empty;

    protected override IEnumerable<ValidationResult> ValidateBusiness()
    {
        if (!IPAddress.TryParse(Ip.Trim(), out _))
            yield return new ValidationResult("Địa chỉ IP không hợp lệ.", [nameof(Ip)]);

        if (string.IsNullOrWhiteSpace(LyDo) || LyDo.Trim().Length > 1000)
            yield return new ValidationResult("Lý do phải từ 1 đến 1000 ký tự.", [nameof(LyDo)]);
    }
}
