using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Net.Http.Headers;

using Microsoft.EntityFrameworkCore;
using Npgsql;
using PetSpa.Api.Data;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Identity;
using PetSpa.Core.Entities.Identity;
using PetSpa.Core.Enums;

namespace PetSpa.Api.Services.Identity;

public sealed record EmployeeResult<T>(int StatusCode, T? Data = default, string Message = "", string? ErrorCode = null,
    List<ApiErrorItem>? Errors = null, string? ETag = null) where T : class;

public sealed class EmployeePermissionService(PetSpaDbContext db, TimeProvider clock)
{
    public Task<bool> CanManageAsync(int actorId, CancellationToken ct) => db.NhanVienSet.AsNoTracking().AnyAsync(e =>
        e.Id == actorId && e.IsActive && e.VaiTro == Role.ADMIN &&
        e.NhanVienQuyenNhanVienItems.Any(g => g.MaQuyen == "PERMISSION_MANAGE"), ct);

    public Task<EmployeeResult<PageEmployee>> ListAsync(int actorId, int? trang, int? kichThuocTrang, CancellationToken ct) => RunAsync(async () =>
    {
        if (!await CanManageAsync(actorId, ct)) return Forbidden<PageEmployee>();
        var page = trang ?? 1; var size = kichThuocTrang ?? 20;
        if (page < 1) return Validation<PageEmployee>("trang", "Trang phải từ 1.");
        if (size is < 1 or > 100) return Validation<PageEmployee>("kichThuocTrang", "Kích thước trang phải từ 1 đến 100.");
        if ((long)(page - 1) * size > int.MaxValue) return Validation<PageEmployee>("trang", "Trang vượt phạm vi hỗ trợ.");
        var count = await db.NhanVienSet.CountAsync(ct);
        var employees = await Snapshots().OrderBy(e => e.Id).Skip((page - 1) * size).Take(size).ToListAsync(ct);
        return new(200, new PageEmployee(employees.Select(Project).ToArray(), page, size, count), "Đã tải danh sách nhân viên.");
    });

    public Task<EmployeeResult<Employee>> GetAsync(int actorId, int targetId, CancellationToken ct) => RunAsync(async () =>
    {
        if (!await CanManageAsync(actorId, ct)) return Forbidden<Employee>();
        if (targetId <= 0) return Validation<Employee>("id", "ID phải lớn hơn 0.");
        var employee = await Snapshots().SingleOrDefaultAsync(e => e.Id == targetId, ct);
        return employee is null ? Missing() : new(200, Project(employee), ETag: EmployeeVersion.Compute(employee));
    });

    public Task<EmployeeResult<IReadOnlyList<PermissionItem>>> GetPermissionsAsync(int actorId, CancellationToken ct) => RunAsync<IReadOnlyList<PermissionItem>>(async () =>
    {
        if (!await CanManageAsync(actorId, ct)) return Forbidden<IReadOnlyList<PermissionItem>>();
        var catalog = await db.QuyenSet.AsNoTracking().Select(p => new { p.MaQuyen, p.TenQuyen }).ToListAsync(ct);
        return new(200, catalog.OrderBy(p => p.MaQuyen, StringComparer.Ordinal)
            .Select(p => new PermissionItem(p.MaQuyen, p.TenQuyen, EmployeePermissionPolicy.IsAdminOnly(p.MaQuyen))).ToArray());
    });

    public Task<EmployeeResult<Employee>> MeAsync(int actorId, CancellationToken ct) => RunAsync<Employee>(async () =>
    {
        var employee = await Snapshots().SingleOrDefaultAsync(e => e.Id == actorId && e.IsActive, ct);
        return employee is null ? new(401, ErrorCode: "UNAUTHENTICATED", Message: "Phiên đăng nhập không còn hợp lệ.") : new(200, Project(employee));
    });

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private sealed record MutationSnapshot(Employee Employee, string Etag);

    public Task<EmployeeResult<Employee>> SetRoleAsync(int actorId, int targetId, RoleWriteRequest request,
        string? ifMatch, string traceId, CancellationToken ct) => RunAsync<Employee>(async () =>
    {
        if (!await CanManageAsync(actorId, ct)) return Forbidden<Employee>();
        var invalid = ValidateCommand(request);
        if (invalid is not null) return invalid;
        var desiredRole = request.VaiTro == "ADMIN" ? Role.ADMIN : Role.STAFF;
        return await ExecuteMutationAsync(actorId, targetId, request.RequestId, "EMPLOYEE_ROLE_SET",
            new { request.VaiTro }, request.LyDo.Trim(), ifMatch, traceId, (employee, _, _) =>
            {
                if (employee.VaiTro == Role.ADMIN && desiredRole == Role.STAFF &&
                    employee.NhanVienQuyenNhanVienItems.Any(g => EmployeePermissionPolicy.IsAdminOnly(g.MaQuyen)))
                    return Task.FromResult<EmployeeResult<Employee>?>(Conflict("Gỡ các quyền chỉ dành cho Admin trước khi hạ role."));
                employee.VaiTro = desiredRole;
                return Task.FromResult<EmployeeResult<Employee>?>(null);
            }, ct);
    });

    public Task<EmployeeResult<Employee>> SetPermissionsAsync(int actorId, int targetId, PermissionsWriteRequest request,
        string? ifMatch, string traceId, CancellationToken ct) => RunAsync<Employee>(async () =>
    {
        if (!await CanManageAsync(actorId, ct)) return Forbidden<Employee>();
        var invalid = ValidateCommand(request);
        if (invalid is not null) return invalid;
        var originalCodes = request.Quyen.ToArray();
        var desired = originalCodes.Order(StringComparer.Ordinal).ToArray();
        for (var attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                return await ExecuteMutationAsync(actorId, targetId, request.RequestId, "EMPLOYEE_PERMISSIONS_SET",
                    new { Quyen = desired }, request.LyDo.Trim(), ifMatch, traceId, async (employee, now, token) =>
                    {
                        var catalog = (await db.QuyenSet.AsNoTracking().Select(p => p.MaQuyen).ToListAsync(token)).ToHashSet(StringComparer.Ordinal);
                        if (originalCodes.Length > catalog.Count) return Validation<Employee>("quyen", "Số mã quyền vượt quá danh mục hiện có.");
                        for (var index = 0; index < originalCodes.Length; index++)
                            if (!catalog.Contains(originalCodes[index])) return Validation<Employee>($"quyen[{index}]", "Mã quyền không tồn tại.");
                        // P1-03: STAFF không được cấp MỚI quyền Admin-only; grant legacy đang có vẫn được giữ hoặc gỡ.
                        if (employee.VaiTro == Role.STAFF)
                        {
                            var held = employee.NhanVienQuyenNhanVienItems.Select(g => g.MaQuyen).ToHashSet(StringComparer.Ordinal);
                            if (desired.Any(code => EmployeePermissionPolicy.IsAdminOnly(code) && !held.Contains(code)))
                                return Forbidden<Employee>();
                        }
                        if (employee.NhanVienQuyenNhanVienItems.Any(g => g.MaQuyen == "CARE_UPDATE") && !desired.Contains("CARE_UPDATE", StringComparer.Ordinal))
                        {
                            var version = EmployeeVersion.Compute(employee);
                            var guard = await new EmployeeCareGrantGuard(db, clock).CheckRemovalAsync(employee.Id, now, token);
                            if (!await CanManageAsync(actorId, token)) return Forbidden<Employee>();
                            var fresh = await Snapshots().SingleAsync(e => e.Id == targetId, token);
                            if (!fresh.IsActive) return Conflict("Không được đổi quyền của nhân viên đã khóa.");
                            if (EmployeeVersion.Compute(fresh) != version)
                                return new(412, ErrorCode: "PRECONDITION_FAILED", Message: "Hồ sơ đã thay đổi trong khi chờ xử lý. Vui lòng tải lại.");
                            if (guard is not null) return guard;
                        }
                        now = clock.GetUtcNow();
                        foreach (var grant in employee.NhanVienQuyenNhanVienItems.Where(g => !desired.Contains(g.MaQuyen, StringComparer.Ordinal)).ToArray())
                        {
                            employee.NhanVienQuyenNhanVienItems.Remove(grant); db.NhanVienQuyenSet.Remove(grant);
                        }
                        var retained = employee.NhanVienQuyenNhanVienItems.Select(g => g.MaQuyen).ToHashSet(StringComparer.Ordinal);
                        foreach (var code in desired.Where(code => !retained.Contains(code)))
                        {
                            var grant = new NhanVienQuyen { NhanVienId = employee.Id, MaQuyen = code, CapBoiId = actorId, CapAt = now, CreatedAt = now, UpdatedAt = now };
                            employee.NhanVienQuyenNhanVienItems.Add(grant); db.NhanVienQuyenSet.Add(grant);
                        }
                        return null;
                    }, ct);
            }
            catch (EmployeePermissionResourceChangedException) { db.ChangeTracker.Clear(); }
        }
        return Temporary<Employee>();
    });

    private async Task<EmployeeResult<Employee>> ExecuteMutationAsync(int actorId, int targetId, Guid requestId,
        string operation, object payload, string reason, string? ifMatch, string traceId,
        Func<NhanVien, DateTimeOffset, CancellationToken, Task<EmployeeResult<Employee>?>> apply, CancellationToken ct)
    {
        if (targetId <= 0) return Validation<Employee>("id", "ID phải lớn hơn 0.");
        if (string.IsNullOrWhiteSpace(ifMatch)) return new(428, ErrorCode: "PRECONDITION_REQUIRED", Message: "Cần tải hồ sơ mới và gửi If-Match.");
        if (!EntityTagHeaderValue.TryParse(ifMatch, out var parsed) || parsed.IsWeak || parsed.Tag.ToString() == "*")
            return Validation<Employee>("If-Match", "Cần đúng một strong ETag, không dùng wildcard hoặc weak ETag.");
        var expected = parsed.ToString();
        var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { operation, targetId, payload, reason, expected }, Json)));
        var replay = await FindReplayAsync(actorId, requestId, operation, targetId, fingerprint, ct);
        if (replay is not null) return replay;
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await EmployeePermissionLock.AcquireAsync(db, ct);
            if (!await CanManageAsync(actorId, ct)) return Forbidden<Employee>();
            replay = await FindReplayAsync(actorId, requestId, operation, targetId, fingerprint, ct);
            if (replay is not null) return replay;
            db.ChangeTracker.Clear();
            var target = await db.NhanVienSet.Include(e => e.NhanVienQuyenNhanVienItems).AsSingleQuery().SingleOrDefaultAsync(e => e.Id == targetId, ct);
            if (target is null) return Missing();
            if (targetId == actorId) return Forbidden<Employee>();
            if (!target.IsActive) return Conflict("Không được đổi role/quyền của nhân viên đã khóa.");
            if (!string.Equals(expected, EmployeeVersion.Compute(target), StringComparison.Ordinal))
                return new(412, ErrorCode: "PRECONDITION_FAILED", Message: "Hồ sơ đã thay đổi. Tải lại và xác nhận thay đổi trước khi lưu.");
            var before = JsonSerializer.Serialize(AuditState(target), Json);
            var wasManager = IsManager(target);
            var now = clock.GetUtcNow();
            var error = await apply(target, now, ct);
            if (error is not null) return error;
            if (!await CanManageAsync(actorId, ct)) return Forbidden<Employee>();
            now = clock.GetUtcNow();
            var managers = await db.NhanVienSet.AsNoTracking().CountAsync(e => e.IsActive && e.VaiTro == Role.ADMIN &&
                e.NhanVienQuyenNhanVienItems.Any(g => g.MaQuyen == "PERMISSION_MANAGE"), ct);
            if (managers - (wasManager ? 1 : 0) + (IsManager(target) ? 1 : 0) < 1)
                return Conflict("Phải còn ít nhất một Admin hoạt động có PERMISSION_MANAGE.");
            if (before != JsonSerializer.Serialize(AuditState(target), Json)) target.UpdatedAt = EmployeeVersion.NextUpdatedAt(target.UpdatedAt, now);
            await db.SaveChangesAsync(ct);
            var saved = await Snapshots().SingleAsync(e => e.Id == targetId, ct);
            var snapshot = new MutationSnapshot(Project(saved), EmployeeVersion.Compute(saved));
            db.AuditLogSet.Add(new AuditLog
            {
                ActorId = actorId, ActorLoai = "ADMIN", HanhDong = operation, LoaiDoiTuong = "NhanVien", DoiTuongId = targetId,
                LyDo = reason, RequestId = requestId, Fingerprint = fingerprint, TraceId = traceId[..Math.Min(40, traceId.Length)],
                Truoc = before, Sau = JsonSerializer.Serialize(AuditState(saved), Json),
                KetQua = JsonSerializer.Serialize(snapshot, Json), CreatedAt = now
            });
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(CancellationToken.None);
            return new(200, snapshot.Employee, "Đã cập nhật nhân viên.", ETag: snapshot.Etag);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "ix_audit_log_actor_id_hanh_dong_request_id" })
        {
            db.ChangeTracker.Clear();
            if (!await CanManageAsync(actorId, ct)) return Forbidden<Employee>();
            return await FindReplayAsync(actorId, requestId, operation, targetId, fingerprint, ct) ?? Temporary<Employee>();
        }
    }

    private async Task<EmployeeResult<Employee>?> FindReplayAsync(int actorId, Guid key, string action, int targetId, string fingerprint, CancellationToken ct)
    {
        var audit = await db.AuditLogSet.AsNoTracking().SingleOrDefaultAsync(a => a.ActorId == actorId && a.HanhDong == action && a.RequestId == key, ct);
        if (audit is null) return null;
        if (audit.DoiTuongId != targetId || audit.Fingerprint != fingerprint)
            return new(409, ErrorCode: "IDEMPOTENCY_CONFLICT", Message: "RequestId đã được dùng cho yêu cầu khác.");
        try
        {
            var saved = audit.KetQua is null ? null : JsonSerializer.Deserialize<MutationSnapshot>(audit.KetQua, Json);
            return saved is null ? Temporary<Employee>() : new(200, saved.Employee, "Yêu cầu đã được thực hiện.", ETag: saved.Etag);
        }
        catch (JsonException) { return Temporary<Employee>(); }
    }

    private static EmployeeResult<Employee>? ValidateCommand(object command)
    {
        var results = new List<ValidationResult>();
        if (Validator.TryValidateObject(command, new ValidationContext(command), results, true)) return null;
        return new(400, ErrorCode: "VALIDATION_FAILED", Message: "Dữ liệu không hợp lệ.", Errors: results.SelectMany(r =>
            (r.MemberNames.Any() ? r.MemberNames : ["body"]).Select(field => new ApiErrorItem { Field = JsonNamingPolicy.CamelCase.ConvertName(field), Message = r.ErrorMessage ?? "Dữ liệu không hợp lệ." })).ToList());
    }
    private static bool IsManager(NhanVien e) => e.IsActive && e.VaiTro == Role.ADMIN && e.NhanVienQuyenNhanVienItems.Any(g => g.MaQuyen == "PERMISSION_MANAGE");
    private static object AuditState(NhanVien employee) => new
    {
        Employee = Project(employee),
        Grants = employee.NhanVienQuyenNhanVienItems.OrderBy(g => g.MaQuyen, StringComparer.Ordinal)
            .Select(g => new { g.MaQuyen, g.CapBoiId, g.CapAt, g.CreatedAt, g.UpdatedAt }).ToArray()
    };
    private static EmployeeResult<Employee> Conflict(string message) => new(409, ErrorCode: "INVALID_TRANSITION", Message: message);

    private IQueryable<NhanVien> Snapshots() => db.NhanVienSet.AsNoTracking().Include(e => e.NhanVienQuyenNhanVienItems).AsSingleQuery();
    private static Employee Project(NhanVien e) => new()
    {
        MaNhanVien = e.Id, TenNhanVien = e.TenNhanVien, TenDangNhap = e.TenDangNhap,
        VaiTro = e.VaiTro.ToString(), DangHoatDong = e.IsActive,
        Quyen = e.NhanVienQuyenNhanVienItems.Select(g => g.MaQuyen).Order(StringComparer.Ordinal).ToList()
    };
    private static async Task<EmployeeResult<T>> RunAsync<T>(Func<Task<EmployeeResult<T>>> read) where T : class
    {
        try { return await read(); }
        catch (Exception e) when (IsTransient(e)) { return Temporary<T>(); }
    }
    internal static bool IsTransient(Exception e) => e is TimeoutException or NpgsqlException { IsTransient: true }
        || (e is InvalidOperationException or DbUpdateException) && e.InnerException is { } inner && IsTransient(inner);
    internal static EmployeeResult<T> Forbidden<T>() where T : class => new(403, ErrorCode: "FORBIDDEN", Message: "Bạn không có quyền quản lý quyền nhân viên.");
    internal static EmployeeResult<T> Temporary<T>() where T : class => new(503, ErrorCode: "TEMPORARY_FAILURE", Message: "Dịch vụ tạm thời không khả dụng. Vui lòng thử lại.");
    private static EmployeeResult<T> Validation<T>(string field, string message) where T : class => new(400, ErrorCode: "VALIDATION_FAILED", Message: "Dữ liệu không hợp lệ.", Errors: [new() { Field = field, Message = message }]);
    private static EmployeeResult<Employee> Missing() => new(404, ErrorCode: "NOT_FOUND", Message: "Không tìm thấy nhân viên.");
}
