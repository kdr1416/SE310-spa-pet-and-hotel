namespace PetSpa.Core.DTOs.Notification;

// Internal command, not an HTTP DTO. Payload deliberately contains only identifiers/schedule parameters.
public sealed record EnqueueEmailRequest(string Loai, int? DonDatLichId = null)
{
    public Guid? RequestId { get; init; }
    public int? HoanCocId { get; init; }
    public DateOnly? NgayNhac { get; init; }
    public int? CaId { get; init; }
    public DateTimeOffset? BatDauCu { get; init; }
    public DateTimeOffset? KetThucCu { get; init; }
    public DateTimeOffset? BatDauMoi { get; init; }
    public DateTimeOffset? KetThucMoi { get; init; }
    public IReadOnlyList<int>? DanhSachMaDon { get; init; }
}

public sealed record EmailOutboxPayload
{
    public int? HoanCocId { get; init; }
    public DateTimeOffset? BatDauCu { get; init; }
    public DateTimeOffset? KetThucCu { get; init; }
    public DateTimeOffset? BatDauMoi { get; init; }
    public DateTimeOffset? KetThucMoi { get; init; }
    public IReadOnlyList<int>? DanhSachMaDon { get; init; }
}
