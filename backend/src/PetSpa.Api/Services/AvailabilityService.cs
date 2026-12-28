using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using PetSpa.Api.Data;
using PetSpa.Api.Services.Care;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Availability;
using PetSpa.Core.DTOs.Booking;
using PetSpa.Core.Entities.Scheduling;
using PetSpa.Core.Services;

namespace PetSpa.Api.Services;

public sealed class AvailabilityService(
    PetSpaDbContext context,
    SpaCapacityCalculator capacity,
    HotelCapacityCalculator hotelCapacity,
    TimeProvider clock) : IAvailabilityService
{
    public async Task<AvailabilityCheck> CheckAvailabilityAsync(AvailabilityQuery query, CancellationToken cancellationToken = default)
    {
        if (query.MaKhungGio <= 0 || query.MaKhungGioTra is <= 0 || query.NgayTra == default || query.ThuCung is not { Count: > 0 }
            || query.ThuCung.Any(pet => pet is null || (pet.DichVu.Count == 0 && !pet.MaLoaiPhong.HasValue)
                || pet.DichVu.Any(service => service is null
                    || (!service.MaDichVu.HasValue && !service.MaCombo.HasValue)
                    || (service.MaDichVu.HasValue && service.MaCombo.HasValue)
                    || (service.MaDichVu.HasValue && service.MaDichVu.Value <= 0)
                    || (service.MaCombo.HasValue && service.MaCombo.Value <= 0)
                    || service.MaKhungGio <= 0)
                || (pet.MaLoaiPhong.HasValue && pet.MaLoaiPhong.Value <= 0)))
        {
            return Invalid("Chọn ít nhất một dịch vụ Spa đơn hoặc phòng Hotel cho mỗi thú cưng.");
        }

        var lines = query.ThuCung.SelectMany((pet, index) =>
            pet.DichVu.Select(service => new
            {
                PetIndex = index,
                ServiceId = service.MaDichVu,
                ComboId = service.MaCombo,
                SlotId = service.MaKhungGio
            })).ToArray();

        var slotIds = lines.Select(line => line.SlotId).Append(query.MaKhungGio)
            .Append(query.MaKhungGioTra ?? query.MaKhungGio).Distinct().ToList();
        var slots = await context.KhungGioDatLichSet.AsNoTracking().Include(slot => slot.CaLamViec)
            .Where(slot => slotIds.Contains(slot.Id)).ToDictionaryAsync(slot => slot.Id, cancellationToken);
        if (!slots.TryGetValue(query.MaKhungGio, out var intake))
            return new AvailabilityCheck(null, "NOT_FOUND", "Không tìm thấy khung giờ đặt lịch.");

        if (slots.Count != slotIds.Count)
            return Invalid("Khung giờ dịch vụ không tồn tại.");

        var hasHotel = query.ThuCung.Any(pet => pet.MaLoaiPhong.HasValue);

        if (hasHotel)
        {
            if (query.NgayTra < intake.Ngay)
                return new AvailabilityCheck(null, "INVALID_DATE_RANGE", "Ngày trả phòng không được trước ngày nhận phòng.");
            if (query.NgayTra == intake.Ngay && !query.MaKhungGioTra.HasValue)
                return Invalid("Trả phòng trong ngày nhận phải chọn ca trả.");
            if (query.MaKhungGioTra is { } returnSlotId && slots[returnSlotId].Ngay != query.NgayTra)
                return Invalid("Ca trả phải thuộc ngày trả phòng.");

            if (slots.Values.Any(slot => slot.Ngay < intake.Ngay || slot.Ngay > query.NgayTra
                || (slot.Ngay == intake.Ngay && slot.CaLamViec.GioBatDau < intake.CaLamViec.GioBatDau)))
            {
                return Invalid("Ca thực hiện phải nằm trong khoảng thời gian lưu trú và từ ca tiếp nhận trở đi.");
            }

            if (FindSessionError(query.ThuCung, slots, query.MaKhungGioTra) is { } sessionError)
                return Invalid(sessionError);

            // D17: intake.Ngay and NgayTra cannot fall on a holiday
            var holidayDates = await context.NgayNghiSet.AsNoTracking()
                .Where(h => h.Ngay == intake.Ngay || h.Ngay == query.NgayTra)
                .Select(h => h.Ngay).ToListAsync(cancellationToken);
            if (holidayDates.Contains(intake.Ngay) || holidayDates.Contains(query.NgayTra))
            {
                return new AvailabilityCheck(null, "CAPACITY_EXCEEDED", "Ngày tiếp nhận hoặc ngày trả phòng rơi vào ngày nghỉ.");
            }
        }
        else
        {
            if (query.MaKhungGioTra.HasValue)
                return Invalid("Chỉ đơn có phòng Hotel mới chọn ca trả.");
            if (query.NgayTra != intake.Ngay
                || slots.Values.Any(slot => slot.Ngay != intake.Ngay || slot.CaLamViec.GioBatDau < intake.CaLamViec.GioBatDau))
            {
                return Invalid("Ca thực hiện phải từ ca tiếp nhận trở đi, trong cùng ngày.");
            }
        }

        var singleServiceIds = lines.Where(l => l.ServiceId.HasValue).Select(l => l.ServiceId!.Value).Distinct().ToList();
        var singleServices = await context.DichVuSet.AsNoTracking()
            .Where(service => singleServiceIds.Contains(service.Id) && service.IsActive
                && service.LoaiDichVu != "SPA_ADVANCED" && service.TenDichVu != "Cắt tỉa tạo kiểu"
                && service.ThoiLuongPhut > 0)
            .ToDictionaryAsync(service => service.Id, service => service.ThoiLuongPhut, cancellationToken);
        if (singleServices.Count != singleServiceIds.Count)
            return Invalid("Dịch vụ không tồn tại hoặc không thể đặt riêng.");

        var comboIds = lines.Where(l => l.ComboId.HasValue).Select(l => l.ComboId!.Value).Distinct().ToList();
        var combos = await context.ComboSet.AsNoTracking()
            .Where(combo => comboIds.Contains(combo.Id) && combo.IsActive)
            .Include(combo => combo.ChiTietComboComboItems).ThenInclude(ct => ct.DichVu)
            .ToDictionaryAsync(combo => combo.Id, cancellationToken);
        if (combos.Count != comboIds.Count)
            return Invalid("Combo không tồn tại hoặc đã ngừng hoạt động.");

        var comboDurations = combos.ToDictionary(
            kvp => kvp.Key,
            kvp => kvp.Value.ChiTietComboComboItems.Where(ct => ct.DichVu.IsActive).Sum(ct => ct.DichVu.ThoiLuongPhut));

        var demands = lines.GroupBy(line => line.SlotId).ToDictionary(
            group => group.Key,
            group => new SpaSlotDemand(
                slots[group.Key],
                group.Select(line => line.PetIndex).Distinct().Count(),
                group.Sum(line => line.ServiceId.HasValue
                    ? (long)singleServices[line.ServiceId.Value]
                    : (long)comboDurations[line.ComboId!.Value])));

        // Only read for the capacity left in the intake shift; FindCapacityIssues ignores it without a Spa session there.
        demands.TryAdd(intake.Id, new SpaSlotDemand(intake, 0, 0));

        var now = clock.GetUtcNow();
        var spaResult = await capacity.CheckAsync(demands.Values, cancellationToken, readAsOfNow: now);
        IReadOnlyList<RoomAvailability> rooms = [];
        var roomNames = new Dictionary<int, string>();
        if (hasHotel)
        {
            var roomTypeIds = query.ThuCung
                .Where(pet => pet.MaLoaiPhong.HasValue)
                .Select(pet => pet.MaLoaiPhong!.Value)
                .Distinct().ToList();

            roomNames = await context.LoaiPhongSet.AsNoTracking().Where(room => roomTypeIds.Contains(room.Id))
                .ToDictionaryAsync(room => room.Id, room => room.TenPhong, cancellationToken);
            if (roomNames.Count != roomTypeIds.Count)
                return new AvailabilityCheck(null, "CAPACITY_EXCEEDED", "Không đủ công suất phòng đã chọn.");
            rooms = await hotelCapacity.CheckRoomAvailabilityAsync(
                intake.Ngay, query.NgayTra, roomTypeIds, excludeBookingId: null, now: now, ct: cancellationToken);
        }

        var issues = FindCapacityIssues(query.ThuCung, slots, intake, query.NgayTra, query.MaKhungGioTra, spaResult, rooms, roomNames);
        if (issues.Find(issue => issue.IsClosed) is { } closed)
            return new AvailabilityCheck(null, "CAPACITY_EXCEEDED", closed.Message);

        var main = spaResult[intake.Id];
        return new AvailabilityCheck(new AvailabilityResponse
        {
            MaKhungGio = intake.Id,
            SlotConLai = main.SeatsLeft,
            PhutConLai = main.MinutesLeft,
            Phong = rooms.ToList(),
            CoTheDat = issues.Count == 0,
            LyDo = issues.Count == 0 ? null : string.Join(" ", issues.Select(issue => issue.Detail))
        });
    }

    public async Task<ApiResponse<IReadOnlyList<StayDay>>> GetStayAsync(
        DateOnly tuNgay, DateOnly denNgay, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var today = CareOperation.HcmDate(now);
        if (tuNgay < today || denNgay < tuNgay || denNgay > today.AddDays(90))
            return ApiResponse<IReadOnlyList<StayDay>>.Fail("Khoảng ngày phải nằm trong 90 ngày tới.", "VALIDATION_FAILED",
                [new() { Field = "denNgay", Message = "Chọn khoảng ngày từ hôm nay đến 90 ngày tới." }]);

        try
        {
            var holidays = await context.NgayNghiSet.AsNoTracking().Where(x => x.Ngay >= tuNgay && x.Ngay <= denNgay)
                .Select(x => x.Ngay).ToListAsync(cancellationToken);
            var shifts = await context.CaLamViecSet.AsNoTracking().Where(x => x.IsActive)
                .OrderBy(x => x.GioBatDau).ThenBy(x => x.Id).ToListAsync(cancellationToken);
            var slots = await context.KhungGioDatLichSet.AsNoTracking().Include(x => x.CaLamViec)
                .Where(x => x.Ngay >= tuNgay && x.Ngay <= denNgay).ToListAsync(cancellationToken);
            var slotByShift = slots.ToDictionary(x => (x.Ngay, x.CaLamViecId));
            var left = await capacity.CheckAsync(slots.ConvertAll(x => new SpaSlotDemand(x, 0, 0)), cancellationToken, readAsOfNow: now);
            var roomIds = await context.LoaiPhongSet.AsNoTracking().Where(x => x.IsActive).Select(x => x.Id).ToListAsync(cancellationToken);
            var rooms = (await hotelCapacity.CheckRoomAvailabilityAsync(
                tuNgay, denNgay.AddDays(1), roomIds, excludeBookingId: null, now, cancellationToken)).ToLookup(x => x.Ngay);

            var days = Enumerable.Range(0, denNgay.DayNumber - tuNgay.DayNumber + 1).Select(tuNgay.AddDays).Select(day =>
            {
                var holiday = holidays.Contains(day);
                return new StayDay(day, holiday, shifts.ConvertAll(shift =>
                {
                    var slot = slotByShift.GetValueOrDefault((day, shift.Id));
                    var open = !holiday && slot is { MoNhanKhach: true };
                    return new StayShift
                    {
                        MaCa = shift.Id, TenCa = shift.TenCa, GioBatDau = shift.GioBatDau, GioKetThuc = shift.GioKetThuc,
                        MaKhungGio = slot?.Id, MoNhanKhach = open,
                        SlotConLai = open ? left[slot!.Id].SeatsLeft : 0,
                        PhutConLai = open ? left[slot!.Id].MinutesLeft : 0
                    };
                }), rooms[day].ToArray());
            }).ToArray();
            return ApiResponse<IReadOnlyList<StayDay>>.Ok(days);
        }
        catch (Exception error) when (error is NpgsqlException { IsTransient: true } or
            InvalidOperationException { InnerException: NpgsqlException { IsTransient: true } })
        {
            return ApiResponse<IReadOnlyList<StayDay>>.Fail("Dịch vụ tạm thời không khả dụng.", "TEMPORARY_FAILURE");
        }
    }

    // E03, E04 and E05 must agree on a stay, so BookingCreateService uses the two rules below as well.
    internal static string? FindSessionError(List<PetDemand> pets,
        IReadOnlyDictionary<int, KhungGioDatLich> slots, int? returnSlotId)
    {
        if (returnSlotId is { } id && pets.SelectMany(pet => pet.DichVu).Select(service => slots[service.MaKhungGio])
            .Any(slot => slot.Ngay == slots[id].Ngay && slot.CaLamViec.GioBatDau > slots[id].CaLamViec.GioBatDau))
            return "Buổi Spa trong ngày trả không được sau ca trả.";

        foreach (var pet in pets)
        {
            var comboDays = pet.DichVu.Where(service => service.MaCombo.HasValue)
                .Select(service => slots[service.MaKhungGio].Ngay).ToHashSet();
            if (pet.DichVu.Any(service => service.MaDichVu.HasValue && comboDays.Contains(slots[service.MaKhungGio].Ngay)))
                return "Combo và dịch vụ lẻ của cùng một bé không được cùng ngày.";

            foreach (var package in pet.DichVu.GroupBy(service => (service.MaDichVu, service.MaCombo)))
            {
                var days = package.Select(service => slots[service.MaKhungGio].Ngay.DayNumber).Order().ToArray();
                if (days.Zip(days.Skip(1), (first, next) => next - first).Any(gap => gap is < 1 or > 7))
                    return "Các buổi của cùng một gói phải cách nhau từ 1 đến 7 ngày.";
            }
        }
        return null;
    }

    /// <summary>One issue per closed shift, short Spa session and short night. Message is the text sent before issues were itemised.</summary>
    internal static List<CapacityIssue> FindCapacityIssues(List<PetDemand> pets,
        IReadOnlyDictionary<int, KhungGioDatLich> slots, KhungGioDatLich intake, DateOnly checkoutDate, int? returnSlotId,
        IReadOnlyDictionary<int, SpaSlotCapacity> spa, IReadOnlyList<RoomAvailability> rooms, IReadOnlyDictionary<int, string> roomNames)
    {
        var issues = new List<CapacityIssue>();
        if (!IsOpen(intake))
            issues.Add(new("maKhungGio", "Khung giờ đang đóng tiếp nhận.", "Khung giờ đang đóng tiếp nhận.", true));
        if (returnSlotId is { } id && !IsOpen(slots[id]))
            issues.Add(new("maKhungGioTra", "Ca trả đang đóng tiếp nhận.", "Ca trả đang đóng tiếp nhận.", true));

        var sessions = pets.SelectMany((pet, petIndex) => pet.DichVu.Select((service, index) =>
            (service.MaKhungGio, Field: $"thuCung[{petIndex}].dichVu[{index}].maKhungGio")));
        foreach (var (slotId, field) in sessions.DistinctBy(session => session.MaKhungGio))
            if (spa[slotId] is { CapacityError: { } error } capacity)
                issues.Add(new(field, $"{slots[slotId].CaLamViec.TenCa} ngày {Format(slots[slotId].Ngay)}: {error}", error, capacity.IsClosed));

        var unit = checkoutDate == intake.Ngay ? "ngày" : "đêm";
        foreach (var room in rooms.Where(room => room.SuatConLai < pets.Count(pet => pet.MaLoaiPhong == room.MaLoaiPhong)))
            issues.Add(new($"thuCung[{pets.FindIndex(pet => pet.MaLoaiPhong == room.MaLoaiPhong)}].maLoaiPhong",
                $"{roomNames[room.MaLoaiPhong]} {unit} {Format(room.Ngay)} không đủ chỗ.", "Không đủ công suất phòng đã chọn.", false));
        return issues;

        static bool IsOpen(KhungGioDatLich slot) => slot.MoNhanKhach && slot.CaLamViec.IsActive;
        static string Format(DateOnly day) => day.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
    }

    internal sealed record CapacityIssue(string Field, string Detail, string Message, bool IsClosed);

    private static AvailabilityCheck Invalid(string message) => new(null, "VALIDATION_FAILED", message);
}
