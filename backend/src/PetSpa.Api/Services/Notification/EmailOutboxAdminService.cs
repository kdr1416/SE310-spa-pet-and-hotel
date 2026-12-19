using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using PetSpa.Api.Data;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Notification;
using PetSpa.Core.Entities.Identity;
using PetSpa.Core.Enums;

namespace PetSpa.Api.Services.Notification;

public sealed record OutboxAdminResult<T>(
    int StatusCode,
    T? Data = default,
    string Message = "",
    string? ErrorCode = null,
    List<ApiErrorItem>? Errors = null);

/// <summary>Raw (string) query values, so the service owns every validation message and field name.</summary>
public sealed record EmailOutboxQuery(
    string? TrangThai, string? Loai, string? MaDon, string? TuNgay, string? DenNgay, string? Page, string? Size);

/// <summary>S3-O1: admin read + manual retry of email_outbox rows. Does not change the worker or IEmailOutbox.</summary>
public sealed class EmailOutboxAdminService(PetSpaDbContext db, TimeProvider clock)
{
    internal const string SystemConfigPermission = "SYSTEM_CONFIG";
    internal const int RetentionDays = 90;
    private const int MaxRangeDays = 90;
    private static readonly TimeZoneInfo BusinessZone = FindBusinessZone();

    internal static readonly string[] AllowedLoai =
    [
        "BOOKING_CREATED", "BOOKING_CONFIRMED", "BOOKING_RESCHEDULED", "BOOKING_CANCELLED",
        "SERVICES_CHANGED", "REMINDER_24H", "REFUND_CONFIRMED", "TRACKING_RESEND"
    ];

    internal static readonly string[] KnownQueryKeys = ["trangThai", "loai", "maDon", "tuNgay", "denNgay", "page", "size"];

    public async Task<OutboxAdminResult<PageEmailOutboxItem>> ListAsync(
        int actorId, EmailOutboxQuery query, IReadOnlyCollection<string> unknownKeys, CancellationToken cancellationToken)
    {
        try
        {
            if (!await HasGrantAsync(actorId, cancellationToken)) return Forbidden<PageEmailOutboxItem>();

            var errors = new List<ApiErrorItem>();
            foreach (var key in unknownKeys.Distinct())
                errors.Add(new ApiErrorItem { Field = key, Message = "Tham số không được hỗ trợ." });

            EmailOutboxStatus? status = null;
            if (query.TrangThai is not null)
            {
                // Exact, case-sensitive name match. Enum.TryParse is deliberately avoided: it trims whitespace
                // and accepts comma-separated values ("SENDING,SENT") and numerics.
                var matched = Enum.GetNames<EmailOutboxStatus>().FirstOrDefault(n => string.Equals(n, query.TrangThai, StringComparison.Ordinal));
                if (matched is not null) status = Enum.Parse<EmailOutboxStatus>(matched);
                else errors.Add(Error("trangThai", "trangThai phải là PENDING, SENDING, SENT, FAILED hoặc DEAD."));
            }

            if (query.Loai is not null && !AllowedLoai.Contains(query.Loai, StringComparer.Ordinal))
                errors.Add(Error("loai", "loai không hợp lệ."));

            int? maDon = null;
            if (query.MaDon is not null)
            {
                if (int.TryParse(query.MaDon, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0) maDon = id;
                else errors.Add(Error("maDon", "maDon phải là số nguyên dương."));
            }

            var page = 1;
            if (query.Page is not null && !(int.TryParse(query.Page, NumberStyles.None, CultureInfo.InvariantCulture, out page) && page >= 1))
                errors.Add(Error("page", "page phải là số nguyên từ 1 trở lên."));
            var size = 20;
            if (query.Size is not null && !(int.TryParse(query.Size, NumberStyles.None, CultureInfo.InvariantCulture, out size) && size is >= 1 and <= 100))
                errors.Add(Error("size", "size phải nằm trong khoảng 1..100."));

            DateOnly? from = null, to = null;
            var dateFormatError = false;
            if (query.TuNgay is not null)
            {
                if (TryParseDay(query.TuNgay, out var d)) from = d;
                else { errors.Add(Error("tuNgay", "tuNgay phải có định dạng yyyy-MM-dd.")); dateFormatError = true; }
            }
            if (query.DenNgay is not null)
            {
                if (TryParseDay(query.DenNgay, out var d)) to = d;
                else { errors.Add(Error("denNgay", "denNgay phải có định dạng yyyy-MM-dd.")); dateFormatError = true; }
            }

            if (errors.Count > 0)
                return new(400, Message: "Tham số truy vấn không hợp lệ.", ErrorCode: "VALIDATION_FAILED", Errors: errors);

            if (!dateFormatError)
            {
                List<ApiErrorItem>? rangeErrors = null;
                if (query.TuNgay is not null && query.DenNgay is null)
                    rangeErrors = [Error("denNgay", "denNgay là bắt buộc khi có tuNgay.")];
                else if (query.TuNgay is null && query.DenNgay is not null)
                    rangeErrors = [Error("tuNgay", "tuNgay là bắt buộc khi có denNgay.")];
                else if (from is { } f && to is { } t)
                {
                    if (t < f) rangeErrors = [Error("denNgay", "denNgay phải lớn hơn hoặc bằng tuNgay.")];
                    else if (t.DayNumber - f.DayNumber + 1 > MaxRangeDays)
                        rangeErrors = [Error("denNgay", $"Khoảng ngày tối đa {MaxRangeDays} ngày.")];
                }
                if (rangeErrors is not null)
                    return new(400, Message: "Khoảng ngày không hợp lệ.", ErrorCode: "INVALID_DATE_RANGE", Errors: rangeErrors);
            }

            var rows = db.EmailOutboxSet.AsNoTracking().AsQueryable();
            if (status is { } s) rows = rows.Where(x => x.TrangThai == s);
            if (query.Loai is not null) rows = rows.Where(x => x.Loai == query.Loai);
            if (maDon is { } booking) rows = rows.Where(x => x.DonDatLichId == booking);
            if (from is { } start && to is { } end)
            {
                var startUtc = ToUtc(start);
                // DateOnly.MaxValue + 1 day does not exist; its local midnight-to-midnight window still fits in UTC.
                var endUtc = end == DateOnly.MaxValue ? ToUtc(end).AddDays(1) : ToUtc(end.AddDays(1));
                rows = rows.Where(x => x.CreatedAt >= startUtc && x.CreatedAt < endUtc);
            }

            var total = await rows.CountAsync(cancellationToken);
            // Offset is computed as long: page * size can exceed Int32 for valid input. Skip takes an int, and
            // no table can hold more rows than int.MaxValue, so a larger offset is simply an empty page.
            var offset = (long)(page - 1) * size;
            if (offset > int.MaxValue) return new(200, new PageEmailOutboxItem([], page, size, total), "Thành công");
            var now = clock.GetUtcNow();
            var cutoff = now.AddDays(-RetentionDays);
            // One statement for the whole page (no per-row queries): the booking facts the REMINDER_24H rule needs
            // are LEFT-JOINed into the same projection. DedupeKey and the booking columns never leave this method.
            var projected = await rows
                .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
                .Skip((int)offset).Take(size)
                .Select(x => new
                {
                    x.Id, x.Loai, x.DonDatLichId, x.NguoiNhan, x.TrangThai, x.SoLanThu, x.GuiLucSomNhat,
                    x.LoiCuoi, x.SentAt, x.CreatedAt, x.DedupeKey,
                    HasNewer = x.DonDatLichId != null
                        && db.EmailOutboxSet.Any(n => n.DonDatLichId == x.DonDatLichId && n.Id > x.Id),
                    BookingState = x.DonDatLich == null ? (BookingState?)null : x.DonDatLich.TrangThai,
                    BookingStart = x.DonDatLich == null ? (DateTimeOffset?)null : x.DonDatLich.BatDauDuKien,
                    SlotDay = x.DonDatLich == null ? (DateOnly?)null : x.DonDatLich.KhungGio.Ngay,
                    SlotShift = x.DonDatLich == null ? (int?)null : x.DonDatLich.KhungGio.CaLamViecId
                })
                .ToListAsync(cancellationToken);

            // Reason precedence mirrors E66's check order: newer row → older than retention → reminder rule.
            // Only DEAD rows can be blocked; any other status has nothing to retry, so no reason is reported.
            var items = projected.Select(x =>
            {
                string? reason = null;
                if (x.TrangThai == EmailOutboxStatus.DEAD)
                {
                    reason = x.HasNewer ? OutboxRetryBlockReason.NewerEmailExists
                        : x.CreatedAt < cutoff ? OutboxRetryBlockReason.EmailExpired
                        : ReminderRetryEligibility.BlockReason(x.Loai, x.DonDatLichId, x.DedupeKey,
                            x.BookingState is { } state && x.BookingStart is { } start && x.SlotDay is { } day && x.SlotShift is { } shift
                                ? new ReminderBookingFacts(state, start, day, shift) : null, now);
                }
                return new EmailOutboxItem(
                    x.Id, x.Loai, x.DonDatLichId, EmailAddressMasker.Mask(x.NguoiNhan), x.TrangThai.ToString(),
                    x.SoLanThu, x.GuiLucSomNhat, x.LoiCuoi, x.SentAt, x.CreatedAt,
                    x.TrangThai == EmailOutboxStatus.DEAD && reason is null, reason);
            }).ToList();
            return new(200, new PageEmailOutboxItem(items, page, size, total), "Thành công");
        }
        catch (Exception ex) when (IsTransient(ex))
        {
            return TemporaryFailure<PageEmailOutboxItem>();
        }
    }

    private const string RetryOperation = "EMAIL_OUTBOX_RETRY";
    private const string AuditIndex = "ix_audit_log_actor_id_hanh_dong_request_id";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>E66: DEAD → PENDING for the latest outbox row of a booking. Never sends mail itself; the worker does.</summary>
    public async Task<OutboxAdminResult<EmailOutboxItem>> RetryAsync(
        int actorId, int id, EmailOutboxRetryRequest request, string traceId, CancellationToken cancellationToken)
    {
        var fingerprint = Convert.ToHexString(SHA256.HashData(
            JsonSerializer.SerializeToUtf8Bytes(new { id, request.RequestId }, Json)));
        try
        {
            var actorRole = await FindActorRoleAsync(actorId, cancellationToken);
            if (actorRole is null) return Forbidden<EmailOutboxItem>();
            if (id <= 0)
                return new(400, Message: "Dữ liệu không hợp lệ.", ErrorCode: "VALIDATION_FAILED",
                    Errors: [Error("id", "id phải là số nguyên dương.")]);

            var replay = await FindReplayAsync(actorId, request.RequestId, fingerprint, cancellationToken);
            if (replay is not null) return replay;

            await using var transaction = db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync(cancellationToken) : null;
            if (db.Database.IsRelational())
            {
                var key = BinaryPrimitives.ReadInt64BigEndian(SHA256.HashData(
                    Encoding.UTF8.GetBytes($"email-outbox-admin:{actorId}:retry:{request.RequestId:N}")));
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({key})", cancellationToken);
            }

            actorRole = await FindActorRoleAsync(actorId, cancellationToken);
            if (actorRole is null) return Forbidden<EmailOutboxItem>();
            replay = await FindReplayAsync(actorId, request.RequestId, fingerprint, cancellationToken);
            if (replay is not null) return replay;

            var bookingId = await db.EmailOutboxSet.AsNoTracking().Where(x => x.Id == id)
                .Select(x => (int?)x.DonDatLichId).SingleOrDefaultAsync(cancellationToken);
            var exists = await db.EmailOutboxSet.AsNoTracking().AnyAsync(x => x.Id == id, cancellationToken);
            if (!exists)
                return new(404, Message: "Không tìm thấy email outbox.", ErrorCode: "NOT_FOUND");

            // Same lock order as EmailOutboxWorker.FinalizeAsync: booking row first, then outbox row.
            if (db.Database.IsRelational() && bookingId is int booking)
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT id FROM don_dat_lich WHERE id = {booking} FOR UPDATE", cancellationToken);
            var row = db.Database.IsRelational()
                ? await db.EmailOutboxSet.FromSqlInterpolated($"SELECT * FROM email_outbox WHERE id = {id} FOR UPDATE")
                    .SingleOrDefaultAsync(cancellationToken)
                : await db.EmailOutboxSet.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
            if (row is null)
                return new(404, Message: "Không tìm thấy email outbox.", ErrorCode: "NOT_FOUND");

            var now = clock.GetUtcNow();
            if (row.TrangThai != EmailOutboxStatus.DEAD)
                return InvalidTransition("Chỉ gửi lại được email ở trạng thái DEAD.");
            if (row.DonDatLichId is not null
                && await db.EmailOutboxSet.AnyAsync(x => x.DonDatLichId == row.DonDatLichId && x.Id > row.Id, cancellationToken))
                return InvalidTransition("Đơn đã có email mới hơn, không thể gửi lại bản này.");
            if (row.CreatedAt < now.AddDays(-RetentionDays))
                return InvalidTransition("Bản email quá cũ (hơn 90 ngày), không thể gửi lại.");

            // O1-05: re-validated here, under the booking + outbox row locks, so a booking that was cancelled,
            // rescheduled or whose appointment has started since the list was loaded can never be re-queued.
            // Nothing has been mutated or audited yet: returning rolls the transaction back untouched.
            if (string.Equals(row.Loai, ReminderRetryEligibility.ReminderLoai, StringComparison.Ordinal))
            {
                var facts = row.DonDatLichId is int linkedBooking
                    ? await db.DonDatLichSet.AsNoTracking().Where(x => x.Id == linkedBooking)
                        .Select(x => new ReminderBookingFacts(x.TrangThai, x.BatDauDuKien, x.KhungGio.Ngay, x.KhungGio.CaLamViecId))
                        .SingleOrDefaultAsync(cancellationToken)
                    : null;
                if (!ReminderRetryEligibility.IsRetryAllowed(row.Loai, row.DonDatLichId, row.DedupeKey, facts, now))
                    return InvalidTransition(ReminderRetryEligibility.RejectedMessage);
            }

            var before = new { trangThai = row.TrangThai.ToString(), soLanThu = row.SoLanThu };
            row.TrangThai = EmailOutboxStatus.PENDING;
            row.SoLanThu = 0;
            row.GuiLucSomNhat = now;
            row.KhoaDen = null;
            row.LoiCuoi = null;
            var data = new EmailOutboxItem(row.Id, row.Loai, row.DonDatLichId, EmailAddressMasker.Mask(row.NguoiNhan),
                row.TrangThai.ToString(), row.SoLanThu, row.GuiLucSomNhat, row.LoiCuoi, row.SentAt, row.CreatedAt, false);

            db.AuditLogSet.Add(new AuditLog
            {
                ActorId = actorId,
                ActorLoai = actorRole.Value.ToString(),
                HanhDong = RetryOperation,
                LoaiDoiTuong = "EMAIL_OUTBOX",
                DoiTuongId = id,
                RequestId = request.RequestId,
                Fingerprint = fingerprint,
                TraceId = traceId[..Math.Min(traceId.Length, 40)],
                Truoc = JsonSerializer.Serialize(before, Json),
                Sau = JsonSerializer.Serialize(new { trangThai = data.TrangThai, soLanThu = data.SoLanThu }, Json),
                KetQua = JsonSerializer.Serialize(data, Json),
                CreatedAt = now
            });
            await db.SaveChangesAsync(cancellationToken);
            if (row.DonDatLichId is int linked)
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE don_dat_lich SET email_delivery = 'QUEUED', email_attempt_at = {now} WHERE id = {linked}
                    """, cancellationToken);
            if (transaction is not null) await transaction.CommitAsync(CancellationToken.None);
            return new(200, data, "Đã đưa email vào hàng đợi gửi lại.");
        }
        catch (DbUpdateException error) when (error.InnerException is PostgresException
        { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: AuditIndex })
        {
            db.ChangeTracker.Clear();
            if (await FindActorRoleAsync(actorId, cancellationToken) is null) return Forbidden<EmailOutboxItem>();
            return await FindReplayAsync(actorId, request.RequestId, fingerprint, cancellationToken)
                ?? throw new InvalidOperationException("Committed outbox retry could not be read.", error);
        }
        catch (Exception error) when (IsTransient(error))
        {
            return TemporaryFailure<EmailOutboxItem>();
        }
    }

    private async Task<OutboxAdminResult<EmailOutboxItem>?> FindReplayAsync(
        int actorId, Guid requestId, string fingerprint, CancellationToken cancellationToken)
    {
        var audit = await db.AuditLogSet.AsNoTracking().SingleOrDefaultAsync(x =>
            x.ActorId == actorId && x.HanhDong == RetryOperation && x.RequestId == requestId, cancellationToken);
        if (audit is null) return null;
        if (audit.Fingerprint == fingerprint && audit.KetQua is not null
            && JsonSerializer.Deserialize<EmailOutboxItem>(audit.KetQua, Json) is { } data)
            return new(200, data, "Yêu cầu đã được thực hiện.");
        return new(409, Message: "RequestId đã được dùng với dữ liệu khác.", ErrorCode: "IDEMPOTENCY_CONFLICT");
    }

    private async Task<Role?> FindActorRoleAsync(int actorId, CancellationToken cancellationToken) =>
        await db.NhanVienSet.AsNoTracking().Where(x => x.Id == actorId && x.IsActive
                && x.NhanVienQuyenNhanVienItems.Any(g => g.MaQuyen == SystemConfigPermission))
            .Select(x => (Role?)x.VaiTro).SingleOrDefaultAsync(cancellationToken);

    private static OutboxAdminResult<EmailOutboxItem> InvalidTransition(string message) =>
        new(409, Message: message, ErrorCode: "INVALID_TRANSITION");

    internal Task<bool> HasGrantAsync(int actorId, CancellationToken cancellationToken) =>
        db.NhanVienSet.AsNoTracking().AnyAsync(x => x.Id == actorId && x.IsActive
            && x.NhanVienQuyenNhanVienItems.Any(g => g.MaQuyen == SystemConfigPermission), cancellationToken);

    internal static ApiErrorItem Error(string field, string message) => new() { Field = field, Message = message };

    internal static OutboxAdminResult<T> Forbidden<T>() =>
        new(403, Message: "Nhân viên không có quyền cấu hình hệ thống.", ErrorCode: "FORBIDDEN");

    internal static OutboxAdminResult<T> TemporaryFailure<T>() =>
        new(503, Message: "Hệ thống tạm thời chưa xử lý được yêu cầu. Vui lòng thử lại.", ErrorCode: "TEMPORARY_FAILURE");

    internal static bool IsTransient(Exception error) =>
        error is NpgsqlException { IsTransient: true }
        || error is DbUpdateException { InnerException: NpgsqlException { IsTransient: true } };

    private static bool TryParseDay(string value, out DateOnly day) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day);

    private static DateTimeOffset ToUtc(DateOnly day) =>
        new(TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue), BusinessZone), TimeSpan.Zero);

    private static TimeZoneInfo FindBusinessZone()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh"); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.FindSystemTimeZoneById("SE Asia Standard Time"); }
    }
}
