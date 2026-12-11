using PetSpa.Core.Entities.Booking;
using PetSpa.Core.Enums;

namespace PetSpa.Core.Entities.Notification;

public class EmailOutbox
{
    public int Id { get; set; }
    public string Loai { get; set; } = string.Empty;
    public int? DonDatLichId { get; set; }
    public string NguoiNhan { get; set; } = string.Empty;
    public string Payload { get; set; } = "{}";
    public string? DedupeKey { get; set; }
    public EmailOutboxStatus TrangThai { get; set; } = EmailOutboxStatus.PENDING;
    public int SoLanThu { get; set; }
    public DateTimeOffset GuiLucSomNhat { get; set; }
    public DateTimeOffset? KhoaDen { get; set; }
    public string? LoiCuoi { get; set; }
    public DateTimeOffset? SentAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public DonDatLich? DonDatLich { get; set; }
}
