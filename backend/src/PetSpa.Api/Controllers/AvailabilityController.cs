using Microsoft.AspNetCore.Mvc;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Availability;
using PetSpa.Core.DTOs.Booking;
using PetSpa.Core.Services;

namespace PetSpa.Api.Controllers;

[ApiController]
[Route("api/availability")]
public class AvailabilityController(IAvailabilityService availability) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<ApiResponse<AvailabilityResponse>>> CheckAvailability(
        [FromBody] AvailabilityQuery query, CancellationToken cancellationToken)
    {
        var check = await availability.CheckAvailabilityAsync(query, cancellationToken);
        if (check.ErrorCode is null)
            return Ok(ApiResponse<AvailabilityResponse>.Ok(check.Data!,
                check.Data!.CoTheDat ? "Ca làm việc còn khả dụng." : check.Data.LyDo!));

        var error = ApiResponse<AvailabilityResponse>.Fail(
            check.Message!, check.ErrorCode, traceId: HttpContext.TraceIdentifier);
        return check.ErrorCode switch
        {
            "NOT_FOUND" => NotFound(error),
            "CAPACITY_EXCEEDED" => Conflict(error),
            _ => BadRequest(error)
        };
    }

    [HttpGet("/api/stay-availability")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<StayDay>>>> GetStay(
        [FromQuery] DateRangeQuery query, CancellationToken cancellationToken)
    {
        var response = await availability.GetStayAsync(query.TuNgay!.Value, query.DenNgay!.Value, cancellationToken);
        if (response.Success) return Ok(response);
        response.TraceId = HttpContext.TraceIdentifier;
        return StatusCode(response.ErrorCode == "TEMPORARY_FAILURE" ? 503 : 400, response);
    }
}
