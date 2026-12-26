using Microsoft.EntityFrameworkCore;
using PetSpa.Api.Data;
using PetSpa.Core.DTOs.Availability;
using PetSpa.Core.DTOs.Booking;
using PetSpa.Core.Enums;

namespace PetSpa.Api.Services;

public sealed class HotelCapacityCalculator(PetSpaDbContext context)
{
    private static readonly TimeZoneInfo BusinessZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh");

    /// <summary>First day the room is free again. A same-day stay still uses the room on its intake day.</summary>
    public static DateOnly OccupiedUntil(DateOnly checkInDate, DateOnly checkOutDate) =>
        checkOutDate > checkInDate ? checkOutDate : checkInDate.AddDays(1);

    public async Task<IReadOnlyList<RoomAvailability>> CheckRoomAvailabilityAsync(DateOnly checkInDate,
        DateOnly checkOutDate, IReadOnlyCollection<int> roomTypeIds, int? excludeBookingId,
        DateTimeOffset now, CancellationToken ct)
    {
        if (checkOutDate < checkInDate) throw new ArgumentException("Ngày trả không được trước ngày nhận.");
        if (roomTypeIds.Any(id => id <= 0)) throw new ArgumentException("Mã loại phòng phải dương.");
        if (roomTypeIds.Count == 0) return [];
        var occupiedUntil = OccupiedUntil(checkInDate, checkOutDate);
        var ids = roomTypeIds.Distinct().ToList();
        var rooms = await context.LoaiPhongSet.AsNoTracking().Where(x => ids.Contains(x.Id)).OrderBy(x => x.Id)
            .Select(x => new { x.Id, x.SoLuongPhong }).ToListAsync(ct);
        var holds = await ReadHoldsAsync(checkInDate, occupiedUntil, ids, excludeBookingId, now, ct);
        var result = new List<RoomAvailability>();
        foreach (var room in rooms)
            for (var day = checkInDate; day < occupiedUntil; day = day.AddDays(1))
                result.Add(new RoomAvailability { MaLoaiPhong = room.Id, Ngay = day,
                    SuatConLai = Math.Max(0, room.SoLuongPhong - holds[(room.Id, day)].Count()) });
        return result;
    }

    public async Task<IReadOnlyList<RoomCalendarCell>> GetCalendarAsync(
        DateOnly from, DateOnly to, DateTimeOffset now, CancellationToken ct)
    {
        var until = to.AddDays(1);
        var rooms = await context.LoaiPhongSet.AsNoTracking().OrderBy(x => x.Id)
            .Select(x => new { x.Id, x.TenPhong, x.SoLuongPhong, x.IsActive }).ToListAsync(ct);
        var holds = await ReadHoldsAsync(from, until, rooms.ConvertAll(x => x.Id), excludeBookingId: null, now, ct);
        var cells = new List<RoomCalendarCell>();
        // A retired room type stays visible while a pet still holds it.
        foreach (var room in rooms.Where(x => x.IsActive || holds.Any(hold => hold.Key.Room == x.Id)))
            for (var day = from; day < until; day = day.AddDays(1))
            {
                var held = holds[(room.Id, day)].OrderBy(hold => hold.MaChiTietDon).ToArray();
                cells.Add(new RoomCalendarCell(room.Id, room.TenPhong, day, room.SoLuongPhong,
                    Math.Max(0, room.SoLuongPhong - held.Length), held));
            }
        return cells;
    }

    // One entry per pet and night, for the nights from checkInDate up to but not including occupiedUntil.
    private async Task<ILookup<(int Room, DateOnly Day), RoomHold>> ReadHoldsAsync(DateOnly checkInDate, DateOnly occupiedUntil,
        List<int> ids, int? excludeBookingId, DateTimeOffset now, CancellationToken ct)
    {
        var firstNight = new DateTimeOffset(checkInDate.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(7)).ToUniversalTime();
        var endNight = new DateTimeOffset(occupiedUntil.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(7)).ToUniversalTime();
        var holds = await context.ChiTietDonSet.AsNoTracking()
            .Where(p => p.LoaiPhongId.HasValue && ids.Contains(p.LoaiPhongId.Value) && p.DonDatLichId != excludeBookingId &&
                (p.DonDatLich.TrangThai == BookingState.PENDING || p.DonDatLich.TrangThai == BookingState.CONFIRMED ||
                    p.DonDatLich.TrangThai == BookingState.IN_PROGRESS) &&
                p.DonDatLich.BatDauDuKien < endNight && p.DonDatLich.KetThucDuKien > firstNight &&
                !(p.DonDatLich.TrangThai == BookingState.PENDING && p.DonDatLich.TienCocDonDatLich != null &&
                    p.DonDatLich.TienCocDonDatLich.TrangThaiYeuCau == DepositRequestState.CHO_THU &&
                    p.DonDatLich.TienCocDonDatLich.HetHanAt <= now))
            .Select(p => new { p.Id, p.DonDatLichId, p.TenPetSnapshot, RoomId = p.LoaiPhongId!.Value, Start = p.DonDatLich.BatDauDuKien,
                End = p.DonDatLich.KetThucDuKien, p.SoDemChot, p.SoDemDaO, p.CheckInAt, p.TraLaiAt, p.TrangThaiChamSoc })
            .ToListAsync(ct);
        var occupied = new List<((int Room, DateOnly Day) Night, RoomHold Hold)>();
        foreach (var hold in holds)
        {
            var start = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(hold.Start, BusinessZone).DateTime);
            var end = OccupiedUntil(start, hold.SoDemChot.HasValue ? start.AddDays(hold.SoDemChot.Value) :
                DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(hold.End, BusinessZone).DateTime));
            if (hold.TrangThaiChamSoc == PetCareState.CANCELLED)
            {
                if (hold.CheckInAt is null) continue;
                if (hold.TraLaiAt.HasValue) end = start.AddDays(hold.SoDemDaO ?? 0);
            }
            var from = start > checkInDate ? start : checkInDate;
            var to = end < occupiedUntil ? end : occupiedUntil;
            for (var day = from; day < to; day = day.AddDays(1))
                occupied.Add(((hold.RoomId, day), new RoomHold(hold.DonDatLichId, hold.Id, hold.TenPetSnapshot)));
        }
        return occupied.ToLookup(x => x.Night, x => x.Hold);
    }

    public async Task LockRoomTypesAsync(int[] roomTypeIds, CancellationToken ct)
    {
        if (context.Database.CurrentTransaction is null) throw new InvalidOperationException("Khóa phòng cần transaction của caller.");
        if (roomTypeIds.Any(id => id <= 0)) throw new ArgumentException("Mã loại phòng phải dương.");
        var ids = roomTypeIds.Distinct().Order().ToArray();
        if (ids.Length == 0) return;
        await context.Database.SqlQuery<int>($"SELECT id AS \"Value\" FROM loai_phong WHERE id = ANY({ids}) ORDER BY id FOR UPDATE")
            .ToListAsync(ct);
    }
}
