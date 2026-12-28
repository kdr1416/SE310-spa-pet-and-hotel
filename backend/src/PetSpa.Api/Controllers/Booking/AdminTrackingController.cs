using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PetSpa.Api.Services.Booking;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Booking;

namespace PetSpa.Api.Controllers.Booking;

[ApiController]
[Authorize]
[Route("api/admin/tracking")]
public sealed class AdminTrackingController(TrackingService tracking) : ControllerBase
{
    [HttpPost("unlock")]
    public async Task<IActionResult> Unlock(
        [FromBody] TrackingUnlockRequest request, CancellationToken ct)
    {
        if (!int.TryParse(User.FindFirst("id")?.Value, out var actorId) || actorId <= 0)
        {
            return Unauthorized(ApiResponse<Acknowledged>.Fail(
                "Phiên đăng nhập không hợp lệ.", "UNAUTHENTICATED", traceId: HttpContext.TraceIdentifier));
        }

        var (statusCode, response) = await tracking.UnlockAsync(request, actorId, HttpContext.TraceIdentifier, ct);
        return StatusCode(statusCode, response);
    }
}
