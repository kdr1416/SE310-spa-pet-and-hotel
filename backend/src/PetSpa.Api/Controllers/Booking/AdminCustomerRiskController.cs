using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PetSpa.Api.Services.Booking;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Booking;

namespace PetSpa.Api.Controllers.Booking;

[ApiController]
[Authorize]
[Route("api/admin/customers")]
public sealed class AdminCustomerRiskController(CustomerRiskService riskService) : ControllerBase
{
    [HttpGet("risk")]
    public async Task<ActionResult<ApiResponse<PageCustomerRiskItem>>> ListRiskCustomers(
        [FromQuery] string? loai = null,
        [FromQuery] int page = 1,
        [FromQuery] int size = 20,
        CancellationToken cancellationToken = default)
    {
        if (!TryActorId(out var actorId))
            return Unauthorized(ApiResponse<PageCustomerRiskItem>.Fail(
                "Phiên đăng nhập không hợp lệ.", "UNAUTHENTICATED", traceId: HttpContext.TraceIdentifier));

        var result = await riskService.ListAsync(loai, page, size, actorId, HttpContext.TraceIdentifier, cancellationToken);
        return result.Success ? Ok(result) : StatusCode(StatusForError(result.ErrorCode), result);
    }

    [HttpPut("{id:int}/risk-flag")]
    public async Task<ActionResult<ApiResponse<CustomerRiskItemDto>>> UpdateRiskFlag(
        int id,
        [FromBody] CustomerRiskFlagUpdateRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!TryActorId(out var actorId))
            return Unauthorized(ApiResponse<CustomerRiskItemDto>.Fail(
                "Phiên đăng nhập không hợp lệ.", "UNAUTHENTICATED", traceId: HttpContext.TraceIdentifier));

        var result = await riskService.UpdateFlagAsync(id, request, actorId, HttpContext.TraceIdentifier, cancellationToken);
        return result.Success ? Ok(result) : StatusCode(StatusForError(result.ErrorCode), result);
    }

    private bool TryActorId(out int actorId) =>
        int.TryParse(User.FindFirst("id")?.Value, out actorId) && actorId > 0;

    private static int StatusForError(string? errorCode) => errorCode switch
    {
        "UNAUTHENTICATED" => StatusCodes.Status401Unauthorized,
        "FORBIDDEN" => StatusCodes.Status403Forbidden,
        "NOT_FOUND" => StatusCodes.Status404NotFound,
        "IDEMPOTENCY_CONFLICT" => StatusCodes.Status409Conflict,
        "TEMPORARY_FAILURE" => StatusCodes.Status503ServiceUnavailable,
        _ => StatusCodes.Status400BadRequest
    };
}
