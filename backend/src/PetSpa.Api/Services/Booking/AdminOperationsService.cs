using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using PetSpa.Api.Data;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Booking;
using PetSpa.Core.DTOs.Care;
using PetSpa.Core.DTOs.Scheduling;
using PetSpa.Core.Entities.Booking;
using PetSpa.Core.Entities.Identity;
using PetSpa.Core.Entities.Scheduling;
using PetSpa.Core.Enums;

namespace PetSpa.Api.Services.Booking;

public sealed record AdminOpResult<T>(
    int StatusCode,
    T? Data = default,
    string Message = "",
    string? ErrorCode = null,
    List<ApiErrorItem>? Errors = null);

public sealed class AdminOperationsService(
    PetSpaDbContext db,
    IConfiguration configuration,
    TimeProvider clock)
{
    private const string SystemConfigPermission = "SYSTEM_CONFIG";
    private const string InvoiceCollectPermission = "INVOICE_COLLECT";
    private const string ExtensionSettingsKey = "EXTENSION_SETTINGS";
    private const string FurConditionsKey = "FUR_CONDITIONS";
    private const string ExtensionUpdateAction = "EXTENSION_SETTINGS_UPDATE";
    private const string FurConditionsUpdateAction = "FUR_CONDITIONS_UPDATE";
    private const string VaccinationOverrideAction = "BOOKING_VACCINATION_OVERRIDE";
    private const string LateFeeWaiverAction = "LATE_FEE_WAIVER";
    private const string AuditUniqueIndex = "ix_audit_log_actor_id_hanh_dong_request_id";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public Task<AdminOpResult<ExtensionSettingsDto>> UpdateExtensionSettingsAsync(
        ExtensionWriteRequest request, int actorId, string traceId, CancellationToken ct)
    {
        var fingerprint = ComputeFingerprint(new
        {
            op = ExtensionUpdateAction,
            request.OtpEmail,
            request.CocHotel,
            request.GiuCho
        });

        return ExecuteConfigAsync(
            ExtensionUpdateAction,
            ExtensionSettingsKey,
            "admin-ops:extension-settings:v1",
            actorId,
            request.RequestId,
            fingerprint,
            traceId,
            "Cập nhật cấu hình mở rộng thành công.",
            (row, now) =>
            {
                var before = row is null ? null : ParseJsonNode(row.GiaTri);
                var nextJson = JsonSerializer.Serialize(new
                {
                    otpEmail = request.OtpEmail,
                    cocHotel = request.CocHotel,
                    giuCho = request.GiuCho
                }, JsonOptions);

                if (row is null)
                {
                    row = new CauHinhHeThong
                    {
                        Khoa = ExtensionSettingsKey,
                        GiaTri = nextJson,
                        PhienBan = 1,
                        SuaBoiId = actorId,
                        CreatedAt = now,
                        UpdatedAt = now
                    };
                    db.CauHinhHeThongSet.Add(row);
                }
                else
                {
                    row.GiaTri = nextJson;
                    row.PhienBan++;
                    row.SuaBoiId = actorId;
                    row.UpdatedAt = now;
                }

                var dto = new ExtensionSettingsDto(request.OtpEmail, request.CocHotel, request.GiuCho, row.PhienBan);
                return (row, dto, before, (object)dto);
            },
            ct);
    }

    public Task<AdminOpResult<IReadOnlyList<FurConditionItem>>> UpdateFurConditionsAsync(
        FurConditionsWriteRequest request, int actorId, string traceId, CancellationToken ct)
    {
        IReadOnlyList<FurConditionItem> normalized = request.Items
            .Select(item => new FurConditionItem
            {
                Ma = item.Ma.Trim(),
                Ten = item.Ten.Trim(),
                DangHoatDong = item.DangHoatDong,
                ChoPhepPhuPhiGoRoi = item.ChoPhepPhuPhiGoRoi
            })
            .ToArray();

        var fingerprint = ComputeFingerprint(new
        {
            op = FurConditionsUpdateAction,
            items = normalized
        });

        return ExecuteConfigAsync(
            FurConditionsUpdateAction,
            FurConditionsKey,
            "admin-ops:fur-conditions:v1",
            actorId,
            request.RequestId,
            fingerprint,
            traceId,
            "Cập nhật danh mục tình trạng lông thành công.",
            (row, now) =>
            {
                var before = row is null ? null : ParseJsonNode(row.GiaTri);
                var nextJson = JsonSerializer.Serialize(normalized, JsonOptions);

                if (row is null)
                {
                    row = new CauHinhHeThong
                    {
                        Khoa = FurConditionsKey,
                        GiaTri = nextJson,
                        PhienBan = 1,
                        SuaBoiId = actorId,
                        CreatedAt = now,
                        UpdatedAt = now
                    };
                    db.CauHinhHeThongSet.Add(row);
                }
                else
                {
                    row.GiaTri = nextJson;
                    row.PhienBan++;
                    row.SuaBoiId = actorId;
                    row.UpdatedAt = now;
                }

                return (row, normalized, before, (object)normalized);
            },
            ct);
    }

    public async Task<AdminOpResult<BookingResponse>> OverrideVaccinationPolicyAsync(
        int bookingId, VaccinationOverrideRequest request, int actorId, string traceId, CancellationToken ct)
    {
        var actor = await FindActorAsync(actorId, SystemConfigPermission, ct);
        if (actor is null)
            return Forbidden<BookingResponse>("Bạn không có quyền cấu hình chính sách tiêm chủng.");

        if (bookingId <= 0)
            return Validation<BookingResponse>("id", "Mã lịch hẹn phải lớn hơn 0.");

        var trimmedReason = request.LyDo.Trim();
        var sortedServiceIds = request.MaDichVuTrongDon.Distinct().OrderBy(id => id).ToArray();
        var fingerprint = ComputeFingerprint(new
        {
            op = VaccinationOverrideAction,
            bookingId,
            maDichVuTrongDon = sortedServiceIds,
            request.YeuCau,
            lyDo = trimmedReason,
            request.XacNhanDaThongBao
        });

        try
        {
            await using var transaction = db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync(ct)
                : null;

            await AcquireAdvisoryLockAsync($"admin-ops:vaccine:{actorId}:{request.RequestId:N}", ct);

            actor = await FindActorAsync(actorId, SystemConfigPermission, ct);
            if (actor is null)
                return Forbidden<BookingResponse>("Bạn không có quyền cấu hình chính sách tiêm chủng.");

            var replay = await FindReplayAsync<BookingResponse>(actorId, VaccinationOverrideAction, request.RequestId, fingerprint, ct);
            if (replay is not null)
                return replay;

            var exists = await BookingRowLock.AcquireAsync(db, bookingId, ct);
            if (!exists)
                return NotFound<BookingResponse>("Không tìm thấy đơn đặt lịch.");

            var booking = await BookingProjection.IncludeDetails(db.DonDatLichSet)
                .SingleOrDefaultAsync(b => b.Id == bookingId, ct);

            if (booking is null)
                return NotFound<BookingResponse>("Không tìm thấy đơn đặt lịch.");

            if (booking.TrangThai is not (BookingState.PENDING or BookingState.CONFIRMED or BookingState.IN_PROGRESS))
                return Conflict<BookingResponse>("INVALID_TRANSITION", "Chỉ được cập nhật chính sách tiêm cho đơn chưa kết thúc và chưa hủy.");

            if (booking.HoaDonDonDatLichItems.Any(h => h.TrangThai != InvoiceState.REVOKED))
                return Conflict<BookingResponse>("INVALID_TRANSITION", "Đơn đã có hóa đơn hiệu lực, không thể thay đổi chính sách tiêm chủng.");

            var linesById = booking.ChiTietDonDonDatLichItems
                .SelectMany(pet => pet.DichVuTrongDonChiTietDonItems.Select(line => (Pet: pet, Line: line)))
                .ToDictionary(pair => pair.Line.Id);

            foreach (var serviceLineId in sortedServiceIds)
            {
                if (!linesById.TryGetValue(serviceLineId, out var pair))
                    return NotFound<BookingResponse>("Dịch vụ trong đơn không thuộc đơn đặt lịch này.");

                if (pair.Line.TrangThai != OrderServiceState.CHO_THUC_HIEN ||
                    pair.Pet.TrangThaiChamSoc != PetCareState.NOT_ARRIVED ||
                    pair.Pet.CheckInAt is not null)
                {
                    return Conflict<BookingResponse>("INVALID_TRANSITION",
                        "Chỉ được cập nhật chính sách tiêm trước khi check-in và khi dịch vụ chưa hoàn tất/hủy.");
                }
            }

            var targetPets = sortedServiceIds
                .Select(id => linesById[id].Pet)
                .DistinctBy(pet => pet.Id)
                .ToArray();

            var beforeSnapshot = booking.ChinhSachSnapshot;
            booking.ChinhSachSnapshot = ApplyVaccinationOverrideToSnapshot(
                booking.ChinhSachSnapshot, targetPets, sortedServiceIds, request.YeuCau);

            var now = clock.GetUtcNow();
            booking.UpdatedAt = now;

            var dto = WithoutQr(BookingProjection.ProjectCurrent(booking, configuration, includeInternalDetails: false));
            db.AuditLogSet.Add(new AuditLog
            {
                ActorId = actorId,
                ActorLoai = actor.VaiTro.ToString(),
                HanhDong = VaccinationOverrideAction,
                LoaiDoiTuong = "DonDatLich",
                DoiTuongId = booking.Id,
                LyDo = trimmedReason,
                RequestId = request.RequestId,
                Fingerprint = fingerprint,
                TraceId = TruncateTraceId(traceId),
                Truoc = beforeSnapshot,
                Sau = booking.ChinhSachSnapshot,
                KetQua = JsonSerializer.Serialize(dto, JsonOptions),
                CreatedAt = now
            });

            await db.SaveChangesAsync(ct);
            if (transaction is not null)
                await transaction.CommitAsync(CancellationToken.None);

            return new AdminOpResult<BookingResponse>(
                StatusCodes.Status200OK, dto, "Cập nhật chính sách tiêm chủng cho đơn cũ thành công.");
        }
        catch (DbUpdateException ex) when (IsAuditUniqueViolation(ex))
        {
            db.ChangeTracker.Clear();
            return await FindReplayAsync<BookingResponse>(actorId, VaccinationOverrideAction, request.RequestId, fingerprint, ct)
                ?? Conflict<BookingResponse>("IDEMPOTENCY_CONFLICT", "RequestId đã được sử dụng với dữ liệu khác.");
        }
        catch (Exception ex) when (IsTransient(ex))
        {
            return TemporaryFailure<BookingResponse>();
        }
    }

    public async Task<AdminOpResult<Acknowledged>> WaiveLateFeeAsync(
        int bookingId, FeeWaiverRequest request, int actorId, string traceId, CancellationToken ct)
    {
        var actor = await FindActorAsync(actorId, InvoiceCollectPermission, ct);
        if (actor is null)
            return Forbidden<Acknowledged>("Bạn không có quyền ghi nhận miễn phụ phí đón trễ.");

        if (bookingId <= 0)
            return Validation<Acknowledged>("id", "Mã lịch hẹn phải lớn hơn 0.");

        var trimmedReason = request.LyDo.Trim();
        var fingerprint = ComputeFingerprint(new
        {
            op = LateFeeWaiverAction,
            bookingId,
            soTienDuKien = (long)request.SoTienDuKien,
            lyDo = trimmedReason
        });

        try
        {
            await using var transaction = db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync(ct)
                : null;

            await AcquireAdvisoryLockAsync($"admin-ops:waiver:{actorId}:{request.RequestId:N}", ct);

            actor = await FindActorAsync(actorId, InvoiceCollectPermission, ct);
            if (actor is null)
                return Forbidden<Acknowledged>("Bạn không có quyền ghi nhận miễn phụ phí đón trễ.");

            var replay = await FindReplayAsync<Acknowledged>(actorId, LateFeeWaiverAction, request.RequestId, fingerprint, ct);
            if (replay is not null)
                return replay;

            var exists = await BookingRowLock.AcquireAsync(db, bookingId, ct);
            if (!exists)
                return NotFound<Acknowledged>("Không tìm thấy đơn đặt lịch.");

            var booking = await db.DonDatLichSet
                .Include(b => b.HoaDonDonDatLichItems)
                .Include(b => b.ChiTietDonDonDatLichItems)
                .SingleOrDefaultAsync(b => b.Id == bookingId, ct);

            if (booking is null)
                return NotFound<Acknowledged>("Không tìm thấy đơn đặt lịch.");

            if (booking.TrangThai != BookingState.IN_PROGRESS)
                return Conflict<Acknowledged>("INVALID_TRANSITION", "Chỉ được miễn phụ phí đón trễ khi đơn đang ở trạng thái IN_PROGRESS.");

            var paidInvoice = booking.HoaDonDonDatLichItems
                .OrderByDescending(h => h.Id)
                .FirstOrDefault(h => h.TrangThai == InvoiceState.PAID);

            if (paidInvoice is null)
                return Conflict<Acknowledged>("INVALID_TRANSITION", "Chỉ được miễn phụ phí đón trễ khi đơn đã có hóa đơn PAID.");

            // Same rule as HandoverService: a CANCELLED pet is only settled once it has been returned (TraLaiAt set).
            var hasPendingHandoverPet = booking.ChiTietDonDonDatLichItems
                .Any(p => p.TrangThaiChamSoc != PetCareState.DONE &&
                          (p.TrangThaiChamSoc != PetCareState.CANCELLED || p.TraLaiAt is null));

            if (!hasPendingHandoverPet)
                return Conflict<Acknowledged>("INVALID_TRANSITION", "Không còn thú cưng chưa hoàn tất bàn giao để miễn phụ phí đón trễ.");

            var now = clock.GetUtcNow();
            var ack = new Acknowledged(true, "Đã ghi nhận miễn phụ phí đón trễ sau thanh toán.");

            db.AuditLogSet.Add(new AuditLog
            {
                ActorId = actorId,
                ActorLoai = actor.VaiTro.ToString(),
                HanhDong = LateFeeWaiverAction,
                LoaiDoiTuong = "DonDatLich",
                DoiTuongId = booking.Id,
                LyDo = trimmedReason,
                RequestId = request.RequestId,
                Fingerprint = fingerprint,
                TraceId = TruncateTraceId(traceId),
                Truoc = JsonSerializer.Serialize(new { maHoaDon = paidInvoice.Id, trangThai = paidInvoice.TrangThai.ToString() }, JsonOptions),
                Sau = JsonSerializer.Serialize(new
                {
                    maHoaDon = paidInvoice.Id,
                    soTienDuKien = request.SoTienDuKien,
                    lyDo = trimmedReason
                }, JsonOptions),
                KetQua = JsonSerializer.Serialize(ack, JsonOptions),
                CreatedAt = now
            });

            await db.SaveChangesAsync(ct);
            if (transaction is not null)
                await transaction.CommitAsync(CancellationToken.None);

            return new AdminOpResult<Acknowledged>(StatusCodes.Status201Created, ack, ack.ThongBao);
        }
        catch (DbUpdateException ex) when (IsAuditUniqueViolation(ex))
        {
            db.ChangeTracker.Clear();
            return await FindReplayAsync<Acknowledged>(actorId, LateFeeWaiverAction, request.RequestId, fingerprint, ct)
                ?? Conflict<Acknowledged>("IDEMPOTENCY_CONFLICT", "RequestId đã được sử dụng với dữ liệu khác.");
        }
        catch (Exception ex) when (IsTransient(ex))
        {
            return TemporaryFailure<Acknowledged>();
        }
    }

    private async Task<AdminOpResult<T>> ExecuteConfigAsync<T>(
        string action,
        string configKey,
        string lockKey,
        int actorId,
        Guid requestId,
        string fingerprint,
        string traceId,
        string successMessage,
        Func<CauHinhHeThong?, DateTimeOffset, (CauHinhHeThong Row, T Data, JsonNode? Before, object After)> apply,
        CancellationToken ct) where T : class
    {
        var actor = await FindActorAsync(actorId, SystemConfigPermission, ct);
        if (actor is null)
            return Forbidden<T>("Bạn không có quyền cấu hình hệ thống.");

        try
        {
            await using var transaction = db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync(ct)
                : null;

            await AcquireAdvisoryLockAsync(lockKey, ct);

            actor = await FindActorAsync(actorId, SystemConfigPermission, ct);
            if (actor is null)
                return Forbidden<T>("Bạn không có quyền cấu hình hệ thống.");

            var replay = await FindReplayAsync<T>(actorId, action, requestId, fingerprint, ct);
            if (replay is not null)
                return replay;

            var existing = await db.CauHinhHeThongSet
                .SingleOrDefaultAsync(c => c.Khoa == configKey, ct);

            var now = clock.GetUtcNow();
            var (row, data, before, after) = apply(existing, now);

            // Persist new config row first so AuditLog gets the generated DoiTuongId on first creation.
            await db.SaveChangesAsync(ct);

            db.AuditLogSet.Add(new AuditLog
            {
                ActorId = actorId,
                ActorLoai = actor.VaiTro.ToString(),
                HanhDong = action,
                LoaiDoiTuong = "CauHinhHeThong",
                DoiTuongId = row.Id,
                RequestId = requestId,
                Fingerprint = fingerprint,
                TraceId = TruncateTraceId(traceId),
                Truoc = before?.ToJsonString(JsonOptions),
                Sau = JsonSerializer.Serialize(after, JsonOptions),
                KetQua = JsonSerializer.Serialize(data, JsonOptions),
                CreatedAt = now
            });

            await db.SaveChangesAsync(ct);
            if (transaction is not null)
                await transaction.CommitAsync(CancellationToken.None);

            return new AdminOpResult<T>(StatusCodes.Status200OK, data, successMessage);
        }
        catch (DbUpdateException ex) when (IsAuditUniqueViolation(ex))
        {
            db.ChangeTracker.Clear();
            return await FindReplayAsync<T>(actorId, action, requestId, fingerprint, ct)
                ?? Conflict<T>("IDEMPOTENCY_CONFLICT", "RequestId đã được sử dụng với dữ liệu khác.");
        }
        catch (Exception ex) when (IsTransient(ex))
        {
            return TemporaryFailure<T>();
        }
    }

    private static string ApplyVaccinationOverrideToSnapshot(
        string? rawSnapshot,
        IReadOnlyCollection<ChiTietDon> targetPets,
        IReadOnlyCollection<int> overriddenLineIds,
        bool yeuCau)
    {
        var root = ParseObjectOrEmpty(rawSnapshot);
        var overridesMap = root["dichVuTiemChung"] as JsonObject ?? new JsonObject();
        foreach (var lineId in overriddenLineIds)
            overridesMap[lineId.ToString()] = yeuCau;
        root["dichVuTiemChung"] = overridesMap;

        var rootLegacyRequired = root["yeuCauTiemChung"] is JsonValue legacyVal &&
            legacyVal.TryGetValue<bool>(out var legacyBool) && legacyBool;

        var petsArray = root["thuCung"] as JsonArray ?? new JsonArray();
        root["thuCung"] = petsArray;

        foreach (var pet in targetPets)
        {
            var entry = petsArray.OfType<JsonObject>()
                .FirstOrDefault(obj => obj["maChiTietDon"] is JsonValue v && v.TryGetValue<int>(out var id) && id == pet.Id);

            // Immutable baseline: frozen on the first override so later toggles cannot drift from the booking-time policy.
            bool existingPetRequired;
            if (entry?["yeuCauTiemChungGoc"] is JsonValue gocVal && gocVal.TryGetValue<bool>(out var gocBool))
            {
                existingPetRequired = gocBool;
            }
            else
            {
                existingPetRequired = entry?["yeuCauTiemChung"] is JsonValue petVal && petVal.TryGetValue<bool>(out var petBool)
                    ? petBool
                    : rootLegacyRequired;
                if (entry is not null)
                    entry["yeuCauTiemChungGoc"] = existingPetRequired;
            }

            var activeLines = pet.DichVuTrongDonChiTietDonItems
                .Where(line => line.TrangThai != OrderServiceState.HUY)
                .ToArray();

            var anyExplicitTrue = false;
            var allExplicitFalse = activeLines.Length > 0;
            foreach (var line in activeLines)
            {
                if (overridesMap[line.Id.ToString()] is JsonValue val && val.TryGetValue<bool>(out var overridden))
                {
                    if (overridden)
                    {
                        anyExplicitTrue = true;
                        allExplicitFalse = false;
                        break;
                    }
                }
                else
                {
                    allExplicitFalse = false;
                }
            }

            var effectiveRequired = anyExplicitTrue || (!allExplicitFalse && existingPetRequired);

            if (entry is null)
            {
                entry = new JsonObject
                {
                    ["maChiTietDon"] = pet.Id,
                    ["yeuCauTiemChung"] = effectiveRequired,
                    ["yeuCauTiemChungGoc"] = existingPetRequired
                };
                petsArray.Add(entry);
            }
            else
            {
                entry["yeuCauTiemChung"] = effectiveRequired;
            }
        }

        return root.ToJsonString(JsonOptions);
    }

    private static BookingResponse WithoutQr(BookingResponse response) =>
        response.HoaDon is null ? response : response with { HoaDon = response.HoaDon with { Qr = null } };

    private static JsonObject ParseObjectOrEmpty(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return new JsonObject();
        try
        {
            return JsonNode.Parse(raw) as JsonObject ?? new JsonObject();
        }
        catch (JsonException)
        {
            return new JsonObject();
        }
    }

    private static JsonNode? ParseJsonNode(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;
        try
        {
            return JsonNode.Parse(raw);
        }
        catch (JsonException)
        {
            return JsonValue.Create(raw);
        }
    }

    private async Task AcquireAdvisoryLockAsync(string lockKey, CancellationToken ct)
    {
        if (!db.Database.IsRelational())
            return;

        var numericKey = BinaryPrimitives.ReadInt64BigEndian(SHA256.HashData(Encoding.UTF8.GetBytes(lockKey)));
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({numericKey})", ct);
    }

    private Task<NhanVien?> FindActorAsync(int actorId, string permission, CancellationToken ct) =>
        db.NhanVienSet.AsNoTracking().SingleOrDefaultAsync(x => x.Id == actorId && x.IsActive &&
            x.NhanVienQuyenNhanVienItems.Any(g => g.MaQuyen == permission), ct);

    private async Task<AdminOpResult<T>?> FindReplayAsync<T>(
        int actorId, string action, Guid requestId, string fingerprint, CancellationToken ct)
    {
        var audit = await db.AuditLogSet.AsNoTracking().SingleOrDefaultAsync(
            a => a.ActorId == actorId && a.HanhDong == action && a.RequestId == requestId, ct);
        if (audit is null)
            return null;

        if (audit.Fingerprint == fingerprint && audit.KetQua is not null &&
            JsonSerializer.Deserialize<T>(audit.KetQua, JsonOptions) is { } cached)
        {
            return new AdminOpResult<T>(StatusCodes.Status200OK, cached, "Yêu cầu đã được thực hiện.");
        }

        return Conflict<T>("IDEMPOTENCY_CONFLICT", "RequestId đã được sử dụng với dữ liệu khác.");
    }

    private static string ComputeFingerprint(object payload) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload, JsonOptions))));

    private static string TruncateTraceId(string traceId) => traceId[..Math.Min(40, traceId.Length)];

    private static bool IsAuditUniqueViolation(DbUpdateException ex) =>
        ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: AuditUniqueIndex };

    private static bool IsTransient(Exception ex) =>
        ex is NpgsqlException { IsTransient: true } || ex.InnerException is NpgsqlException { IsTransient: true };

    private static AdminOpResult<T> Forbidden<T>(string message) =>
        new(StatusCodes.Status403Forbidden, ErrorCode: "FORBIDDEN", Message: message);

    private static AdminOpResult<T> NotFound<T>(string message) =>
        new(StatusCodes.Status404NotFound, ErrorCode: "NOT_FOUND", Message: message);

    private static AdminOpResult<T> Validation<T>(string field, string message) =>
        new(StatusCodes.Status400BadRequest, ErrorCode: "VALIDATION_FAILED", Message: "Dữ liệu không hợp lệ.",
            Errors: [new() { Field = field, Message = message }]);

    private static AdminOpResult<T> Conflict<T>(string errorCode, string message) =>
        new(StatusCodes.Status409Conflict, ErrorCode: errorCode, Message: message);

    private static AdminOpResult<T> TemporaryFailure<T>() =>
        new(StatusCodes.Status503ServiceUnavailable, ErrorCode: "TEMPORARY_FAILURE",
            Message: "Hệ thống đang bận, vui lòng thử lại.");
}
