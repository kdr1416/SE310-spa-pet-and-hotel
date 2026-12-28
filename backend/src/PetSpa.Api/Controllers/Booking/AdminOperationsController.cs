using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PetSpa.Api.Services.Booking;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Booking;
using PetSpa.Core.DTOs.Care;

namespace PetSpa.Api.Controllers.Booking;

[ApiController]
[Authorize]
public sealed class AdminOperationsController(AdminOperationsService service) : ControllerBase
{
    [HttpPut("/api/admin/extension-settings")]
    public async Task<IActionResult> UpdateExtensionSettings(
        [FromBody] ExtensionWriteRequest request, CancellationToken ct)
    {
        if (!TryActorId(out var actorId))
            return Unauthenticated();
        return Respond(await service.UpdateExtensionSettingsAsync(request, actorId, HttpContext.TraceIdentifier, ct));
    }

    [HttpPut("/api/admin/fur-conditions")]
    public async Task<IActionResult> UpdateFurConditions(
        [FromBody] FurConditionsWriteRequest request, CancellationToken ct)
    {
        if (!TryActorId(out var actorId))
            return Unauthenticated();
        return Respond(await service.UpdateFurConditionsAsync(request, actorId, HttpContext.TraceIdentifier, ct));
    }

    [HttpPost("/api/admin/bookings/{id:int}/vaccination-policy")]
    public async Task<IActionResult> OverrideVaccinationPolicy(
        [FromRoute] int id, [FromBody] VaccinationOverrideRequest request, CancellationToken ct)
    {
        if (!TryActorId(out var actorId))
            return Unauthenticated();
        return Respond(await service.OverrideVaccinationPolicyAsync(id, request, actorId, HttpContext.TraceIdentifier, ct));
    }

    [HttpPost("/api/internal/bookings/{id:int}/late-fee-waiver")]
    public async Task<IActionResult> WaiveLateFee(
        [FromRoute] int id, [FromBody] FeeWaiverRequest request, CancellationToken ct)
    {
        if (!TryActorId(out var actorId))
            return Unauthenticated();
        return Respond(await service.WaiveLateFeeAsync(id, request, actorId, HttpContext.TraceIdentifier, ct));
    }

    private bool TryActorId(out int actorId) =>
        int.TryParse(User.FindFirst("id")?.Value, out actorId) && actorId > 0;

    private IActionResult Unauthenticated() => Unauthorized(ApiResponse<object>.Fail(
        "Phiên đăng nhập không hợp lệ.", "UNAUTHENTICATED", traceId: HttpContext.TraceIdentifier));

    private IActionResult Respond<T>(AdminOpResult<T> result) => StatusCode(result.StatusCode,
        result.StatusCode is >= 200 and < 300
            ? ApiResponse<T>.Ok(result.Data!, result.Message)
            : ApiResponse<T>.Fail(result.Message, result.ErrorCode!, result.Errors, HttpContext.TraceIdentifier));
}
