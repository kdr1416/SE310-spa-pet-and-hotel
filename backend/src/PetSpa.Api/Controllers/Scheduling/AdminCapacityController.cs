using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PetSpa.Api.Services.Scheduling;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Scheduling;

namespace PetSpa.Api.Controllers.Scheduling;

[ApiController]
[Authorize]
public sealed class AdminCapacityController(CapacityAdminService capacityAdmin) : ControllerBase
{
    [HttpGet("/api/admin/capacity-settings")]
    public async Task<IActionResult> GetSettings(CancellationToken cancellationToken)
    {
        if (!TryActor(out var actorId)) return Unauthenticated();
        return Respond(await capacityAdmin.GetSettingsAsync(actorId, cancellationToken));
    }

    /// <summary>E34d (S3-C4a): danh sách slot hiện có trong khoảng 1–31 ngày</summary>
    [HttpGet("/api/admin/slots")]
    public async Task<IActionResult> GetSlots(
        [FromQuery] string? tuNgay, [FromQuery] string? denNgay, CancellationToken cancellationToken)
    {
        if (!TryActor(out var actorId)) return Unauthenticated();
        var rawTuNgay = Request.Query.ContainsKey("tuNgay") ? tuNgay ?? string.Empty : null;
        var rawDenNgay = Request.Query.ContainsKey("denNgay") ? denNgay ?? string.Empty : null;
        return Respond(await capacityAdmin.GetSlotsAsync(actorId, rawTuNgay, rawDenNgay, cancellationToken));
    }

    [HttpPatch("/api/admin/room-types/{id:int}")]
    public async Task<IActionResult> PatchRoomType(
        [FromRoute] int id, [FromBody] RoomPatchRequest request, CancellationToken cancellationToken)
    {
        if (!TryActor(out var actorId)) return Unauthenticated();
        return Respond(await capacityAdmin.PatchRoomTypeAsync(actorId, id, request, HttpContext.TraceIdentifier, cancellationToken));
    }

    [HttpPut("/api/admin/shifts/{id:int}")]
    public async Task<IActionResult> UpdateShift(
        [FromRoute] int id, [FromBody] ShiftWriteRequest request, CancellationToken cancellationToken)
    {
        if (!TryActor(out var actorId)) return Unauthenticated();
        return Respond(await capacityAdmin.UpdateShiftAsync(actorId, id, request, HttpContext.TraceIdentifier, cancellationToken));
    }

    [HttpPut("/api/admin/slots/{date}/{shiftId:int}")]
    public async Task<IActionResult> UpsertSlot(
        [FromRoute] string date, [FromRoute] int shiftId, [FromBody] SlotWriteRequest request, CancellationToken cancellationToken)
    {
        if (!TryActor(out var actorId)) return Unauthenticated();
        return Respond(await capacityAdmin.UpsertSlotAsync(actorId, date, shiftId, request, HttpContext.TraceIdentifier, cancellationToken));
    }

    [HttpPut("/api/admin/holidays/{date}")]
    public async Task<IActionResult> SetHoliday(
        [FromRoute] string date, [FromBody] HolidayWriteRequest request, CancellationToken cancellationToken)
    {
        if (!TryActor(out var actorId)) return Unauthenticated();
        return Respond(await capacityAdmin.SetHolidayAsync(actorId, date, request, HttpContext.TraceIdentifier, cancellationToken));
    }

    private bool TryActor(out int id) => int.TryParse(User.FindFirst("id")?.Value, out id) && id > 0;

    private IActionResult Unauthenticated() => Unauthorized(ApiResponse<object>.Fail(
        "Phiên đăng nhập không hợp lệ.", "UNAUTHENTICATED", traceId: HttpContext.TraceIdentifier));

    private IActionResult Respond<T>(CapacityMutationResult<T> result) => StatusCode(result.StatusCode,
        result.StatusCode is >= 200 and < 300
            ? ApiResponse<T>.Ok(result.Data!, result.Message)
            : ApiResponse<T>.Fail(result.Message, result.ErrorCode!, result.Errors, HttpContext.TraceIdentifier));
}
