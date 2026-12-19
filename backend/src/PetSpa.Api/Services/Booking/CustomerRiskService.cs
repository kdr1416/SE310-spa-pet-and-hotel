using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using PetSpa.Api.Data;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Booking;
using PetSpa.Core.DTOs.Reporting;
using PetSpa.Core.Entities.Booking;
using PetSpa.Core.Entities.Identity;
using PetSpa.Core.Enums;

namespace PetSpa.Api.Services.Booking;

public sealed class CustomerRiskService(PetSpaDbContext db, TimeProvider clock)
{
    private const string ManagePermission = "CUSTOMER_RISK_MANAGE";
    private const string AuditAction = "CUSTOMER_RISK_SET";
    private const string ThresholdConfigKey = "CUSTOMER_RISK_THRESHOLD";
    private const int DefaultThreshold = 2;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static readonly TimeZoneInfo BusinessTimeZone = FindBusinessTimeZone();

    private static int RiskRank(CustomerRiskLevel level) => level switch
    {
        CustomerRiskLevel.BLOCKED => 2,
        CustomerRiskLevel.WARNING => 1,
        _ => 0
    };

    private static int BadgeRank(CustomerRiskBadgeDto badge) => badge.Muc switch
    {
        nameof(CustomerRiskLevel.BLOCKED) => 2,
        nameof(CustomerRiskLevel.WARNING) => 1,
        _ => 0
    };

    public static CustomerRiskBadgeDto? ToBadge(KhachHang? customer) =>
        customer is null || customer.DeletedAt != null || customer.MucCanhBao == CustomerRiskLevel.NONE
            ? null
            : new CustomerRiskBadgeDto(customer.MucCanhBao.ToString(), customer.LyDoCanhBao);

    public static async Task<Dictionary<string, CustomerRiskBadgeDto>> ResolveBadgesByPhonesAsync(
        PetSpaDbContext db, IEnumerable<string?> phones, CancellationToken cancellationToken)
    {
        var phoneList = phones
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => p!)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (phoneList.Count == 0)
            return new Dictionary<string, CustomerRiskBadgeDto>(StringComparer.Ordinal);

        var rows = await db.KhachHangSet.AsNoTracking()
            .Where(k => k.DeletedAt == null
                && k.MucCanhBao != CustomerRiskLevel.NONE
                && phoneList.Contains(k.SoDienThoai))
            .Select(k => new { k.Id, k.SoDienThoai, k.MucCanhBao, k.LyDoCanhBao, k.CanhBaoAt })
            .ToListAsync(cancellationToken);

        var result = new Dictionary<string, CustomerRiskBadgeDto>(StringComparer.Ordinal);
        foreach (var group in rows.GroupBy(r => r.SoDienThoai, StringComparer.Ordinal))
        {
            var winner = group
                .OrderByDescending(r => RiskRank(r.MucCanhBao))
                .ThenByDescending(r => r.CanhBaoAt.HasValue)
                .ThenByDescending(r => r.CanhBaoAt)
                .ThenBy(r => r.Id)
                .First();
            result[group.Key] = new CustomerRiskBadgeDto(winner.MucCanhBao.ToString(), winner.LyDoCanhBao);
        }

        return result;
    }

    public static CustomerRiskBadgeDto? PickBadge(
        string? primaryPhone,
        string? secondaryPhone,
        KhachHang? fallbackCustomer,
        IReadOnlyDictionary<string, CustomerRiskBadgeDto> resolvedByPhone)
    {
        var hasPrimary = !string.IsNullOrWhiteSpace(primaryPhone);
        var hasSecondary = !string.IsNullOrWhiteSpace(secondaryPhone);

        if (!hasPrimary && !hasSecondary)
            return ToBadge(fallbackCustomer);

        CustomerRiskBadgeDto? primaryBadge = hasPrimary && resolvedByPhone.TryGetValue(primaryPhone!, out var pb) ? pb : null;
        CustomerRiskBadgeDto? secondaryBadge = hasSecondary && resolvedByPhone.TryGetValue(secondaryPhone!, out var sb) ? sb : null;

        if (primaryBadge is null)
            return secondaryBadge;
        if (secondaryBadge is null)
            return primaryBadge;

        return BadgeRank(secondaryBadge) > BadgeRank(primaryBadge) ? secondaryBadge : primaryBadge;
    }

    public static string MaskPhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
            return "****";

        var digits = new string(phone.Where(c => c is >= '0' and <= '9').ToArray());
        if (digits.Length == 11 && digits.StartsWith("84", StringComparison.Ordinal))
            digits = "0" + digits[2..];
        if (digits.Length < 9)
            return "****";

        return string.Concat(digits.AsSpan(0, 3), "****", digits.AsSpan(digits.Length - 3));
    }

    public async Task<ApiResponse<PageCustomerRiskItem>> ListAsync(
        string? loai, int page, int size, int actorId, string traceId, CancellationToken cancellationToken)
    {
        try
        {
            if (await GetManageRoleAsync(actorId, cancellationToken) is null)
                return ApiResponse<PageCustomerRiskItem>.Fail(
                    "Nhân viên không có quyền quản lý cảnh báo khách hàng.", "FORBIDDEN", traceId: traceId);

            var filter = string.IsNullOrWhiteSpace(loai) ? "FLAGGED" : loai.Trim().ToUpperInvariant();
            var errors = new List<ApiErrorItem>();
            if (filter is not ("FLAGGED" or "SUGGESTED"))
                errors.Add(new ApiErrorItem { Field = "loai", Message = "Loại lọc phải là FLAGGED hoặc SUGGESTED." });
            if (page < 1)
                errors.Add(new ApiErrorItem { Field = "page", Message = "Số trang phải lớn hơn hoặc bằng 1." });
            if (size is < 1 or > 100)
                errors.Add(new ApiErrorItem { Field = "size", Message = "Kích thước trang phải trong khoảng 1 đến 100." });

            if (errors.Count > 0)
                return ApiResponse<PageCustomerRiskItem>.Fail("Tham số truy vấn không hợp lệ.", "VALIDATION_FAILED", errors, traceId);

            var offset = (page - 1L) * size;

            if (filter == "FLAGGED")
            {
                var flaggedRows = await db.KhachHangSet.AsNoTracking()
                    .Where(k => k.DeletedAt == null && k.MucCanhBao != CustomerRiskLevel.NONE)
                    .Select(k => new RiskRowProjection(k.Id, k.HoTen, k.SoDienThoai, k.MucCanhBao, k.LyDoCanhBao, k.CanhBaoAt))
                    .ToListAsync(cancellationToken);

                var representatives = flaggedRows
                    .GroupBy(k => !string.IsNullOrWhiteSpace(k.SoDienThoai) ? $"P:{k.SoDienThoai}" : $"ID:{k.Id}", StringComparer.Ordinal)
                    .Select(g => g
                        .OrderByDescending(k => RiskRank(k.MucCanhBao))
                        .ThenByDescending(k => k.CanhBaoAt.HasValue)
                        .ThenByDescending(k => k.CanhBaoAt)
                        .ThenBy(k => k.Id)
                        .First())
                    .OrderBy(k => k.Id)
                    .ToList();

                var total = representatives.Count;
                if (offset >= total)
                    return ApiResponse<PageCustomerRiskItem>.Ok(new PageCustomerRiskItem([], page, size, total));

                var matched = representatives.Skip((int)offset).Take(size).ToList();
                var pagePhones = matched
                    .Where(k => !string.IsNullOrWhiteSpace(k.SoDienThoai))
                    .Select(k => k.SoDienThoai)
                    .Distinct(StringComparer.Ordinal)
                    .ToList();

                var statsByPhone = await Load90DayViolationsByPhoneAsync(db, clock, pagePhones, cancellationToken);
                var items = matched.Select(k =>
                {
                    var counts = !string.IsNullOrWhiteSpace(k.SoDienThoai) && statsByPhone.TryGetValue(k.SoDienThoai, out var c)
                        ? c
                        : default;
                    return ToItem(k, counts.NoShow90, counts.LateCancel90);
                }).ToList();

                return ApiResponse<PageCustomerRiskItem>.Ok(new PageCustomerRiskItem(items, page, size, total));
            }
            else
            {
                var threshold = await GetThresholdAsync(db, cancellationToken);
                var statsByPhone = await Load90DayViolationsByPhoneAsync(db, clock, null, cancellationToken);

                var flaggedPhones = (await db.KhachHangSet.AsNoTracking()
                    .Where(k => k.DeletedAt == null
                        && k.MucCanhBao != CustomerRiskLevel.NONE
                        && !string.IsNullOrWhiteSpace(k.SoDienThoai))
                    .Select(k => k.SoDienThoai)
                    .Distinct()
                    .ToListAsync(cancellationToken))
                    .ToHashSet(StringComparer.Ordinal);

                var suggestedPhones = statsByPhone
                    .Where(pair => pair.Value.NoShow90 + pair.Value.LateCancel90 >= threshold
                        && !flaggedPhones.Contains(pair.Key))
                    .Select(pair => pair.Key)
                    .ToList();

                if (suggestedPhones.Count == 0)
                    return ApiResponse<PageCustomerRiskItem>.Ok(new PageCustomerRiskItem([], page, size, 0));

                var candidateRows = await db.KhachHangSet.AsNoTracking()
                    .Where(k => k.DeletedAt == null && suggestedPhones.Contains(k.SoDienThoai))
                    .Select(k => new RiskRowProjection(k.Id, k.HoTen, k.SoDienThoai, k.MucCanhBao, k.LyDoCanhBao, k.CanhBaoAt))
                    .ToListAsync(cancellationToken);

                var representatives = candidateRows
                    .GroupBy(k => k.SoDienThoai, StringComparer.Ordinal)
                    .Select(g => g.OrderBy(k => k.Id).First())
                    .OrderBy(k => k.Id)
                    .ToList();

                var total = representatives.Count;
                if (offset >= total)
                    return ApiResponse<PageCustomerRiskItem>.Ok(new PageCustomerRiskItem([], page, size, total));

                var matched = representatives.Skip((int)offset).Take(size).ToList();
                var items = matched.Select(k =>
                {
                    statsByPhone.TryGetValue(k.SoDienThoai, out var counts);
                    return ToItem(k, counts.NoShow90, counts.LateCancel90);
                }).ToList();

                return ApiResponse<PageCustomerRiskItem>.Ok(new PageCustomerRiskItem(items, page, size, total));
            }
        }
        catch (NpgsqlException exception) when (exception.IsTransient)
        {
            return ApiResponse<PageCustomerRiskItem>.Fail(
                "Hệ thống đang bận, vui lòng thử lại.", "TEMPORARY_FAILURE", traceId: traceId);
        }
    }

    public async Task<ApiResponse<CustomerRiskItemDto>> UpdateFlagAsync(
        int customerId, CustomerRiskFlagUpdateRequest request, int actorId, string traceId, CancellationToken cancellationToken)
    {
        if (customerId <= 0)
            return ApiResponse<CustomerRiskItemDto>.Fail("Không tìm thấy khách hàng.", "NOT_FOUND", traceId: traceId);

        if (request.RequestId == Guid.Empty)
            return ApiResponse<CustomerRiskItemDto>.Fail(
                "Mã yêu cầu không hợp lệ.",
                "VALIDATION_FAILED",
                [new ApiErrorItem { Field = "requestId", Message = "RequestId không được rỗng." }],
                traceId);

        if (!Enum.TryParse<CustomerRiskLevel>(request.Muc, out var targetLevel))
            return ApiResponse<CustomerRiskItemDto>.Fail(
                "Mức cảnh báo không hợp lệ.",
                "VALIDATION_FAILED",
                [new ApiErrorItem { Field = "muc", Message = "Mức cảnh báo phải là NONE, WARNING hoặc BLOCKED." }],
                traceId);

        var trimmedReason = request.LyDo?.Trim() ?? string.Empty;
        if (trimmedReason.Length == 0 || trimmedReason.Length > 500)
            return ApiResponse<CustomerRiskItemDto>.Fail(
                "Lý do cảnh báo không hợp lệ.",
                "VALIDATION_FAILED",
                [new ApiErrorItem { Field = "lyDo", Message = "Lý do cảnh báo phải từ 1 đến 500 ký tự." }],
                traceId);

        var fingerprint = ComputeFingerprint(customerId, targetLevel, trimmedReason);

        try
        {
            await using var transaction = db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync(cancellationToken)
                : null;

            if (db.Database.IsRelational())
            {
                var key = BinaryPrimitives.ReadInt64BigEndian(SHA256.HashData(
                    Encoding.UTF8.GetBytes($"customer-risk:{actorId}:{AuditAction}:{request.RequestId:N}")));
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({key})", cancellationToken);
            }

            var actorRole = await GetManageRoleAsync(actorId, cancellationToken);
            if (actorRole is null)
            {
                if (transaction is not null)
                    await transaction.RollbackAsync(cancellationToken);
                return ApiResponse<CustomerRiskItemDto>.Fail(
                    "Nhân viên không có quyền quản lý cảnh báo khách hàng.", "FORBIDDEN", traceId: traceId);
            }

            var replay = await db.AuditLogSet.AsNoTracking().SingleOrDefaultAsync(
                audit => audit.ActorId == actorId && audit.HanhDong == AuditAction && audit.RequestId == request.RequestId,
                cancellationToken);

            if (replay is not null)
            {
                if (transaction is not null)
                    await transaction.RollbackAsync(cancellationToken);
                return replay.Fingerprint == fingerprint
                    ? ApiResponse<CustomerRiskItemDto>.Ok(JsonSerializer.Deserialize<CustomerRiskItemDto>(replay.KetQua!, JsonOptions)!)
                    : ApiResponse<CustomerRiskItemDto>.Fail(
                        "RequestId đã được sử dụng với dữ liệu khác.", "IDEMPOTENCY_CONFLICT", traceId: traceId);
            }

            if (db.Database.IsRelational())
            {
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"""
                    SELECT id FROM khach_hang
                    WHERE deleted_at IS NULL
                      AND (id = {customerId}
                           OR (btrim(so_dien_thoai) <> ''
                               AND so_dien_thoai = (SELECT t.so_dien_thoai FROM khach_hang t WHERE t.id = {customerId} AND t.deleted_at IS NULL)))
                    ORDER BY id FOR UPDATE
                    """,
                    cancellationToken);
            }

            var target = await db.KhachHangSet.SingleOrDefaultAsync(
                k => k.Id == customerId && k.DeletedAt == null, cancellationToken);
            if (target is null)
            {
                if (transaction is not null)
                    await transaction.RollbackAsync(cancellationToken);
                return ApiResponse<CustomerRiskItemDto>.Fail("Không tìm thấy khách hàng.", "NOT_FOUND", traceId: traceId);
            }

            var hasPhone = !string.IsNullOrWhiteSpace(target.SoDienThoai);
            var lockedRows = hasPhone
                ? await db.KhachHangSet
                    .Where(k => k.DeletedAt == null && k.SoDienThoai == target.SoDienThoai)
                    .OrderBy(k => k.Id)
                    .ToListAsync(cancellationToken)
                : [target];

            var beforeRow = lockedRows
                .OrderByDescending(k => RiskRank(k.MucCanhBao))
                .ThenByDescending(k => k.CanhBaoAt.HasValue)
                .ThenByDescending(k => k.CanhBaoAt)
                .ThenBy(k => k.Id)
                .First();

            var now = clock.GetUtcNow();
            var before = new
            {
                muc = beforeRow.MucCanhBao.ToString(),
                lyDo = beforeRow.LyDoCanhBao,
                canhBaoBoiId = beforeRow.CanhBaoBoiId,
                canhBaoAt = beforeRow.CanhBaoAt
            };

            foreach (var row in lockedRows)
            {
                row.MucCanhBao = targetLevel;
                row.LyDoCanhBao = trimmedReason;
                row.CanhBaoBoiId = actorId;
                row.CanhBaoAt = now;
                row.UpdatedAt = now;
            }

            var after = new
            {
                muc = target.MucCanhBao.ToString(),
                lyDo = target.LyDoCanhBao,
                canhBaoBoiId = target.CanhBaoBoiId,
                canhBaoAt = target.CanhBaoAt
            };

            var counts = default((int NoShow90, int LateCancel90));
            if (hasPhone)
            {
                var stats = await Load90DayViolationsByPhoneAsync(db, clock, [target.SoDienThoai], cancellationToken);
                stats.TryGetValue(target.SoDienThoai, out counts);
            }

            var dto = ToItem(target, counts.NoShow90, counts.LateCancel90);

            db.AuditLogSet.Add(new AuditLog
            {
                ActorId = actorId,
                ActorLoai = actorRole.Value.ToString(),
                HanhDong = AuditAction,
                LoaiDoiTuong = "KhachHang",
                DoiTuongId = customerId,
                RequestId = request.RequestId,
                Fingerprint = fingerprint,
                TraceId = traceId[..Math.Min(40, traceId.Length)],
                Truoc = JsonSerializer.Serialize(before, JsonOptions),
                Sau = JsonSerializer.Serialize(after, JsonOptions),
                KetQua = JsonSerializer.Serialize(dto, JsonOptions),
                CreatedAt = now
            });

            await db.SaveChangesAsync(cancellationToken);

            if (transaction is not null)
                await transaction.CommitAsync(cancellationToken);

            return ApiResponse<CustomerRiskItemDto>.Ok(dto, "Đã cập nhật trạng thái cảnh báo khách hàng.");
        }
        catch (NpgsqlException exception) when (exception.IsTransient)
        {
            return ApiResponse<CustomerRiskItemDto>.Fail(
                "Hệ thống đang bận, vui lòng thử lại.", "TEMPORARY_FAILURE", traceId: traceId);
        }
    }

    public static async Task<CustomerReportRisk> GetRiskSnapshotAsync(
        PetSpaDbContext db, TimeProvider clock, CancellationToken cancellationToken)
    {
        var flaggedRows = await db.KhachHangSet.AsNoTracking()
            .Where(k => k.DeletedAt == null && k.MucCanhBao != CustomerRiskLevel.NONE)
            .Select(k => new { k.Id, k.SoDienThoai, k.MucCanhBao, k.CanhBaoAt })
            .ToListAsync(cancellationToken);

        var representatives = flaggedRows
            .GroupBy(k => !string.IsNullOrWhiteSpace(k.SoDienThoai) ? $"P:{k.SoDienThoai}" : $"ID:{k.Id}", StringComparer.Ordinal)
            .Select(g => g
                .OrderByDescending(k => RiskRank(k.MucCanhBao))
                .ThenByDescending(k => k.CanhBaoAt.HasValue)
                .ThenByDescending(k => k.CanhBaoAt)
                .ThenBy(k => k.Id)
                .First())
            .ToList();

        var warning = representatives.Count(k => k.MucCanhBao == CustomerRiskLevel.WARNING);
        var blocked = representatives.Count(k => k.MucCanhBao == CustomerRiskLevel.BLOCKED);

        var flaggedPhones = flaggedRows
            .Where(k => !string.IsNullOrWhiteSpace(k.SoDienThoai))
            .Select(k => k.SoDienThoai)
            .ToHashSet(StringComparer.Ordinal);

        var threshold = await GetThresholdAsync(db, cancellationToken);
        var statsByPhone = await Load90DayViolationsByPhoneAsync(db, clock, null, cancellationToken);
        var suggestedCount = statsByPhone.Count(pair =>
            pair.Value.NoShow90 + pair.Value.LateCancel90 >= threshold
            && !flaggedPhones.Contains(pair.Key));

        return new CustomerReportRisk(warning, blocked, suggestedCount);
    }

    private static async Task<int> GetThresholdAsync(PetSpaDbContext db, CancellationToken cancellationToken)
    {
        var raw = await db.CauHinhHeThongSet.AsNoTracking()
            .Where(c => c.Khoa == ThresholdConfigKey)
            .Select(c => c.GiaTri)
            .SingleOrDefaultAsync(cancellationToken);

        return int.TryParse(raw, out var parsed) && parsed >= 1 ? parsed : DefaultThreshold;
    }

    private static async Task<Dictionary<string, (int NoShow90, int LateCancel90)>> Load90DayViolationsByPhoneAsync(
        PetSpaDbContext db, TimeProvider clock, IReadOnlyCollection<string>? phoneFilter, CancellationToken cancellationToken)
    {
        if (phoneFilter is { Count: 0 })
            return new Dictionary<string, (int NoShow90, int LateCancel90)>(StringComparer.Ordinal);

        var now = clock.GetUtcNow();
        var todayHcm = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, BusinessTimeZone).DateTime);
        var cutoffDay = todayHcm.AddDays(-89);

        var query = db.DonDatLichSet.AsNoTracking()
            .Where(b => b.TrangThai == BookingState.CANCELLED
                && b.KhachHang.DeletedAt == null
                && !string.IsNullOrWhiteSpace(b.KhachHang.SoDienThoai)
                && b.KhungGio.Ngay >= cutoffDay
                && ((b.LoaiHuy == CancellationType.NO_SHOW && b.KhungGio.Ngay <= todayHcm)
                    || (b.LoaiHuy == CancellationType.CUSTOMER_CANCELLED && b.HuyAt != null && b.HuyAt <= now)));

        if (phoneFilter is not null)
            query = query.Where(b => phoneFilter.Contains(b.KhachHang.SoDienThoai));

        var rows = await query
            .Select(b => new { Phone = b.KhachHang.SoDienThoai, b.LoaiHuy, b.BatDauDuKien, b.HuyAt })
            .ToListAsync(cancellationToken);

        var stats = new Dictionary<string, (int NoShow90, int LateCancel90)>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            stats.TryGetValue(row.Phone, out var current);
            if (row.LoaiHuy == CancellationType.NO_SHOW)
            {
                stats[row.Phone] = (current.NoShow90 + 1, current.LateCancel90);
            }
            else if (row.HuyAt.HasValue && (row.BatDauDuKien - row.HuyAt.Value) < TimeSpan.FromHours(24))
            {
                stats[row.Phone] = (current.NoShow90, current.LateCancel90 + 1);
            }
        }

        return stats;
    }

    private Task<Role?> GetManageRoleAsync(int actorId, CancellationToken cancellationToken) =>
        db.NhanVienSet.AsNoTracking()
            .Where(e => e.Id == actorId && e.IsActive
                && e.NhanVienQuyenNhanVienItems.Any(p => p.MaQuyen == ManagePermission))
            .Select(e => (Role?)e.VaiTro)
            .SingleOrDefaultAsync(cancellationToken);

    private sealed record RiskRowProjection(
        int Id,
        string HoTen,
        string SoDienThoai,
        CustomerRiskLevel MucCanhBao,
        string? LyDoCanhBao,
        DateTimeOffset? CanhBaoAt);

    private static CustomerRiskItemDto ToItem(KhachHang customer, int noShow90, int lateCancel90) =>
        new(
            customer.Id,
            customer.HoTen,
            MaskPhone(customer.SoDienThoai),
            customer.MucCanhBao.ToString(),
            customer.LyDoCanhBao,
            customer.CanhBaoAt,
            noShow90,
            lateCancel90);

    private static CustomerRiskItemDto ToItem(RiskRowProjection customer, int noShow90, int lateCancel90) =>
        new(
            customer.Id,
            customer.HoTen,
            MaskPhone(customer.SoDienThoai),
            customer.MucCanhBao.ToString(),
            customer.LyDoCanhBao,
            customer.CanhBaoAt,
            noShow90,
            lateCancel90);

    private static string ComputeFingerprint(int customerId, CustomerRiskLevel muc, string lyDo) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            new { customerId, Muc = muc.ToString(), LyDo = lyDo }, JsonOptions)));

    private static TimeZoneInfo FindBusinessTimeZone()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh"); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.FindSystemTimeZoneById("SE Asia Standard Time"); }
    }
}
