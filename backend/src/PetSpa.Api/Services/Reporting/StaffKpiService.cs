using Microsoft.EntityFrameworkCore;
using Npgsql;
using PetSpa.Api.Data;
using PetSpa.Api.Services.Care;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Reporting;
using PetSpa.Core.Enums;

namespace PetSpa.Api.Services.Reporting;

public sealed class StaffKpiService(PetSpaDbContext db, CareOperation care)
{
    public async Task<StaffKpiResult> GetAsync(int actorId, ReportPeriodQuery query, CancellationToken ct)
    {
        try
        {
            if (await care.FindEmployeeWithGrantAsync(actorId, "REPORT_READ", ct) is null)
                return new(403, Message: "Bạn không có quyền xem báo cáo.", ErrorCode: "FORBIDDEN");

            var (period, errorCode, error) = ReportPeriod.Parse(query.TuNgay, query.DenNgay, query.Nhom);
            if (period is null)
                return new(400, Message: "Khoảng ngày báo cáo không hợp lệ.", ErrorCode: errorCode, Errors: [error!]);

            var report = await ComputeAsync(period.TuNgay, period.DenNgay, query.Nhom is null ? null : period, ct);
            return new(200, report, "Lấy KPI nhân viên thành công.");
        }
        catch (Exception ex) when (ex is TimeoutException or NpgsqlException { IsTransient: true })
        {
            return new(503, Message: "Báo cáo tạm thời không khả dụng.", ErrorCode: "TEMPORARY_FAILURE");
        }
    }

    public Task<StaffKpiReport> ComputeAsync(DateOnly tuNgay, DateOnly denNgay, CancellationToken ct = default) =>
        ComputeAsync(tuNgay, denNgay, null, ct);

    private async Task<StaffKpiReport> ComputeAsync(
        DateOnly tuNgay, DateOnly denNgay, ReportPeriod? grouping, CancellationToken ct)
    {
        var employees = await db.NhanVienSet.AsNoTracking()
            .Where(employee => employee.IsActive)
            .OrderBy(employee => employee.Id)
            .Select(employee => new
            {
                employee.Id,
                employee.TenNhanVien,
                ApprovedShifts = employee.DangKyCaNhanVienItems.Count(shift =>
                    shift.TrangThai == ShiftRegistrationState.APPROVED && shift.Ngay >= tuNgay && shift.Ngay <= denNgay)
            })
            .ToListAsync(ct);

        // Filter a padded UTC range in SQL, then check the exact Vietnamese date in memory.
        var queryFrom = DateOnly.FromDayNumber(Math.Max(0, tuNgay.DayNumber - 1));
        var queryTo = DateOnly.FromDayNumber(Math.Min(DateOnly.MaxValue.DayNumber, denNgay.DayNumber + 1));
        var utcFrom = new DateTimeOffset(queryFrom.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var utcTo = new DateTimeOffset(queryTo.ToDateTime(TimeOnly.MaxValue), TimeSpan.Zero);
        var completed = await db.ChiTietDonSet.AsNoTracking()
            .Where(pet => pet.NhanVienId.HasValue && pet.NhanVien!.IsActive &&
                pet.ReadyAt >= utcFrom && pet.ReadyAt <= utcTo)
            .Select(pet => new
            {
                EmployeeId = pet.NhanVienId!.Value,
                ReadyAt = pet.ReadyAt!.Value,
                pet.DonDatLich.MocCuoiCa,
                ServiceMinutes = pet.DichVuTrongDonChiTietDonItems
                    .Where(service => service.TrangThai != OrderServiceState.HUY)
                    .Sum(service => service.ThoiLuongSnapshot)
            })
            .ToListAsync(ct);

        var completedByEmployee = completed
            .Select(pet => new { Pet = pet, Day = CareOperation.HcmDate(pet.ReadyAt) })
            .Where(row => row.Day >= tuNgay && row.Day <= denNgay)
            .ToLookup(row => row.Pet.EmployeeId);

        var shiftsByEmployee = grouping is null ? null : (await db.DangKyCaSet.AsNoTracking()
            .Where(shift => shift.NhanVien.IsActive && shift.TrangThai == ShiftRegistrationState.APPROVED &&
                shift.Ngay >= tuNgay && shift.Ngay <= denNgay)
            .Select(shift => new { shift.NhanVienId, shift.Ngay })
            .ToListAsync(ct)).ToLookup(shift => shift.NhanVienId, shift => shift.Ngay);
        var buckets = grouping?.Buckets().ToArray();
        var ratings = grouping is null ? null : await LoadRatingAveragesAsync(tuNgay, denNgay, utcFrom, utcTo, ct);

        var items = employees.Select(employee =>
        {
            var pets = completedByEmployee[employee.Id];
            var completedCount = pets.Count();
            var servicePetCount = pets.Count(row => row.Pet.ServiceMinutes > 0);
            var onTimeCount = pets.Count(row => row.Pet.ServiceMinutes > 0 && row.Pet.ReadyAt <= row.Pet.MocCuoiCa);
            var minutes = pets.Sum(row => row.Pet.ServiceMinutes);
            var shifts = shiftsByEmployee?[employee.Id];
            var shiftCount = shifts?.Count() ?? employee.ApprovedShifts;
            var petsPerShift = PetsPerShift(completedCount, shiftCount);
            var onTimeRate = servicePetCount > 0 ? (decimal?)onTimeCount / servicePetCount : null;

            if (buckets is null || shifts is null)
                return new StaffKpiItem(employee.Id, employee.TenNhanVien, shiftCount, completedCount,
                    minutes, petsPerShift, onTimeRate);

            var series = buckets.Select(bucket =>
            {
                var (from, to) = bucket;
                var periodPets = pets.Where(row => row.Day >= from && row.Day <= to).ToArray();
                var periodShifts = shifts.Count(day => day >= from && day <= to);
                return new StaffKpiBucket(from, to, periodShifts, periodPets.Length,
                    periodPets.Sum(row => row.Pet.ServiceMinutes), PetsPerShift(periodPets.Length, periodShifts));
            }).ToArray();
            return new StaffKpiGroupedItem(employee.Id, employee.TenNhanVien, shiftCount, completedCount,
                minutes, petsPerShift, onTimeRate, series, ratings!.TryGetValue(employee.Id, out var rating) ? rating : null);
        }).ToArray();

        return new StaffKpiReport(items);
    }

    // A review counts once for each active employee who currently handles a non-cancelled pet of its booking
    // (only the reviewed pet's employee when the review targets a pet or service); date = created-at day in Vietnam.
    private async Task<Dictionary<int, decimal>> LoadRatingAveragesAsync(
        DateOnly tuNgay, DateOnly denNgay, DateTimeOffset utcFrom, DateTimeOffset utcTo, CancellationToken ct)
    {
        var reviews = (await db.DanhGiaSet.AsNoTracking()
            .Where(review => review.CreatedAt >= utcFrom && review.CreatedAt <= utcTo)
            .Select(review => new
            {
                review.Id, review.SoSao, review.CreatedAt, review.DonDatLichId,
                PetId = review.ChiTietDonId ?? (int?)review.DichVuTrongDon!.ChiTietDonId
            })
            .ToListAsync(ct))
            .Where(review => CareOperation.HcmDate(review.CreatedAt) >= tuNgay && CareOperation.HcmDate(review.CreatedAt) <= denNgay)
            .ToArray();
        if (reviews.Length == 0) return [];

        var bookingIds = reviews.Select(review => review.DonDatLichId).Distinct().ToArray();
        var petsByBooking = (await db.ChiTietDonSet.AsNoTracking()
            .Where(pet => bookingIds.Contains(pet.DonDatLichId) && pet.TrangThaiChamSoc != PetCareState.CANCELLED &&
                pet.NhanVienId.HasValue && pet.NhanVien!.IsActive)
            .Select(pet => new { pet.Id, pet.DonDatLichId, EmployeeId = pet.NhanVienId!.Value })
            .ToListAsync(ct))
            .ToLookup(pet => pet.DonDatLichId);

        return reviews
            .SelectMany(review => petsByBooking[review.DonDatLichId]
                .Where(pet => review.PetId is null || pet.Id == review.PetId)
                .Select(pet => pet.EmployeeId).Distinct()
                .Select(employeeId => (employeeId, review.SoSao)))
            .GroupBy(row => row.employeeId)
            .ToDictionary(group => group.Key,
                group => Math.Round(group.Average(row => (decimal)row.SoSao), 2, MidpointRounding.AwayFromZero));
    }

    private static decimal? PetsPerShift(int pets, int shifts) =>
        shifts > 0 ? Math.Round((decimal)pets / shifts, 2, MidpointRounding.AwayFromZero) : null;
}

public sealed record StaffKpiResult(
    int StatusCode,
    StaffKpiReport? Data = null,
    string Message = "",
    string? ErrorCode = null,
    List<ApiErrorItem>? Errors = null);
