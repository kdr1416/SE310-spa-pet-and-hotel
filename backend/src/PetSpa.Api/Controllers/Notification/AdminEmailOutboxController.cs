using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PetSpa.Api.Services.Notification;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Notification;

namespace PetSpa.Api.Controllers.Notification;

/// <summary>E65/E66 (S3-O1): xem và gửi lại email outbox. Quyền SYSTEM_CONFIG kiểm tra trong service (đọc DB).</summary>
[ApiController]
[Authorize]
public sealed class AdminEmailOutboxController(EmailOutboxAdminService outboxAdmin) : ControllerBase
{
    [HttpGet("/api/admin/email-outbox")]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        if (!TryActor(out var actorId)) return Unauthenticated();
        // Raw query values are read directly (not via model binding): a present-but-empty parameter must be
        // rejected rather than treated as "absent", and a repeated key (?trangThai=SENT&trangThai=DEAD) must
        // not silently collapse to its first value — repeats are joined with ',' (empty entries kept), which no
        // single-valued parameter accepts, so the service answers 400 on that field.
        string? Raw(string key) => Request.Query.TryGetValue(key, out var values) ? string.Join(",", values.ToArray()) : null;
        var unknown = Request.Query.Keys
            .Where(k => !EmailOutboxAdminService.KnownQueryKeys.Contains(k, StringComparer.OrdinalIgnoreCase)).ToList();
        var query = new EmailOutboxQuery(Raw("trangThai"), Raw("loai"), Raw("maDon"),
            Raw("tuNgay"), Raw("denNgay"), Raw("page"), Raw("size"));
        return Respond(await outboxAdmin.ListAsync(actorId, query, unknown, cancellationToken));
    }

    [HttpPost("/api/admin/email-outbox/{id}/retry")]
    public async Task<IActionResult> Retry(
        [FromRoute] string id, [FromBody] EmailOutboxRetryRequest request, CancellationToken cancellationToken)
    {
        if (!TryActor(out var actorId)) return Unauthenticated();
        // The route id stays a string so a malformed value cannot trigger model-binding 400 before the
        // SYSTEM_CONFIG check (contract: authorization precedes parameter validation). Unparsable → 0,
        // which the service rejects with 400 on field "id" only after authorization succeeds.
        var parsedId = int.TryParse(id, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : 0;
        return Respond(await outboxAdmin.RetryAsync(actorId, parsedId, request, HttpContext.TraceIdentifier, cancellationToken));
    }

    private bool TryActor(out int id) => int.TryParse(User.FindFirst("id")?.Value, out id) && id > 0;

    private IActionResult Unauthenticated() => Unauthorized(ApiResponse<object>.Fail(
        "Phiên đăng nhập không hợp lệ.", "UNAUTHENTICATED", traceId: HttpContext.TraceIdentifier));

    private IActionResult Respond<T>(OutboxAdminResult<T> result) => StatusCode(result.StatusCode,
        result.StatusCode is >= 200 and < 300
            ? ApiResponse<T>.Ok(result.Data!, result.Message)
            : ApiResponse<T>.Fail(result.Message, result.ErrorCode ?? "INTERNAL_ERROR", result.Errors, HttpContext.TraceIdentifier));
}
