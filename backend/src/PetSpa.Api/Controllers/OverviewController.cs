using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PetSpa.Api.Services.Overview;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Overview;

namespace PetSpa.Api.Controllers;

[ApiController]
[Authorize]
public sealed class OverviewController(OverviewService overviewService) : ControllerBase
{
    [HttpGet("/api/internal/overview")]
    public async Task<ActionResult<ApiResponse<OverviewDto>>> Get(
        [FromQuery] string? tuNgay, [FromQuery] string? denNgay, CancellationToken ct)
    {
        if (!int.TryParse(User.FindFirst("id")?.Value, out var actorId) || actorId <= 0)
            return Unauthorized(ApiResponse<OverviewDto>.Fail(
                "Phiên đăng nhập không hợp lệ.", "UNAUTHENTICATED", traceId: HttpContext.TraceIdentifier));

        var rawTuNgay = Request.Query.ContainsKey("tuNgay") ? tuNgay ?? string.Empty : null;
        var rawDenNgay = Request.Query.ContainsKey("denNgay") ? denNgay ?? string.Empty : null;

        var result = await overviewService.GetAsync(actorId, rawTuNgay, rawDenNgay, ct);
        if (result.Data is null)
            return StatusCode(result.StatusCode, ApiResponse<OverviewDto>.Fail(
                result.Message, result.ErrorCode!, result.Errors, HttpContext.TraceIdentifier));

        return Ok(ApiResponse<OverviewDto>.Ok(result.Data, result.Message));
    }
}
