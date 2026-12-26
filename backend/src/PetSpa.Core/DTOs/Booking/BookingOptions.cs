using System.ComponentModel.DataAnnotations;
using PetSpa.Core.DTOs.Availability;

namespace PetSpa.Core.DTOs.Booking;

public sealed class BookingOptionsQuery
{
    [Required]
    public DateOnly? Ngay { get; set; }
}

public sealed class BookingOptions
{
    public DateOnly Ngay { get; set; }
    public List<BookingShiftOption> Ca { get; set; } = [];
}

public class BookingShiftOption
{
    public int MaCa { get; set; }
    public string TenCa { get; set; } = string.Empty;
    public TimeOnly GioBatDau { get; set; }
    public TimeOnly GioKetThuc { get; set; }
    public int? MaKhungGio { get; set; }
    public bool MoNhanKhach { get; set; }
}

public sealed class DateRangeQuery
{
    [Required]
    public DateOnly? TuNgay { get; set; }

    [Required]
    public DateOnly? DenNgay { get; set; }
}

public sealed class StayShift : BookingShiftOption
{
    public int SlotConLai { get; set; }
    public int PhutConLai { get; set; }
}

public sealed record StayDay(DateOnly Ngay, bool NgayNghi, IReadOnlyList<StayShift> Ca, IReadOnlyList<RoomAvailability> Phong);
