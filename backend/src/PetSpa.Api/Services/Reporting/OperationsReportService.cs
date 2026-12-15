using Microsoft.EntityFrameworkCore;
using Npgsql;
using PetSpa.Api.Data;
using PetSpa.Api.Services.Care;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Reporting;
using PetSpa.Core.Enums;

namespace PetSpa.Api.Services.Reporting;

public sealed class OperationsReportService(PetSpaDbContext db, CareOperation care)
{
    public async Task<OperationsReportResult> GetAsync(int actorId, OperationsReportQuery query, CancellationToken ct)
    {
        try
        {
            if (await care.FindEmployeeWithGrantAsync(actorId, "REPORT_READ", ct) is null)
                return new(403, Message: "Bạn không có quyền xem báo cáo.", ErrorCode: "FORBIDDEN");

            var (period, errorCode, error) = ReportPeriod.Parse(query.TuNgay, query.DenNgay, query.Nhom);
            if (period is null)
                return new(400, Message: "Tham số báo cáo không hợp lệ.", ErrorCode: errorCode, Errors: [error!]);

            var report = await ComputeAsync(period, ct);
            return new(200, report, "Lấy báo cáo vận hành thành công.");
        }
        catch (Exception ex) when (ex is TimeoutException or NpgsqlException { IsTransient: true })
        {
            return new(503, Message: "Báo cáo tạm thời không khả dụng.", ErrorCode: "TEMPORARY_FAILURE");
        }
    }

    private async Task<OperationsReport> ComputeAsync(ReportPeriod period, CancellationToken ct)
    {
        var (prevFrom, prevTo) = PreviousPeriod(period);
        var minDate = prevFrom;
        var maxDate = period.DenNgay;

        var activeShifts = await db.CaLamViecSet.AsNoTracking()
            .Where(s => s.IsActive)
            .OrderBy(s => s.GioBatDau)
            .ThenBy(s => s.Id)
            .Select(s => new { s.Id, s.TenCa })
            .ToListAsync(ct);

        var slots = await db.KhungGioDatLichSet.AsNoTracking()
            .Where(s => s.Ngay >= minDate && s.Ngay <= maxDate)
            .Select(s => new SlotRow(s.Ngay, s.TongSlot, s.SlotDaDat, s.TranPhut, s.PhutDaGiu))
            .ToListAsync(ct);

        var bookings = await db.DonDatLichSet.AsNoTracking()
            .Where(b => b.KhungGio.Ngay >= minDate && b.KhungGio.Ngay <= maxDate)
            .Select(b => new BookingRow(
                b.KhungGio.Ngay,
                b.KhungGio.CaLamViecId,
                b.TrangThai,
                b.LoaiHuy,
                b.ChiTietDonDonDatLichItems
                    .Where(p => p.TrangThaiChamSoc != PetCareState.CANCELLED)
                    .Select(p => new PetRow(
                        p.LoaiPhongId != null,
                        p.DichVuTrongDonChiTietDonItems.Any(s => s.TrangThai != OrderServiceState.HUY)))
                    .ToList()))
            .ToListAsync(ct);

        var queryFrom = DateOnly.FromDayNumber(Math.Max(0, minDate.DayNumber - 1));
        var queryTo = DateOnly.FromDayNumber(Math.Min(DateOnly.MaxValue.DayNumber, maxDate.DayNumber + 1));
        var utcFrom = new DateTimeOffset(queryFrom.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var utcTo = new DateTimeOffset(queryTo.ToDateTime(TimeOnly.MaxValue), TimeSpan.Zero);

        var createdBookingsRaw = await db.DonDatLichSet.AsNoTracking()
            .Where(b => b.CreatedAt >= utcFrom && b.CreatedAt <= utcTo)
            .Select(b => new { b.CreatedAt, IsPublic = b.TaoBoiId == null })
            .ToListAsync(ct);

        var createdBookings = createdBookingsRaw
            .Select(b => new NewBookingRow(CareOperation.HcmDate(b.CreatedAt), b.IsPublic))
            .Where(b => b.LocalDate >= minDate && b.LocalDate <= maxDate)
            .ToList();

        var currentBookings = bookings.Where(b => b.Ngay >= period.TuNgay && b.Ngay <= period.DenNgay).ToList();
        var currentSlots = slots.Where(s => s.Ngay >= period.TuNgay && s.Ngay <= period.DenNgay).ToList();
        var currentCreated = createdBookings.Where(b => b.LocalDate >= period.TuNgay && b.LocalDate <= period.DenNgay).ToList();

        var prevBookings = bookings.Where(b => b.Ngay >= prevFrom && b.Ngay <= prevTo).ToList();
        var prevCreated = createdBookings.Where(b => b.LocalDate >= prevFrom && b.LocalDate <= prevTo).ToList();

        var currSummary = Summarize(currentBookings, currentSlots, currentCreated);
        var prevSummary = Summarize(prevBookings, [], prevCreated);

        var unfinished = period.DenNgay >= CareOperation.HcmDate(DateTimeOffset.UtcNow);
        var comparisons = new OperationsComparisonSet(
            Compare(currSummary.BookingMoi.Tong, prevSummary.BookingMoi.Tong, prevFrom, prevTo, unfinished),
            Compare(currSummary.SoBooking, prevSummary.SoBooking, prevFrom, prevTo, unfinished),
            Compare(currSummary.TyLeNoShow, prevSummary.TyLeNoShow, prevFrom, prevTo, unfinished),
            Compare(currSummary.TyLeHuy, prevSummary.TyLeHuy, prevFrom, prevTo, unfinished));

        var overview = new OperationsOverview(
            currSummary.BookingMoi,
            currSummary.SoBooking,
            currSummary.TheoTrangThai,
            currSummary.HuyTheoLoai,
            currSummary.TyLeNoShow,
            currSummary.TyLeHuy,
            currSummary.LapDaySlot,
            currSummary.SoPet,
            comparisons);

        var buckets = period.Buckets().Select(bucket =>
        {
            var bBookings = currentBookings.Where(b => b.Ngay >= bucket.KyTuNgay && b.Ngay <= bucket.KyDenNgay).ToList();
            var bSlots = currentSlots.Where(s => s.Ngay >= bucket.KyTuNgay && s.Ngay <= bucket.KyDenNgay).ToList();
            var bCreated = currentCreated.Where(b => b.LocalDate >= bucket.KyTuNgay && b.LocalDate <= bucket.KyDenNgay).ToList();
            var s = Summarize(bBookings, bSlots, bCreated);

            return new OperationsBucket(
                bucket.KyTuNgay,
                bucket.KyDenNgay,
                s.BookingMoi,
                s.SoBooking,
                s.HuyTheoLoai.NoShow,
                s.HuyTheoLoai.CustomerCancelled + s.HuyTheoLoai.StaffCancelled,
                s.SoPet,
                s.TyLeNoShow,
                s.LapDaySlot);
        }).ToArray();

        var petCountsByDayShift = currentBookings
            .GroupBy(b => (Thu: IsoDayOfWeek(b.Ngay.DayOfWeek), b.CaId))
            .ToDictionary(g => g.Key, g => g.Sum(b => b.Pets.Count));

        var heatmap = new List<OperationsHeatmapCell>(7 * activeShifts.Count);
        for (var thu = 1; thu <= 7; thu++)
        {
            foreach (var shift in activeShifts)
            {
                petCountsByDayShift.TryGetValue((thu, shift.Id), out var soPet);
                heatmap.Add(new OperationsHeatmapCell(thu, shift.Id, shift.TenCa, soPet));
            }
        }

        return new OperationsReport(overview, buckets, heatmap);
    }

    private static PeriodSummary Summarize(
        IReadOnlyList<BookingRow> bookings,
        IReadOnlyList<SlotRow> slots,
        IReadOnlyList<NewBookingRow> created)
    {
        var pub = created.Count(b => b.IsPublic);
        var counter = created.Count - pub;
        var bookingMoi = new OperationsNewBookings(pub, counter, created.Count);

        var soBooking = bookings.Count;
        var theoTrangThai = new OperationsStatusBreakdown(
            bookings.Count(b => b.TrangThai == BookingState.PENDING),
            bookings.Count(b => b.TrangThai == BookingState.CONFIRMED),
            bookings.Count(b => b.TrangThai == BookingState.IN_PROGRESS),
            bookings.Count(b => b.TrangThai == BookingState.COMPLETED),
            bookings.Count(b => b.TrangThai == BookingState.CANCELLED));

        var cancelled = bookings.Where(b => b.TrangThai == BookingState.CANCELLED).ToList();
        var customerCancelled = cancelled.Count(b => b.LoaiHuy == CancellationType.CUSTOMER_CANCELLED);
        var staffRejected = cancelled.Count(b => b.LoaiHuy == CancellationType.STAFF_REJECTED);
        var noShow = cancelled.Count(b => b.LoaiHuy == CancellationType.NO_SHOW);
        var staffCancelled = cancelled.Count(b => b.LoaiHuy == CancellationType.STAFF_CANCELLED);
        var khac = cancelled.Count(b => b.LoaiHuy is null);

        var huyTheoLoai = new OperationsCancellationBreakdown(
            customerCancelled, staffRejected, noShow, staffCancelled, khac);

        var mauSo = soBooking - staffRejected;
        decimal? tyLeNoShow = mauSo > 0
            ? Math.Round((decimal)noShow / mauSo, 4, MidpointRounding.AwayFromZero)
            : null;
        decimal? tyLeHuy = mauSo > 0
            ? Math.Round((decimal)(customerCancelled + staffCancelled) / mauSo, 4, MidpointRounding.AwayFromZero)
            : null;

        var sumTongSlot = slots.Sum(s => s.TongSlot);
        var sumSlotDaDat = slots.Sum(s => s.SlotDaDat);
        var sumTranPhut = slots.Sum(s => s.TranPhut);
        var sumPhutDaGiu = slots.Sum(s => s.PhutDaGiu);

        var lapDaySlot = new OperationsSlotFill(
            sumTongSlot > 0 ? Math.Round((decimal)sumSlotDaDat / sumTongSlot, 4, MidpointRounding.AwayFromZero) : null,
            sumTranPhut > 0 ? Math.Round((decimal)sumPhutDaGiu / sumTranPhut, 4, MidpointRounding.AwayFromZero) : null);

        var spa = 0;
        var hotel = 0;
        var combo = 0;
        var petKhac = 0;
        foreach (var booking in bookings)
        {
            foreach (var pet in booking.Pets)
            {
                if (pet.HasHotel && pet.HasSpa) combo++;
                else if (pet.HasHotel) hotel++;
                else if (pet.HasSpa) spa++;
                else petKhac++;
            }
        }

        return new PeriodSummary(
            bookingMoi,
            soBooking,
            theoTrangThai,
            huyTheoLoai,
            tyLeNoShow,
            tyLeHuy,
            lapDaySlot,
            new OperationsPetBreakdown(spa, hotel, combo, petKhac));
    }

    private static OperationsPeriodComparison Compare(
        decimal? current,
        decimal? previous,
        DateOnly prevFrom,
        DateOnly prevTo,
        bool unfinished)
    {
        decimal? pct = current is not null && previous is not null && previous != 0m
            ? Math.Round((current.Value - previous.Value) / previous.Value, 4, MidpointRounding.AwayFromZero)
            : null;

        return new OperationsPeriodComparison(previous, pct, prevFrom, prevTo, unfinished);
    }

    private static (DateOnly TuNgay, DateOnly DenNgay) PreviousPeriod(ReportPeriod period)
    {
        var isFullCalendarMonths = period.TuNgay.Day == 1
            && period.DenNgay.Day == DateTime.DaysInMonth(period.DenNgay.Year, period.DenNgay.Month);
        if (period.Nhom == "thang" && isFullCalendarMonths)
        {
            var months = (period.DenNgay.Year - period.TuNgay.Year) * 12 + (period.DenNgay.Month - period.TuNgay.Month) + 1;
            return (period.TuNgay.AddMonths(-months), period.TuNgay.AddDays(-1));
        }

        var days = period.DenNgay.DayNumber - period.TuNgay.DayNumber + 1;
        return (period.TuNgay.AddDays(-days), period.TuNgay.AddDays(-1));
    }

    private static int IsoDayOfWeek(DayOfWeek dayOfWeek) =>
        dayOfWeek == DayOfWeek.Sunday ? 7 : (int)dayOfWeek;

    private sealed record SlotRow(DateOnly Ngay, int TongSlot, int SlotDaDat, int TranPhut, int PhutDaGiu);
    private sealed record PetRow(bool HasHotel, bool HasSpa);
    private sealed record BookingRow(DateOnly Ngay, int CaId, BookingState TrangThai, CancellationType? LoaiHuy, IReadOnlyList<PetRow> Pets);
    private sealed record NewBookingRow(DateOnly LocalDate, bool IsPublic);
    private sealed record PeriodSummary(
        OperationsNewBookings BookingMoi,
        int SoBooking,
        OperationsStatusBreakdown TheoTrangThai,
        OperationsCancellationBreakdown HuyTheoLoai,
        decimal? TyLeNoShow,
        decimal? TyLeHuy,
        OperationsSlotFill LapDaySlot,
        OperationsPetBreakdown SoPet);
}

public sealed record OperationsReportResult(
    int StatusCode,
    OperationsReport? Data = null,
    string Message = "",
    string? ErrorCode = null,
    List<ApiErrorItem>? Errors = null);
