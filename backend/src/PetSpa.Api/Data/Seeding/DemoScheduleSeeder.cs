using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using PetSpa.Api.Services;
using PetSpa.Api.Services.Scheduling;
using PetSpa.Core.Entities.Scheduling;
using PetSpa.Core.Enums;

namespace PetSpa.Api.Data.Seeding;

internal sealed class DemoScheduleSeeder(PetSpaDbContext db)
{
    private sealed record Plan(DateOnly Day, CaLamViec Shift, KhungGioDatLich? Slot,
        bool AddRegistration, string? Blocked);

    internal async Task<int> PrepareAsync(DateOnly start, int days, bool apply, DateTimeOffset local,
        TextWriter output, CancellationToken ct)
    {
        var dates = Enumerable.Range(0, days).Select(start.AddDays).ToArray();
        var now = local.ToUniversalTime();
        output.WriteLine($"{(apply ? "APPLY" : "PREVIEW")} {start:yyyy-MM-dd} .. {dates[^1]:yyyy-MM-dd} (Asia/Ho_Chi_Minh)");
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (apply)
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(2026110302)", ct); // DbInitializer
        else
            await db.Database.ExecuteSqlRawAsync("SET TRANSACTION READ ONLY", ct);

        var staffId = await db.NhanVienSet.Where(x => x.TenDangNhap == "staff2").Select(x => x.Id).SingleOrDefaultAsync(ct);
        if (apply && staffId != 0) await EmployeeScheduleLock.AcquireAsync(db, staffId, ct);
        var actors = await db.NhanVienSet.AsNoTracking().Where(x => x.IsActive &&
            (x.TenDangNhap == "admin" || x.TenDangNhap == "staff1" || x.TenDangNhap == "staff2"))
            .Select(x => new { x.Id, x.TenDangNhap, x.VaiTro,
                Grants = x.NhanVienQuyenNhanVienItems.Select(g => g.MaQuyen).ToList() })
            .ToDictionaryAsync(x => x.TenDangNhap, ct);
        foreach (var (name, role, permission) in new[]
        {
            ("admin", Role.ADMIN, "SCHEDULE_APPROVE"), ("staff1", Role.STAFF, "BOOKING_CREATE"),
            ("staff2", Role.STAFF, "CARE_UPDATE"), ("staff2", Role.STAFF, "SCHEDULE_REGISTER")
        })
        {
            if (!actors.TryGetValue(name, out var actor) || actor.VaiTro != role || !actor.Grants.Contains(permission))
            {
                output.WriteLine($"BLOCKED {name}: cần tài khoản {role} active và quyền {permission}.");
                return 2;
            }
        }

        if (actors["staff2"].Id != staffId) return 2;

        var services = await db.DichVuSet.Where(x => x.IsActive && x.TenDichVu == "Tắm sấy vệ sinh"
            && x.LoaiDichVu == "SPA" && x.ThoiLuongPhut == 60).Select(x => x.Id).ToArrayAsync(ct);
        if (services.Length != 1 || await db.BangGiaSizeSet.Where(p => p.DichVuId == services[0])
            .Select(p => p.SizeId).Distinct().CountAsync(ct) != 4)
        {
            output.WriteLine("BLOCKED: cần Tắm sấy vệ sinh (Spa 60 phút) và giá đủ 4 size.");
            return 2;
        }

        var shiftQuery = db.CaLamViecSet.Where(x => x.TenCa == "Ca Sáng" || x.TenCa == "Ca Chiều").OrderBy(x => x.Id);
        var shiftIds = await shiftQuery.Select(x => x.Id).ToArrayAsync(ct);
        if (apply) await LockScheduleAsync(dates, shiftIds, ct);
        var shifts = await shiftQuery.ToArrayAsync(ct);
        if (!shiftIds.SequenceEqual(shifts.Select(s => s.Id)) || shifts.Length != 2 ||
            shifts.Select(s => s.TenCa).Distinct().Count() != 2)
        {
            output.WriteLine("BLOCKED: kiểm tra bootstrap Ca Sáng và Ca Chiều.");
            return 2;
        }

        var slots = await db.KhungGioDatLichSet.Include(s => s.CaLamViec).Where(s => dates.Contains(s.Ngay))
            .ToDictionaryAsync(s => (s.Ngay, s.CaLamViecId), ct);
        var holidays = await db.NgayNghiSet.Where(h => dates.Contains(h.Ngay)).Select(h => h.Ngay).ToListAsync(ct);
        var registrations = await db.DangKyCaSet.AsNoTracking().Include(r => r.CaLamViec)
            .Where(r => r.NhanVienId == staffId && dates.Contains(r.Ngay)).ToListAsync(ct);
        var end = dates[^1];
        var windows = await db.DotDangKyCaSet.Where(w => w.TuNgay <= end && w.DenNgay >= start).ToListAsync(ct);
        var plans = new List<Plan>();
        foreach (var day in dates)
        foreach (var shift in shifts)
        {
            slots.TryGetValue((day, shift.Id), out var slot);
            var current = registrations.SingleOrDefault(r => r.Ngay == day && r.CaLamViecId == shift.Id);
            string? blocked = null;
            if (day == DateOnly.FromDateTime(local.DateTime) && shift.GioKetThuc <= TimeOnly.FromDateTime(local.DateTime))
                blocked = "ENDED";
            else if (holidays.Contains(day)) blocked = "HOLIDAY";
            else if (!shift.IsActive || slot?.MoNhanKhach == false) blocked = "CLOSED";
            else if (current is { TrangThai: not ShiftRegistrationState.APPROVED }) blocked = current.TrangThai.ToString();
            else if (registrations.Any(r => r.Ngay == day && r.CaLamViecId != shift.Id &&
                         r.TrangThai is ShiftRegistrationState.PENDING or ShiftRegistrationState.APPROVED &&
                         Overlap(r.CaLamViec, shift)) ||
                     plans.Any(p => p.Day == day && p.Blocked == null && Overlap(p.Shift, shift)))
                blocked = "OVERLAP";
            else if (current is null && windows.Count(w => w.TuNgay <= day && w.DenNgay >= day) > 1)
                blocked = "AMBIGUOUS_WINDOW";
            plans.Add(new Plan(day, shift, slot, current is null, blocked));
        }

        var eligible = plans.Where(p => p.Blocked == null).ToArray();
        if (apply)
        {
            foreach (var plan in eligible)
            {
                if (plan.Slot == null)
                {
                    var slot = new KhungGioDatLich { Ngay = plan.Day, CaLamViecId = plan.Shift.Id,
                        MoNhanKhach = true, TongSlot = plan.Shift.SucChuaPet, TranPhut = plan.Shift.TranPhut };
                    db.KhungGioDatLichSet.Add(slot);
                    slots.Add((plan.Day, plan.Shift.Id), slot);
                }
                if (!plan.AddRegistration) continue;
                var window = windows.SingleOrDefault(w => w.TuNgay <= plan.Day && w.DenNgay >= plan.Day);
                if (window == null)
                {
                    window = new DotDangKyCa { TuNgay = plan.Day, DenNgay = plan.Day, MoAt = now.AddDays(-1),
                        DongAt = now.AddMinutes(-1), TaoBoiId = actors["admin"].Id };
                    windows.Add(window);
                }
                db.DangKyCaSet.Add(new DangKyCa { Ngay = plan.Day, CaLamViecId = plan.Shift.Id,
                    Dot = window, NhanVienId = staffId, TrangThai = ShiftRegistrationState.APPROVED,
                    DuyetAt = now, DuyetBoiId = actors["admin"].Id });
            }
            await db.SaveChangesAsync(ct);
        }

        var demands = eligible.Where(p => apply || p.Slot != null).Select(p =>
            new SpaSlotDemand(slots[(p.Day, p.Shift.Id)], 1, 60)).ToArray();
        var capacity = await new SpaCapacityCalculator(db).CheckAsync(demands, ct, now);
        await transaction.CommitAsync(ct);

        var blockedCount = 0;
        foreach (var plan in plans)
        {
            var label = $"{plan.Day:yyyy-MM-dd} {plan.Shift.TenCa}";
            if (plan.Blocked != null)
            {
                output.WriteLine($"{label} {plan.Blocked}");
                if (plan.Blocked != "ENDED") blockedCount++;
                continue;
            }
            var changes = (plan.Slot == null ? " +slot" : "") + (plan.AddRegistration ? " +registration" : "");
            if (!apply && changes.Length > 0)
            {
                output.WriteLine($"{label} PLAN{changes}");
                continue;
            }
            var id = slots[(plan.Day, plan.Shift.Id)].Id;
            var result = capacity[id];
            if (result.CapacityError != null) blockedCount++;
            output.WriteLine($"{label}{changes} id={id} seats={result.SeatsLeft} minutes={result.MinutesLeft} " +
                (result.CapacityError ?? "READY"));
        }
        output.WriteLine($"slots={eligible.Count(p => p.Slot == null)} registrations={eligible.Count(p => p.AddRegistration)} blocked={blockedCount}");
        return blockedCount == 0 && eligible.Length > 0 ? 0 : 2;
    }

    private static bool Overlap(CaLamViec a, CaLamViec b) =>
        a.GioBatDau < b.GioKetThuc && b.GioBatDau < a.GioKetThuc;

    private async Task LockScheduleAsync(DateOnly[] days, int[] shiftIds, CancellationToken ct)
    {
        // Match CapacityAdminService's holiday and slot keys before reading missing rows.
        static long Key(string value) => BinaryPrimitives.ReadInt64BigEndian(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
        var keys = days.SelectMany(day => shiftIds.Select(id => Key($"capacity-admin:slot:{day:yyyy-MM-dd}:{id}"))
            .Prepend(Key($"capacity-admin:holiday:{day:yyyy-MM-dd}"))).ToArray();
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(k) FROM unnest({keys}) AS locks(k)", ct);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT id FROM ca_lam_viec WHERE id = ANY({shiftIds}) ORDER BY id FOR UPDATE", ct);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT id FROM khung_gio_dat_lich WHERE ngay = ANY({days}) AND ca_lam_viec_id = ANY({shiftIds}) ORDER BY id FOR UPDATE", ct);
    }
}
