using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using PetSpa.Api.Data;
using PetSpa.Api.Services.Care;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Overview;
using PetSpa.Core.Entities.Billing;
using PetSpa.Core.Enums;

namespace PetSpa.Api.Services.Overview;

public sealed class OverviewService(PetSpaDbContext db, CareOperation care, TimeProvider clock)
{
    private const int MaxRangeDays = 90;

    public async Task<OverviewResult> GetAsync(int actorId, string? tuNgay, string? denNgay, CancellationToken ct)
    {
        try
        {
            var actor = await care.FindEmployeeWithGrantAsync(actorId, "BOOKING_APPROVE", ct);
            if (actor is null)
                return new(403, Message: "Bạn không có quyền xem tổng quan.", ErrorCode: "FORBIDDEN");

            var today = CareOperation.HcmDate(clock.GetUtcNow());
            var period = ParsePeriod(tuNgay, denNgay, today);
            if (period.Error is not null)
                return period.Error;

            var pendingBookings = await db.DonDatLichSet.AsNoTracking()
                .CountAsync(booking => booking.TrangThai == BookingState.PENDING, ct);

            var petCounts = await BuildPetCountsQuery(db).SingleOrDefaultAsync(ct)
                ?? new PetPresenceCounts(0, 0);

            decimal? revenue = null;
            if (actor.VaiTro == Role.ADMIN)
            {
                revenue = period.IsEntirelyFuture
                    ? 0m
                    : await BuildPaidInvoicesQuery(db, period.UtcFrom, period.UtcToExclusive)
                        .SumAsync(invoice => (decimal?)invoice.TongTien, ct) ?? 0m;
            }

            return new(200, new OverviewDto(today, pendingBookings, petCounts.InShop, petCounts.Ready, revenue), "Thành công");
        }
        catch (Exception ex) when (ex is TimeoutException or NpgsqlException { IsTransient: true })
        {
            return new(503, Message: "Tổng quan tạm thời không khả dụng.", ErrorCode: "TEMPORARY_FAILURE");
        }
    }

    private static IQueryable<PetPresenceCounts> BuildPetCountsQuery(PetSpaDbContext db) =>
        db.ChiTietDonSet.AsNoTracking()
            .Where(pet => pet.CheckInAt != null && pet.BanGiaoAt == null && pet.TraLaiAt == null)
            .GroupBy(_ => 1)
            .Select(group => new PetPresenceCounts(
                group.Count(),
                group.Count(pet => pet.TrangThaiChamSoc == PetCareState.READY)));

    private static IQueryable<HoaDon> BuildPaidInvoicesQuery(
        PetSpaDbContext db, DateTimeOffset utcFrom, DateTimeOffset utcToExclusive) =>
        db.HoaDonSet.AsNoTracking()
            .Where(invoice =>
                invoice.TrangThai == InvoiceState.PAID &&
                invoice.PaidAt != null &&
                invoice.PaidAt >= utcFrom &&
                invoice.PaidAt < utcToExclusive);

    private static (DateTimeOffset UtcFrom, DateTimeOffset UtcToExclusive, bool IsEntirelyFuture, OverviewResult? Error) ParsePeriod(
        string? tuNgay, string? denNgay, DateOnly today)
    {
        DateOnly from;
        DateOnly to;

        if (tuNgay is null && denNgay is null)
        {
            from = today;
            to = today;
        }
        else
        {
            var errors = new List<ApiErrorItem>();
            if (!DateOnly.TryParseExact(tuNgay, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out from))
                errors.Add(new ApiErrorItem { Field = "tuNgay", Message = "Ngày bắt đầu phải có định dạng yyyy-MM-dd." });
            if (!DateOnly.TryParseExact(denNgay, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out to))
                errors.Add(new ApiErrorItem { Field = "denNgay", Message = "Ngày kết thúc phải có định dạng yyyy-MM-dd." });

            if (errors.Count > 0)
                return (default, default, false, new OverviewResult(
                    400, Message: "Dữ liệu không hợp lệ.", ErrorCode: "VALIDATION_FAILED", Errors: errors));

            if (to < from)
                return (default, default, false, InvalidDateRange("denNgay", "Ngày kết thúc không được trước ngày bắt đầu."));

            if (to.DayNumber - from.DayNumber + 1 > MaxRangeDays)
                return (default, default, false, InvalidDateRange("denNgay", $"Khoảng ngày tối đa {MaxRangeDays} ngày."));
        }

        if (!TryClinicMidnightToUtc(from, out var utcFrom))
            return (default, default, false, InvalidDateRange("tuNgay", "Ngày bắt đầu nằm ngoài phạm vi thời gian hỗ trợ."));

        if (to == DateOnly.MaxValue || !TryClinicMidnightToUtc(to.AddDays(1), out var utcToExclusive))
            return (default, default, false, InvalidDateRange("denNgay", "Ngày kết thúc nằm ngoài phạm vi thời gian hỗ trợ."));

        return (utcFrom, utcToExclusive, from > today, null);
    }

    private static OverviewResult InvalidDateRange(string field, string message) =>
        new(400, Message: "Khoảng ngày không hợp lệ.", ErrorCode: "INVALID_DATE_RANGE",
            Errors: [new ApiErrorItem { Field = field, Message = message }]);

    private static bool TryClinicMidnightToUtc(DateOnly date, out DateTimeOffset utc)
    {
        var localMidnight = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        var offset = CareOperation.ClinicTimeZone.GetUtcOffset(localMidnight);
        var utcTicks = localMidnight.Ticks - offset.Ticks;
        if (utcTicks < DateTimeOffset.MinValue.Ticks || utcTicks > DateTimeOffset.MaxValue.Ticks)
        {
            utc = default;
            return false;
        }

        utc = new DateTimeOffset(utcTicks, TimeSpan.Zero);
        return true;
    }

    private sealed record PetPresenceCounts(int InShop, int Ready);
}

public sealed record OverviewResult(
    int StatusCode,
    OverviewDto? Data = null,
    string Message = "",
    string? ErrorCode = null,
    List<ApiErrorItem>? Errors = null);
