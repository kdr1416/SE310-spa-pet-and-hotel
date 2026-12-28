using System.Text.Json.Serialization;

namespace PetSpa.Core.DTOs.Notification;

/// <summary>
/// E65 item. Never carries payload, dedupe key, lease, body or the raw recipient.
/// <c>LyDoKhongChoGuiLai</c> is a stable reason code (never free text and never <c>LoiCuoi</c>): null when the row can be
/// retried or is not DEAD; otherwise one of APPOINTMENT_PASSED, APPOINTMENT_CHANGED, BOOKING_CANCELLED,
/// BOOKING_STATE_INVALID, NEWER_EMAIL_EXISTS, EMAIL_EXPIRED.
/// </summary>
public sealed record EmailOutboxItem(
    int Id,
    string Loai,
    int? MaDon,
    string NguoiNhan,
    string TrangThai,
    int SoLanThu,
    DateTimeOffset GuiLucSomNhat,
    string? LoiCuoi,
    DateTimeOffset? SentAt,
    DateTimeOffset CreatedAt,
    bool ChoPhepGuiLai,
    string? LyDoKhongChoGuiLai = null);

public sealed record PageEmailOutboxItem(
    IReadOnlyList<EmailOutboxItem> Items,
    int Trang,
    int KichThuocTrang,
    int TongSo);

/// <summary>E66 body: only the idempotency key.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class EmailOutboxRetryRequest : ContractCommand;
