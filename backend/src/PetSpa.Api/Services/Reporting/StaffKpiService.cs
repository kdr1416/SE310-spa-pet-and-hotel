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

            var (period, errorCode, error) = ReportPeriod.Parse(query.TuNgay, query.DenNgay);
            if (period is null)
                return new(400, Message: "Khoảng ngày báo cáo không hợp lệ.", ErrorCode: errorCode, Errors: [error!]);

            var report = await ComputeAsync(period.TuNgay, period.DenNgay, ct);
            return new(200, report, "Lấy KPI nhân viên thành công.");
        }
        catch (Exception ex) when (ex is TimeoutException or NpgsqlException { IsTransient: true })
        {
            return new(503, Message: "Báo cáo tạm thời không khả dụng.", ErrorCode: "TEMPORARY_FAILURE");
        }
    }

    public async Task<StaffKpiReport> ComputeAsync(DateOnly tuNgay, DateOnly denNgay, CancellationToken ct = default)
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

        var completedByEmployee = completed.Where(pet =>
        {
            var localDay = CareOperation.HcmDate(pet.ReadyAt);
            return localDay >= tuNgay && localDay <= denNgay;
        }).ToLookup(pet => pet.EmployeeId);

        var items = employees.Select(employee =>
        {
            var pets = completedByEmployee[employee.Id];
            var completedCount = pets.Count();
            var servicePetCount = pets.Count(pet => pet.ServiceMinutes > 0);
            var onTimeCount = pets.Count(pet => pet.ServiceMinutes > 0 && pet.ReadyAt <= pet.MocCuoiCa);
            return new StaffKpiItem(
                employee.Id,
                employee.TenNhanVien,
                employee.ApprovedShifts,
                completedCount,
                pets.Sum(pet => pet.ServiceMinutes),
                employee.ApprovedShifts > 0
                    ? Math.Round((decimal)completedCount / employee.ApprovedShifts, 2, MidpointRounding.AwayFromZero)
                    : null,
                servicePetCount > 0 ? (decimal)onTimeCount / servicePetCount : null);
        }).ToArray();

        return new StaffKpiReport(items);
    }
}

public sealed record StaffKpiResult(
    int StatusCode,
    StaffKpiReport? Data = null,
    string Message = "",
    string? ErrorCode = null,
    List<ApiErrorItem>? Errors = null);
