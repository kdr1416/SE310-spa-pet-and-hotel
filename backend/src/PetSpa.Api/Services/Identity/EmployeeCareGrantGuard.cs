using Microsoft.EntityFrameworkCore;
using PetSpa.Api.Data;
using PetSpa.Api.Services.Care;
using PetSpa.Api.Services.Scheduling;
using PetSpa.Core.DTOs.Identity;
using PetSpa.Core.Enums;

namespace PetSpa.Api.Services.Identity;

internal sealed class EmployeePermissionResourceChangedException : Exception;

internal sealed class EmployeeCareGrantGuard(PetSpaDbContext db, TimeProvider clock)
{
    private sealed record Registration(int Id, DateOnly Day, int ShiftId, TimeOnly Start, TimeOnly End);

    internal async Task<EmployeeResult<Employee>?> CheckRemovalAsync(int employeeId, DateTimeOffset now, CancellationToken ct)
    {
        await EmployeeScheduleLock.AcquireAsync(db, employeeId, ct);
        now = clock.GetUtcNow();
        var registrations = await RegistrationsAsync(employeeId, now, ct);
        var shiftIds = registrations.Select(r => r.ShiftId).Distinct().Order().ToArray();
        if (shiftIds.Length > 0)
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT id FROM ca_lam_viec WHERE id = ANY({shiftIds}) ORDER BY id FOR UPDATE", ct);
        // A shift/registration may have changed while the parent row locks were awaited.
        var afterShiftLock = await RegistrationsAsync(employeeId, clock.GetUtcNow(), ct);
        if (!registrations.SequenceEqual(afterShiftLock)) throw new EmployeePermissionResourceChangedException();
        // Lock only the slots of the exact (day, shift) pairs the employee is registered for: the
        // cross product of the two sets would also lock unrelated bookings on other days/shifts.
        var pairs = registrations.Select(r => (r.Day, r.ShiftId)).Distinct().ToHashSet();
        var slotIds = await SlotIdsAsync(pairs, ct);
        if (slotIds.Length > 0)
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT id FROM khung_gio_dat_lich WHERE id = ANY({slotIds}) ORDER BY id FOR UPDATE", ct);
        var today = CareOperation.HcmDate(clock.GetUtcNow());
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT id FROM dang_ky_ca WHERE nhan_vien_id = {employeeId} AND ngay >= {today} ORDER BY id FOR UPDATE", ct);
        var currentRegistrations = await RegistrationsAsync(employeeId, clock.GetUtcNow(), ct);
        var currentSlotIds = await SlotIdsAsync(pairs, ct);
        if (!registrations.SequenceEqual(currentRegistrations) || !slotIds.SequenceEqual(currentSlotIds))
            throw new EmployeePermissionResourceChangedException();

        if (await db.ChiTietDonSet.AsNoTracking().AnyAsync(p => p.NhanVienId == employeeId &&
            p.TrangThaiChamSoc != PetCareState.DONE && p.TrangThaiChamSoc != PetCareState.CANCELLED, ct))
            return new(409, ErrorCode: "INVALID_TRANSITION", Message: "Nhân viên còn thú cưng đang phụ trách. Đổi assignment trước khi thu hồi CARE_UPDATE.");

        // Without slots nothing is committed, so there is no capacity to protect and no need to count staff.
        if (slotIds.Length == 0) return null;
        var slots = await db.KhungGioDatLichSet.AsNoTracking().Where(s => slotIds.Contains(s.Id)).ToListAsync(ct);
        var remainingByPair = await RemainingEligibleAsync(employeeId, slots.Select(s => (s.Ngay, s.CaLamViecId)).ToHashSet(), ct);
        foreach (var registration in registrations)
        {
            remainingByPair.TryGetValue((registration.Day, registration.ShiftId), out var remaining);
            foreach (var slot in slots.Where(s => s.Ngay == registration.Day && s.CaLamViecId == registration.ShiftId))
            {
                var minutes = (long)(registration.End - registration.Start).TotalMinutes;
                if ((slot.SlotDaDat > 0 && remaining == 0) || Math.Min((long)slot.TranPhut, remaining * minutes) < slot.PhutDaGiu)
                    return new(409, ErrorCode: "CAPACITY_EXCEEDED", Message: "Thu hồi CARE_UPDATE làm công suất thấp hơn booking đã cam kết. Bổ sung nhân sự trước khi thu hồi.");
            }
        }
        return null;
    }
    private Task<List<Registration>> RegistrationsAsync(int employeeId, DateTimeOffset now, CancellationToken ct)
    {
        var local = TimeZoneInfo.ConvertTime(now, CareOperation.ClinicTimeZone);
        var today = DateOnly.FromDateTime(local.DateTime); var time = TimeOnly.FromDateTime(local.DateTime);
        return db.DangKyCaSet.AsNoTracking().Where(r => r.NhanVienId == employeeId && r.TrangThai == ShiftRegistrationState.APPROVED &&
            (r.Ngay > today || (r.Ngay == today && r.CaLamViec.GioKetThuc > time)))
            .OrderBy(r => r.Id).Select(r => new Registration(r.Id, r.Ngay, r.CaLamViecId, r.CaLamViec.GioBatDau, r.CaLamViec.GioKetThuc)).ToListAsync(ct);
    }
    // The SQL prefilter (days x shifts) may read a few extra rows; the in-memory pair filter makes the result exact.
    private async Task<int[]> SlotIdsAsync(HashSet<(DateOnly Day, int ShiftId)> pairs, CancellationToken ct)
    {
        var (days, shifts) = Axes(pairs);
        var rows = await db.KhungGioDatLichSet.AsNoTracking().Where(s => shifts.Contains(s.CaLamViecId) && days.Contains(s.Ngay))
            .OrderBy(s => s.Id).Select(s => new { s.Id, s.Ngay, s.CaLamViecId }).ToListAsync(ct);
        return rows.Where(s => pairs.Contains((s.Ngay, s.CaLamViecId))).Select(s => s.Id).ToArray();
    }
    // One query for every pair: distinct other active employees with an APPROVED registration and CARE_UPDATE, per (day, shift).
    private async Task<Dictionary<(DateOnly Day, int ShiftId), int>> RemainingEligibleAsync(int employeeId, HashSet<(DateOnly Day, int ShiftId)> pairs, CancellationToken ct)
    {
        var (days, shifts) = Axes(pairs);
        var rows = await db.DangKyCaSet.AsNoTracking().Where(r => days.Contains(r.Ngay) && shifts.Contains(r.CaLamViecId) &&
            r.NhanVienId != employeeId && r.TrangThai == ShiftRegistrationState.APPROVED && r.NhanVien.IsActive &&
            r.NhanVien.NhanVienQuyenNhanVienItems.Any(g => g.MaQuyen == "CARE_UPDATE"))
            .Select(r => new { r.Ngay, r.CaLamViecId, r.NhanVienId }).Distinct().ToListAsync(ct);
        return rows.Where(r => pairs.Contains((r.Ngay, r.CaLamViecId))).GroupBy(r => (r.Ngay, r.CaLamViecId)).ToDictionary(g => g.Key, g => g.Count());
    }
    private static (DateOnly[] Days, int[] Shifts) Axes(HashSet<(DateOnly Day, int ShiftId)> pairs) =>
        (pairs.Select(p => p.Day).Distinct().ToArray(), pairs.Select(p => p.ShiftId).Distinct().ToArray());
}
