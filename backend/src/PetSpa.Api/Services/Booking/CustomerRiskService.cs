using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using PetSpa.Api.Data;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Booking;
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

    public static CustomerRiskBadgeDto? ToBadge(KhachHang? customer) =>
        customer is null || customer.MucCanhBao == CustomerRiskLevel.NONE
            ? null
            : new CustomerRiskBadgeDto(customer.MucCanhBao.ToString(), customer.LyDoCanhBao);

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

            var threshold = await GetThresholdAsync(cancellationToken);
            var statsByCustomer = await Load90DayViolationsAsync(null, cancellationToken);

            var suggestedIds = statsByCustomer
                .Where(pair => pair.Value.NoShow90 + pair.Value.LateCancel90 >= threshold)
                .Select(pair => pair.Key)
                .ToHashSet();

            IQueryable<KhachHang> candidates = db.KhachHangSet.AsNoTracking().Where(k => k.DeletedAt == null);
            candidates = filter switch
            {
                "FLAGGED" => candidates.Where(k => k.MucCanhBao != CustomerRiskLevel.NONE),
                "SUGGESTED" => suggestedIds.Count == 0
                    ? candidates.Where(_ => false)
                    : candidates.Where(k => k.MucCanhBao == CustomerRiskLevel.NONE && suggestedIds.Contains(k.Id)),
                _ => throw new InvalidOperationException("Unexpected validated risk filter.")
            };

            var total = await candidates.CountAsync(cancellationToken);
            var offset = (page - 1L) * size;
            if (offset >= total)
                return ApiResponse<PageCustomerRiskItem>.Ok(new PageCustomerRiskItem([], page, size, total));

            var matched = await candidates
                .OrderBy(k => k.Id)
                .Skip((int)offset)
                .Take(size)
                .ToListAsync(cancellationToken);

            var items = matched.Select(k =>
            {
                statsByCustomer.TryGetValue(k.Id, out var counts);
                return ToItem(k, counts.NoShow90, counts.LateCancel90);
            }).ToList();

            return ApiResponse<PageCustomerRiskItem>.Ok(new PageCustomerRiskItem(items, page, size, total));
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

        if (!Enum.TryParse<CustomerRiskLevel>(request.Muc, out var targetLevel))
            return ApiResponse<CustomerRiskItemDto>.Fail(
                "Mức cảnh báo không hợp lệ.",
                "VALIDATION_FAILED",
                [new ApiErrorItem { Field = "muc", Message = "Mức cảnh báo phải là NONE, WARNING hoặc BLOCKED." }],
                traceId);

        var trimmedReason = request.LyDo.Trim();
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
                return ApiResponse<CustomerRiskItemDto>.Fail(
                    "Nhân viên không có quyền quản lý cảnh báo khách hàng.", "FORBIDDEN", traceId: traceId);

            var replay = await db.AuditLogSet.AsNoTracking().SingleOrDefaultAsync(
                audit => audit.ActorId == actorId && audit.HanhDong == AuditAction && audit.RequestId == request.RequestId,
                cancellationToken);

            if (replay is not null)
            {
                return replay.Fingerprint == fingerprint
                    ? ApiResponse<CustomerRiskItemDto>.Ok(JsonSerializer.Deserialize<CustomerRiskItemDto>(replay.KetQua!, JsonOptions)!)
                    : ApiResponse<CustomerRiskItemDto>.Fail(
                        "RequestId đã được sử dụng với dữ liệu khác.", "IDEMPOTENCY_CONFLICT", traceId: traceId);
            }

            if (db.Database.IsRelational())
            {
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT id FROM khach_hang WHERE id = {customerId} AND deleted_at IS NULL FOR UPDATE",
                    cancellationToken);
            }

            var customer = await db.KhachHangSet.SingleOrDefaultAsync(
                k => k.Id == customerId && k.DeletedAt == null, cancellationToken);
            if (customer is null)
                return ApiResponse<CustomerRiskItemDto>.Fail("Không tìm thấy khách hàng.", "NOT_FOUND", traceId: traceId);

            var now = clock.GetUtcNow();
            var before = new
            {
                muc = customer.MucCanhBao.ToString(),
                lyDo = customer.LyDoCanhBao,
                canhBaoBoiId = customer.CanhBaoBoiId,
                canhBaoAt = customer.CanhBaoAt
            };

            customer.MucCanhBao = targetLevel;
            customer.LyDoCanhBao = trimmedReason;
            customer.CanhBaoBoiId = actorId;
            customer.CanhBaoAt = now;
            customer.UpdatedAt = now;

            var after = new
            {
                muc = customer.MucCanhBao.ToString(),
                lyDo = customer.LyDoCanhBao,
                canhBaoBoiId = customer.CanhBaoBoiId,
                canhBaoAt = customer.CanhBaoAt
            };

            var stats = await Load90DayViolationsAsync(customer.Id, cancellationToken);
            stats.TryGetValue(customer.Id, out var counts);
            var dto = ToItem(customer, counts.NoShow90, counts.LateCancel90);

            db.AuditLogSet.Add(new AuditLog
            {
                ActorId = actorId,
                ActorLoai = actorRole.Value.ToString(),
                HanhDong = AuditAction,
                LoaiDoiTuong = "KhachHang",
                DoiTuongId = customer.Id,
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

    private async Task<int> GetThresholdAsync(CancellationToken cancellationToken)
    {
        var raw = await db.CauHinhHeThongSet.AsNoTracking()
            .Where(c => c.Khoa == ThresholdConfigKey)
            .Select(c => c.GiaTri)
            .SingleOrDefaultAsync(cancellationToken);

        return int.TryParse(raw, out var parsed) && parsed >= 1 ? parsed : DefaultThreshold;
    }

    private async Task<Dictionary<int, (int NoShow90, int LateCancel90)>> Load90DayViolationsAsync(
        int? customerId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var todayHcm = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, BusinessTimeZone).DateTime);
        var cutoffDay = todayHcm.AddDays(-89);

        var query = db.DonDatLichSet.AsNoTracking()
            .Where(b => b.TrangThai == BookingState.CANCELLED
                && b.KhungGio.Ngay >= cutoffDay
                && ((b.LoaiHuy == CancellationType.NO_SHOW && b.KhungGio.Ngay <= todayHcm)
                    || (b.LoaiHuy == CancellationType.CUSTOMER_CANCELLED && b.HuyAt != null && b.HuyAt <= now)));

        if (customerId.HasValue)
            query = query.Where(b => b.KhachHangId == customerId.Value);

        var rows = await query
            .Select(b => new { b.KhachHangId, b.LoaiHuy, b.BatDauDuKien, b.HuyAt })
            .ToListAsync(cancellationToken);

        var stats = new Dictionary<int, (int NoShow90, int LateCancel90)>();
        foreach (var row in rows)
        {
            stats.TryGetValue(row.KhachHangId, out var current);
            if (row.LoaiHuy == CancellationType.NO_SHOW)
            {
                stats[row.KhachHangId] = (current.NoShow90 + 1, current.LateCancel90);
            }
            else if (row.HuyAt.HasValue && (row.BatDauDuKien - row.HuyAt.Value) < TimeSpan.FromHours(24))
            {
                stats[row.KhachHangId] = (current.NoShow90, current.LateCancel90 + 1);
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

    private static string ComputeFingerprint(int customerId, CustomerRiskLevel muc, string lyDo) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            new { customerId, Muc = muc.ToString(), LyDo = lyDo }, JsonOptions)));

    private static TimeZoneInfo FindBusinessTimeZone()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh"); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.FindSystemTimeZoneById("SE Asia Standard Time"); }
    }
}
