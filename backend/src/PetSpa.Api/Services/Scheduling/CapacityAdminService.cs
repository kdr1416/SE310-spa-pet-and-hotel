using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using PetSpa.Api.Data;
using PetSpa.Api.Services;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Billing;
using PetSpa.Core.DTOs.Scheduling;
using PetSpa.Core.Entities.Identity;
using PetSpa.Core.Entities.Scheduling;
using PetSpa.Core.Enums;

namespace PetSpa.Api.Services.Scheduling;

public sealed record CapacityMutationResult<T>(
    int StatusCode,
    T? Data = default,
    string Message = "",
    string? ErrorCode = null,
    List<ApiErrorItem>? Errors = null);

public sealed class CapacityAdminService(PetSpaDbContext db, TimeProvider clock, SpaCapacityCalculator capacity)
{
    private const string SystemConfigPermission = "SYSTEM_CONFIG";
    private const string AuditIndex = "ix_audit_log_actor_id_hanh_dong_request_id";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly TimeZoneInfo BusinessZone = FindBusinessZone();

    public async Task<CapacityMutationResult<CapacitySettingsDto>> GetSettingsAsync(
        int actorId, CancellationToken cancellationToken)
    {
        try
        {
            if (await FindActorAsync(actorId, cancellationToken) is null)
                return Forbidden<CapacitySettingsDto>();

            var shifts = await db.CaLamViecSet.AsNoTracking()
                .OrderBy(s => s.GioBatDau).ThenBy(s => s.Id)
                .Select(s => new ShiftDto(s.Id, s.TenCa, s.GioBatDau, s.GioKetThuc, s.SucChuaPet, s.TranPhut, s.IsActive))
                .ToListAsync(cancellationToken);

            var rooms = await db.LoaiPhongSet.AsNoTracking()
                .OrderBy(r => r.Id)
                .Select(r => new CatalogRoomTypeDto
                {
                    MaLoaiPhong = r.Id,
                    TenPhong = r.TenPhong,
                    GiaMoiDem = r.GiaMoiDem,
                    SoLuongPhong = r.SoLuongPhong,
                    DangHoatDong = r.IsActive
                })
                .ToListAsync(cancellationToken);

            var holidays = await db.NgayNghiSet.AsNoTracking()
                .OrderBy(h => h.Ngay)
                .Select(h => new HolidayDto(h.Ngay, true, h.LyDo))
                .ToListAsync(cancellationToken);

            var extRow = await db.CauHinhHeThongSet.AsNoTracking()
                .SingleOrDefaultAsync(c => c.Khoa == "EXTENSION_SETTINGS", cancellationToken);
            var extension = ParseExtensionSettings(extRow);

            return new(200, new CapacitySettingsDto(shifts, rooms, holidays, extension), "Lấy cấu hình công suất thành công.");
        }
        catch (Exception error) when (IsTransient(error))
        {
            return TemporaryFailure<CapacitySettingsDto>();
        }
    }

    // E34d (S3-C4a): existing slots in [tuNgay, denNgay] (1..31 days). null = key missing, "" = key empty.
    public async Task<CapacityMutationResult<IReadOnlyList<SlotDto>>> GetSlotsAsync(
        int actorId, string? tuNgay, string? denNgay, CancellationToken cancellationToken)
    {
        try
        {
            if (await FindActorAsync(actorId, cancellationToken) is null)
                return Forbidden<IReadOnlyList<SlotDto>>();

            if (!TryParseDay(tuNgay, out var from))
                return QueryError<IReadOnlyList<SlotDto>>("VALIDATION_FAILED", "tuNgay", "tuNgay phải có định dạng yyyy-MM-dd.");
            if (!TryParseDay(denNgay, out var to))
                return QueryError<IReadOnlyList<SlotDto>>("VALIDATION_FAILED", "denNgay", "denNgay phải có định dạng yyyy-MM-dd.");

            var days = to.DayNumber - from.DayNumber + 1;
            if (days < 1 || days > 31)
                return QueryError<IReadOnlyList<SlotDto>>("INVALID_DATE_RANGE", "denNgay",
                    "Khoảng ngày phải từ 1 đến 31 ngày và denNgay không được trước tuNgay.");

            var slots = await db.KhungGioDatLichSet.AsNoTracking()
                .Include(s => s.CaLamViec)
                .Where(s => s.Ngay >= from && s.Ngay <= to)
                .OrderBy(s => s.Ngay).ThenBy(s => s.CaLamViec.GioBatDau).ThenBy(s => s.CaLamViecId)
                .ToListAsync(cancellationToken);

            var capacities = await capacity.CheckAsync(slots.ConvertAll(s => new SpaSlotDemand(s, 0, 0)),
                cancellationToken, readAsOfNow: clock.GetUtcNow());
            var data = slots.ConvertAll(slot =>
            {
                var result = capacities[slot.Id];
                return MapSlot(slot) with { PhutConLai = result.IsClosed ? 0 : result.MinutesLeft };
            });
            return new(200, data, "Lấy danh sách khung giờ thành công.");
        }
        catch (Exception error) when (IsTransient(error))
        {
            return TemporaryFailure<IReadOnlyList<SlotDto>>();
        }
    }

    private static bool TryParseDay(string? value, out DateOnly day) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day);

    private static CapacityMutationResult<T> QueryError<T>(string errorCode, string field, string message) =>
        new(400, Message: message, ErrorCode: errorCode, Errors: [new ApiErrorItem { Field = field, Message = message }]);

    public Task<CapacityMutationResult<CatalogRoomTypeDto>> PatchRoomTypeAsync(
        int actorId, int id, RoomPatchRequest request, string traceId, CancellationToken cancellationToken)
    {
        var fingerprintPayload = new
        {
            id,
            tenPhong = request.TenPhong?.Trim(),
            giaMoiDem = NormalizeScale(request.GiaMoiDem),
            request.SoLuongPhong,
            request.DangHoatDong
        };

        return ExecuteMutationAsync<CatalogRoomTypeDto>(
            actorId, request.RequestId, "ROOM_TYPE_PATCH", "LoaiPhong", fingerprintPayload, traceId,
            async now =>
            {
                if (id <= 0)
                    return (InvalidId<CatalogRoomTypeDto>(), 0, null);

                if (db.Database.IsRelational())
                    await db.Database.ExecuteSqlInterpolatedAsync($"SELECT id FROM loai_phong WHERE id = {id} FOR UPDATE", cancellationToken);

                var room = await db.LoaiPhongSet.SingleOrDefaultAsync(r => r.Id == id, cancellationToken);
                if (room is null)
                    return (NotFound<CatalogRoomTypeDto>("Không tìm thấy loại phòng."), 0, null);

                var before = MapRoomType(room);

                if (request.SoLuongPhong is int nextQty && nextQty < room.SoLuongPhong)
                {
                    var maxHeld = await GetMaxHeldRoomsFromTodayAsync(id, now, cancellationToken);
                    if (nextQty < maxHeld)
                    {
                        return (new CapacityMutationResult<CatalogRoomTypeDto>(
                            409,
                            Message: $"Không thể giảm số lượng phòng xuống dưới mức đang giữ ({maxHeld} phòng).",
                            ErrorCode: "CAPACITY_EXCEEDED"), 0, null);
                    }
                }

                if (request.TenPhong is not null) room.TenPhong = request.TenPhong.Trim();
                if (request.GiaMoiDem is { } price) room.GiaMoiDem = price;
                if (request.SoLuongPhong is { } qty) room.SoLuongPhong = qty;
                if (request.DangHoatDong is { } active) room.IsActive = active;
                room.UpdatedAt = now;

                return (new CapacityMutationResult<CatalogRoomTypeDto>(200, MapRoomType(room), "Cập nhật loại phòng thành công."),
                    room.Id, before);
            },
            cancellationToken);
    }

    public Task<CapacityMutationResult<ShiftDto>> UpdateShiftAsync(
        int actorId, int id, ShiftWriteRequest request, string traceId, CancellationToken cancellationToken)
    {
        var fingerprintPayload = new
        {
            id,
            tenCa = request.TenCa.Trim(),
            request.GioBatDau,
            request.GioKetThuc,
            request.SucChuaPet,
            request.TranPhut,
            request.DangHoatDong
        };

        return ExecuteMutationAsync<ShiftDto>(
            actorId, request.RequestId, "SHIFT_WRITE", "CaLamViec", fingerprintPayload, traceId,
            async now =>
            {
                if (id <= 0)
                    return (InvalidId<ShiftDto>(), 0, null);

                if (db.Database.IsRelational())
                    await db.Database.ExecuteSqlInterpolatedAsync($"SELECT id FROM ca_lam_viec WHERE id = {id} FOR UPDATE", cancellationToken);

                var shift = await db.CaLamViecSet.SingleOrDefaultAsync(s => s.Id == id, cancellationToken);
                if (shift is null)
                    return (NotFound<ShiftDto>("Không tìm thấy ca làm việc."), 0, null);

                var before = MapShift(shift);
                var today = HcmToday(now);

                if (db.Database.IsRelational())
                {
                    // E04 locks khung_gio_dat_lich rows (ORDER BY id) and never touches ca_lam_viec, so taking
                    // ca_lam_viec first (as E34c does) cannot invert any lock order. Locking this shift's future
                    // slots BEFORE counting what is booked keeps a concurrent booking from slipping in between
                    // the check below and the write.
                    await db.Database.ExecuteSqlInterpolatedAsync(
                        $"SELECT id FROM khung_gio_dat_lich WHERE ca_lam_viec_id = {id} AND ngay >= {today} ORDER BY id FOR UPDATE",
                        cancellationToken);
                }

                var activeSlots = await db.KhungGioDatLichSet.AsNoTracking()
                    .Where(k => k.CaLamViecId == id && k.Ngay >= today)
                    .Select(k => new { k.SlotDaDat, k.PhutDaGiu })
                    .ToListAsync(cancellationToken);

                if (activeSlots.Any(k => k.SlotDaDat > request.SucChuaPet || k.PhutDaGiu > request.TranPhut))
                {
                    return (new CapacityMutationResult<ShiftDto>(
                        409,
                        Message: "Không thể giảm công suất ca xuống dưới mức đã đặt chỗ.",
                        ErrorCode: "CAPACITY_EXCEEDED"), 0, null);
                }

                var timeChanged = request.GioBatDau != shift.GioBatDau || request.GioKetThuc != shift.GioKetThuc;
                var deactivating = !request.DangHoatDong && shift.IsActive;
                if (timeChanged || deactivating)
                {
                    var hasActiveBookings = await db.DonDatLichSet.AsNoTracking()
                        .AnyAsync(b => (b.KhungGio.CaLamViecId == id && b.KhungGio.Ngay >= today
                                || b.CaTra != null && b.CaTra.CaLamViecId == id && b.CaTra.Ngay >= today)
                            && (b.TrangThai == BookingState.PENDING
                                || b.TrangThai == BookingState.CONFIRMED
                                || b.TrangThai == BookingState.IN_PROGRESS)
                            && !(b.TrangThai == BookingState.PENDING
                                && b.TienCocDonDatLich != null
                                && b.TienCocDonDatLich.TrangThaiYeuCau == DepositRequestState.CHO_THU
                                && b.TienCocDonDatLich.HetHanAt <= now),
                            cancellationToken);

                    if (activeSlots.Any(k => k.SlotDaDat > 0 || k.PhutDaGiu > 0) || hasActiveBookings)
                    {
                        return (new CapacityMutationResult<ShiftDto>(
                            409,
                            Message: "Không thể thay đổi khung giờ hoặc tắt ca đang có lịch đặt chỗ.",
                            ErrorCode: "CAPACITY_EXCEEDED"), 0, null);
                    }

                    var approvedRegistrations = await db.DangKyCaSet.AsNoTracking()
                        .Where(r => r.CaLamViecId == id && r.Ngay >= today && r.TrangThai == ShiftRegistrationState.APPROVED)
                        .Select(r => new { r.NhanVienId, r.Ngay })
                        .ToListAsync(cancellationToken);

                    if (deactivating && approvedRegistrations.Count > 0)
                    {
                        return (new CapacityMutationResult<ShiftDto>(
                            409,
                            Message: "Không thể tắt ca đã có phân công lịch làm việc đã duyệt.",
                            ErrorCode: "CAPACITY_EXCEEDED"), 0, null);
                    }

                    if (timeChanged && approvedRegistrations.Count > 0)
                    {
                        var employeeIds = approvedRegistrations.Select(r => r.NhanVienId).Distinct().ToList();
                        var dates = approvedRegistrations.Select(r => r.Ngay).Distinct().ToList();
                        var otherApproved = await db.DangKyCaSet.AsNoTracking()
                            .Where(r => r.CaLamViecId != id
                                && r.TrangThai == ShiftRegistrationState.APPROVED
                                && employeeIds.Contains(r.NhanVienId)
                                && dates.Contains(r.Ngay))
                            .Select(r => new { r.NhanVienId, r.Ngay, r.CaLamViec.GioBatDau, r.CaLamViec.GioKetThuc })
                            .ToListAsync(cancellationToken);

                        var conflicts = approvedRegistrations.Any(reg =>
                            otherApproved.Any(other =>
                                other.NhanVienId == reg.NhanVienId
                                && other.Ngay == reg.Ngay
                                && request.GioBatDau < other.GioKetThuc
                                && other.GioBatDau < request.GioKetThuc));

                        if (conflicts)
                        {
                            return (new CapacityMutationResult<ShiftDto>(
                                409,
                                Message: "Khung giờ ca mới chồng lấn với ca đã duyệt của nhân viên.",
                                ErrorCode: "CAPACITY_EXCEEDED"), 0, null);
                        }
                    }
                }

                shift.TenCa = request.TenCa.Trim();
                shift.GioBatDau = request.GioBatDau;
                shift.GioKetThuc = request.GioKetThuc;
                shift.SucChuaPet = request.SucChuaPet;
                shift.TranPhut = request.TranPhut;
                shift.IsActive = request.DangHoatDong;
                shift.UpdatedAt = now;

                return (new CapacityMutationResult<ShiftDto>(200, MapShift(shift), "Cập nhật ca làm việc thành công."),
                    shift.Id, before);
            },
            cancellationToken);
    }

    public Task<CapacityMutationResult<SlotDto>> UpsertSlotAsync(
        int actorId, string dateRaw, int shiftId, SlotWriteRequest request, string traceId, CancellationToken cancellationToken)
    {
        if (!DateOnly.TryParseExact(dateRaw, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return GuardedValidationErrorAsync<SlotDto>(
                actorId, "ngay", "Ngày không hợp lệ, yêu cầu định dạng yyyy-MM-dd.", cancellationToken);
        }

        if (shiftId <= 0)
        {
            return GuardedValidationErrorAsync<SlotDto>(
                actorId, "shiftId", "Mã ca phải lớn hơn 0.", cancellationToken);
        }

        var fingerprintPayload = new
        {
            ngay = date,
            maCa = shiftId,
            request.MoNhanKhach,
            request.TongSlot,
            request.TranPhut
        };

        return ExecuteMutationAsync<SlotDto>(
            actorId, request.RequestId, "SLOT_WRITE", "KhungGioDatLich", fingerprintPayload, traceId,
            async now =>
            {
                if (db.Database.IsRelational())
                {
                    var slotKey = BinaryPrimitives.ReadInt64BigEndian(SHA256.HashData(
                        Encoding.UTF8.GetBytes($"capacity-admin:slot:{date:yyyy-MM-dd}:{shiftId}")));
                    await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({slotKey})", cancellationToken);
                    await db.Database.ExecuteSqlInterpolatedAsync($"SELECT id FROM ca_lam_viec WHERE id = {shiftId} FOR UPDATE", cancellationToken);
                }

                var shiftExists = await db.CaLamViecSet.AsNoTracking().AnyAsync(s => s.Id == shiftId, cancellationToken);
                if (!shiftExists)
                    return (NotFound<SlotDto>("Không tìm thấy ca làm việc."), 0, null);

                if (request.MoNhanKhach && await db.NgayNghiSet.AsNoTracking().AnyAsync(h => h.Ngay == date, cancellationToken))
                {
                    return (new CapacityMutationResult<SlotDto>(
                        409,
                        Message: "Không thể mở nhận khách vào ngày đã được đánh dấu ngày nghỉ.",
                        ErrorCode: "CAPACITY_EXCEEDED"), 0, null);
                }

                var slot = db.Database.IsRelational()
                    ? await db.KhungGioDatLichSet.FromSqlInterpolated(
                            $"SELECT * FROM khung_gio_dat_lich WHERE ngay = {date} AND ca_lam_viec_id = {shiftId} FOR UPDATE")
                        .SingleOrDefaultAsync(cancellationToken)
                    : await db.KhungGioDatLichSet
                        .SingleOrDefaultAsync(k => k.Ngay == date && k.CaLamViecId == shiftId, cancellationToken);

                var before = slot is null ? null : MapSlot(slot);

                if (slot is not null && (request.TongSlot < slot.SlotDaDat || request.TranPhut < slot.PhutDaGiu))
                {
                    return (new CapacityMutationResult<SlotDto>(
                        409,
                        Message: "Không thể giảm công suất khung giờ xuống dưới số suất hoặc số phút đã giữ.",
                        ErrorCode: "CAPACITY_EXCEEDED"), 0, null);
                }

                if (slot is null)
                {
                    slot = new KhungGioDatLich
                    {
                        Ngay = date,
                        CaLamViecId = shiftId,
                        MoNhanKhach = request.MoNhanKhach,
                        TongSlot = request.TongSlot,
                        TranPhut = request.TranPhut,
                        CreatedAt = now,
                        UpdatedAt = now
                    };
                    db.KhungGioDatLichSet.Add(slot);
                    await db.SaveChangesAsync(cancellationToken);
                }
                else
                {
                    slot.MoNhanKhach = request.MoNhanKhach;
                    slot.TongSlot = request.TongSlot;
                    slot.TranPhut = request.TranPhut;
                    slot.UpdatedAt = now;
                }

                return (new CapacityMutationResult<SlotDto>(200, MapSlot(slot), "Cập nhật khung giờ đặt lịch thành công."),
                    slot.Id, before);
            },
            cancellationToken);
    }

    public Task<CapacityMutationResult<HolidayDto>> SetHolidayAsync(
        int actorId, string dateRaw, HolidayWriteRequest request, string traceId, CancellationToken cancellationToken)
    {
        if (!DateOnly.TryParseExact(dateRaw, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return GuardedValidationErrorAsync<HolidayDto>(
                actorId, "ngay", "Ngày nghỉ không hợp lệ, yêu cầu định dạng yyyy-MM-dd.", cancellationToken);
        }

        var trimmedReason = request.LyDo.Trim();
        var fingerprintPayload = new { ngay = date, request.NghiNhanKhach, lyDo = trimmedReason };

        return ExecuteMutationAsync<HolidayDto>(
            actorId, request.RequestId, "HOLIDAY_WRITE", "NgayNghi", fingerprintPayload, traceId,
            async now =>
            {
                if (db.Database.IsRelational())
                {
                    var holidayKey = BinaryPrimitives.ReadInt64BigEndian(SHA256.HashData(
                        Encoding.UTF8.GetBytes($"capacity-admin:holiday:{date:yyyy-MM-dd}")));
                    await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({holidayKey})", cancellationToken);
                    // Same order as E04: khung_gio_dat_lich (ORDER BY id) first, loai_phong (ORDER BY id) second.
                    // Hotel check-in/check-out bookings hold loai_phong, so without that lock a booking could
                    // commit between the check below and this holiday insert.
                    await db.Database.ExecuteSqlInterpolatedAsync(
                        $"SELECT id FROM khung_gio_dat_lich WHERE ngay = {date} ORDER BY id FOR UPDATE", cancellationToken);
                    var roomTypeIds = await db.LoaiPhongSet.AsNoTracking()
                        .OrderBy(r => r.Id).Select(r => r.Id).ToArrayAsync(cancellationToken);
                    await new HotelCapacityCalculator(db).LockRoomTypesAsync(roomTypeIds, cancellationToken);
                }

                var existing = await db.NgayNghiSet.SingleOrDefaultAsync(h => h.Ngay == date, cancellationToken);
                var before = existing is null ? new HolidayDto(date, false, string.Empty) : new HolidayDto(existing.Ngay, true, existing.LyDo);

                if (request.NghiNhanKhach)
                {
                    if (await HasActiveIntakeOrCheckoutOnDateAsync(date, now, cancellationToken))
                    {
                        return (new CapacityMutationResult<HolidayDto>(
                            409,
                            Message: "Đã có lịch hẹn nhận hoặc trả trong ngày này, không thể đánh dấu ngày nghỉ.",
                            ErrorCode: "CAPACITY_EXCEEDED"), 0, null);
                    }

                    if (existing is null)
                    {
                        existing = new NgayNghi
                        {
                            Ngay = date,
                            LyDo = trimmedReason,
                            TaoBoiId = actorId,
                            CreatedAt = now,
                            UpdatedAt = now
                        };
                        db.NgayNghiSet.Add(existing);
                    }
                    else
                    {
                        existing.LyDo = trimmedReason;
                        existing.TaoBoiId = actorId;
                        existing.UpdatedAt = now;
                    }
                }
                else if (existing is not null)
                {
                    db.NgayNghiSet.Remove(existing);
                }

                var resultDto = new HolidayDto(date, request.NghiNhanKhach, trimmedReason);
                return (new CapacityMutationResult<HolidayDto>(200, resultDto, "Cập nhật cấu hình ngày nghỉ thành công."),
                    date.DayNumber, before);
            },
            cancellationToken);
    }

    private async Task<CapacityMutationResult<T>> GuardedValidationErrorAsync<T>(
        int actorId, string field, string message, CancellationToken cancellationToken)
    {
        if (await FindActorAsync(actorId, cancellationToken) is null)
            return Forbidden<T>();

        return new CapacityMutationResult<T>(
            400,
            Message: message,
            ErrorCode: "VALIDATION_FAILED",
            Errors: [new ApiErrorItem { Field = field, Message = message }]);
    }

    private async Task<CapacityMutationResult<T>> ExecuteMutationAsync<T>(
        int actorId,
        Guid requestId,
        string operation,
        string objectType,
        object fingerprintPayload,
        string traceId,
        Func<DateTimeOffset, Task<(CapacityMutationResult<T> Result, int TargetId, object? Before)>> perform,
        CancellationToken cancellationToken) where T : class
    {
        var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(fingerprintPayload, Json)));
        try
        {
            var actor = await FindActorAsync(actorId, cancellationToken);
            if (actor is null)
                return Forbidden<T>();

            var replay = await FindReplayAsync<T>(actorId, requestId, operation, fingerprint, cancellationToken);
            if (replay is not null)
                return replay;

            await using var transaction = db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync(cancellationToken)
                : null;

            if (db.Database.IsRelational())
            {
                var reqKey = BinaryPrimitives.ReadInt64BigEndian(SHA256.HashData(
                    Encoding.UTF8.GetBytes($"capacity-admin:{actorId}:{operation}:{requestId:N}")));
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({reqKey})", cancellationToken);
            }

            actor = await FindActorAsync(actorId, cancellationToken);
            if (actor is null)
                return Forbidden<T>();

            replay = await FindReplayAsync<T>(actorId, requestId, operation, fingerprint, cancellationToken);
            if (replay is not null)
                return replay;

            var now = clock.GetUtcNow();
            var (result, targetId, before) = await perform(now);
            if (result.StatusCode is < 200 or >= 300)
                return result;

            db.AuditLogSet.Add(new AuditLog
            {
                ActorId = actorId,
                ActorLoai = actor.VaiTro.ToString(),
                HanhDong = operation,
                LoaiDoiTuong = objectType,
                DoiTuongId = targetId,
                RequestId = requestId,
                Fingerprint = fingerprint,
                TraceId = traceId[..Math.Min(traceId.Length, 40)],
                Truoc = before is null ? null : JsonSerializer.Serialize(before, Json),
                Sau = JsonSerializer.Serialize(result.Data, Json),
                KetQua = JsonSerializer.Serialize(result.Data, Json),
                CreatedAt = now
            });

            await db.SaveChangesAsync(cancellationToken);
            if (transaction is not null)
                await transaction.CommitAsync(CancellationToken.None);

            return result;
        }
        catch (DbUpdateException error) when (error.InnerException is PostgresException
        { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: AuditIndex })
        {
            db.ChangeTracker.Clear();
            if (await FindActorAsync(actorId, cancellationToken) is null)
                return Forbidden<T>();

            return await FindReplayAsync<T>(actorId, requestId, operation, fingerprint, cancellationToken)
                ?? throw new InvalidOperationException("Committed capacity request could not be read.", error);
        }
        catch (Exception error) when (IsTransient(error))
        {
            return TemporaryFailure<T>();
        }
    }

    private async Task<int> GetMaxHeldRoomsFromTodayAsync(int roomTypeId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var today = HcmToday(now);
        var todayStartUtc = new DateTimeOffset(today.ToDateTime(TimeOnly.MinValue), BusinessZone.GetUtcOffset(today.ToDateTime(TimeOnly.MinValue))).ToUniversalTime();

        var holds = await db.ChiTietDonSet.AsNoTracking()
            .Where(p => p.LoaiPhongId == roomTypeId
                && (p.DonDatLich.TrangThai == BookingState.PENDING
                    || p.DonDatLich.TrangThai == BookingState.CONFIRMED
                    || p.DonDatLich.TrangThai == BookingState.IN_PROGRESS)
                && p.DonDatLich.KetThucDuKien > todayStartUtc
                && !(p.DonDatLich.TrangThai == BookingState.PENDING
                    && p.DonDatLich.TienCocDonDatLich != null
                    && p.DonDatLich.TienCocDonDatLich.TrangThaiYeuCau == DepositRequestState.CHO_THU
                    && p.DonDatLich.TienCocDonDatLich.HetHanAt <= now))
            .Select(p => new
            {
                Start = p.DonDatLich.BatDauDuKien,
                End = p.DonDatLich.KetThucDuKien,
                p.SoDemChot,
                p.SoDemDaO,
                p.CheckInAt,
                p.TraLaiAt,
                p.TrangThaiChamSoc
            })
            .ToListAsync(cancellationToken);

        var occupied = new Dictionary<DateOnly, int>();
        foreach (var hold in holds)
        {
            var start = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(hold.Start, BusinessZone).DateTime);
            var end = HotelCapacityCalculator.OccupiedUntil(start, hold.SoDemChot.HasValue
                ? start.AddDays(hold.SoDemChot.Value)
                : DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(hold.End, BusinessZone).DateTime));

            if (hold.TrangThaiChamSoc == PetCareState.CANCELLED)
            {
                if (hold.CheckInAt is null) continue;
                if (hold.TraLaiAt.HasValue) end = start.AddDays(hold.SoDemDaO ?? 0);
            }

            var from = start > today ? start : today;
            for (var day = from; day < end; day = day.AddDays(1))
                occupied[day] = occupied.GetValueOrDefault(day) + 1;
        }

        return occupied.Values.DefaultIfEmpty(0).Max();
    }

    private async Task<bool> HasActiveIntakeOrCheckoutOnDateAsync(DateOnly date, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var utcWindowStart = new DateTimeOffset(date.AddDays(-1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var utcWindowEnd = new DateTimeOffset(date.AddDays(2).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

        var activeBookings = await db.DonDatLichSet.AsNoTracking()
            .Where(b => (b.TrangThai == BookingState.PENDING
                    || b.TrangThai == BookingState.CONFIRMED
                    || b.TrangThai == BookingState.IN_PROGRESS)
                && (b.KhungGio.Ngay == date
                    || (b.ChiTietDonDonDatLichItems.Any(p => p.LoaiPhongId.HasValue)
                        && b.KetThucDuKien >= utcWindowStart
                        && b.KetThucDuKien < utcWindowEnd))
                && !(b.TrangThai == BookingState.PENDING
                    && b.TienCocDonDatLich != null
                    && b.TienCocDonDatLich.TrangThaiYeuCau == DepositRequestState.CHO_THU
                    && b.TienCocDonDatLich.HetHanAt <= now))
            .Select(b => new
            {
                IntakeDay = b.KhungGio.Ngay,
                b.KetThucDuKien,
                HasHotel = b.ChiTietDonDonDatLichItems.Any(p => p.LoaiPhongId.HasValue)
            })
            .ToListAsync(cancellationToken);

        foreach (var b in activeBookings)
        {
            if (b.IntakeDay == date)
                return true;

            if (b.HasHotel)
            {
                var checkoutDay = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(b.KetThucDuKien, BusinessZone).DateTime);
                if (checkoutDay == date)
                    return true;
            }
        }

        return false;
    }

    private Task<NhanVien?> FindActorAsync(int actorId, CancellationToken cancellationToken) =>
        db.NhanVienSet.AsNoTracking().SingleOrDefaultAsync(x => x.Id == actorId && x.IsActive
            && x.NhanVienQuyenNhanVienItems.Any(g => g.MaQuyen == SystemConfigPermission), cancellationToken);

    private async Task<CapacityMutationResult<T>?> FindReplayAsync<T>(
        int actorId, Guid requestId, string operation, string fingerprint, CancellationToken cancellationToken) where T : class
    {
        var audit = await db.AuditLogSet.AsNoTracking().SingleOrDefaultAsync(x =>
            x.ActorId == actorId && x.HanhDong == operation && x.RequestId == requestId, cancellationToken);
        if (audit is null)
            return null;

        if (audit.Fingerprint == fingerprint && audit.KetQua is not null &&
            JsonSerializer.Deserialize<T>(audit.KetQua, Json) is { } data)
            return new(200, data, "Yêu cầu đã được thực hiện.");

        return new(409, ErrorCode: "IDEMPOTENCY_CONFLICT", Message: "RequestId đã được dùng với dữ liệu khác.");
    }

    private static ExtensionSettingsDto ParseExtensionSettings(CauHinhHeThong? row)
    {
        var version = row?.PhienBan ?? 1;
        if (row is null || string.IsNullOrWhiteSpace(row.GiaTri))
            return new ExtensionSettingsDto(false, false, false, version);

        // A corrupted row must not take the whole settings page (shifts, rooms, holidays) down with a 500:
        // fall back to the defaults, keep the stored version so the admin can still save over it.
        try
        {
            using var doc = JsonDocument.Parse(row.GiaTri);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return new ExtensionSettingsDto(false, false, false, version);

            return new ExtensionSettingsDto(
                ReadFlag(root, "otpEmail"), ReadFlag(root, "cocHotel"), ReadFlag(root, "giuCho"), version);
        }
        catch (JsonException)
        {
            return new ExtensionSettingsDto(false, false, false, version);
        }
    }

    private static bool ReadFlag(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    /// <summary>5 and 5.00 are the same number, so they must give the same idempotency fingerprint.</summary>
    private static decimal? NormalizeScale(decimal? value) =>
        value is { } number ? number / 1.0000000000000000000000000000m : null;

    private static CatalogRoomTypeDto MapRoomType(Core.Entities.Billing.LoaiPhong room) => new()
    {
        MaLoaiPhong = room.Id,
        TenPhong = room.TenPhong,
        GiaMoiDem = room.GiaMoiDem,
        SoLuongPhong = room.SoLuongPhong,
        DangHoatDong = room.IsActive
    };

    private static ShiftDto MapShift(CaLamViec shift) =>
        new(shift.Id, shift.TenCa, shift.GioBatDau, shift.GioKetThuc, shift.SucChuaPet, shift.TranPhut, shift.IsActive);

    private static SlotDto MapSlot(KhungGioDatLich slot) =>
        new(slot.Id, slot.Ngay, slot.CaLamViecId, slot.MoNhanKhach, slot.TongSlot, slot.SlotDaDat, slot.PhutDaGiu, slot.TranPhut);

    private static DateOnly HcmToday(DateTimeOffset now) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, BusinessZone).DateTime);

    private static TimeZoneInfo FindBusinessZone()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh"); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.FindSystemTimeZoneById("SE Asia Standard Time"); }
    }

    private static CapacityMutationResult<T> InvalidId<T>() =>
        new(400, Message: "ID phải lớn hơn 0.", ErrorCode: "VALIDATION_FAILED",
            Errors: [new() { Field = "id", Message = "ID phải lớn hơn 0." }]);

    private static CapacityMutationResult<T> NotFound<T>(string message) =>
        new(404, Message: message, ErrorCode: "NOT_FOUND");

    private static CapacityMutationResult<T> Forbidden<T>() =>
        new(403, Message: "Nhân viên không có quyền cấu hình hệ thống.", ErrorCode: "FORBIDDEN");

    private static CapacityMutationResult<T> TemporaryFailure<T>() =>
        new(503, Message: "Hệ thống đang bận, vui lòng thử lại.", ErrorCode: "TEMPORARY_FAILURE");

    private static bool IsTransient(Exception error) =>
        error is NpgsqlException { IsTransient: true }
        || error is DbUpdateException { InnerException: NpgsqlException { IsTransient: true } };
}
