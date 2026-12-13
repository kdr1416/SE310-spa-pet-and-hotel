using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PetSpa.Api.Extensions;
using PetSpa.Api.Services.Booking;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Booking;
using PetSpa.Core.DTOs.Care;

namespace PetSpa.Api.Controllers.Booking;

[ApiController]
[AllowAnonymous]
[Route("api/tracking")]
public sealed class TrackingController(TrackingService tracking) : ControllerBase
{
    [HttpPost("lookup")]
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
    public async Task<ActionResult<ApiResponse<TrackingResponse>>> Lookup(
        TrackingPair pair, CancellationToken cancellationToken)
    {
        var result = await tracking.LookupAsync(pair, HttpContext.Connection.RemoteIpAddress, cancellationToken);
        if (result.Response.Success)
            return Ok(result.Response);

        result.Response.TraceId = HttpContext.TraceIdentifier;
        if (result.RetryAfterSeconds is int seconds)
        {
            Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
            return StatusCode(StatusCodes.Status429TooManyRequests, result.Response);
        }
        if (result.Response.ErrorCode == "TEMPORARY_FAILURE")
            return StatusCode(StatusCodes.Status503ServiceUnavailable, result.Response);
        return NotFound(result.Response);
    }

    [HttpPost("cancel")]
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
    public async Task<ActionResult<ApiResponse<BookingResponse>>> Cancel(
        TrackingCancel request, CancellationToken cancellationToken)
    {
        var result = await tracking.CancelAsync(request, HttpContext.Connection.RemoteIpAddress, HttpContext.TraceIdentifier, cancellationToken);
        if (result.Response.Success)
            return Ok(result.Response);

        result.Response.TraceId = HttpContext.TraceIdentifier;
        if (result.RetryAfterSeconds is int seconds)
        {
            Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
            return StatusCode(StatusCodes.Status429TooManyRequests, result.Response);
        }
        return result.Response.ErrorCode switch
        {
            "TRACKING_NOT_FOUND" => NotFound(result.Response),
            "INVALID_TRANSITION" or "IDEMPOTENCY_CONFLICT" => Conflict(result.Response),
            "TEMPORARY_FAILURE" => StatusCode(StatusCodes.Status503ServiceUnavailable, result.Response),
            _ => BadRequest(result.Response)
        };
    }

    [HttpPost("resend")]
    [EnableRateLimiting(RateLimitingExtensions.TrackingResendPolicy)]
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
    public async Task<ActionResult<ApiResponse<Acknowledged>>> Resend(
        TrackingResend request, CancellationToken cancellationToken)
    {
        var response = await tracking.ResendAsync(request, cancellationToken);
        response.TraceId = HttpContext.TraceIdentifier;
        return StatusCode(StatusCodes.Status202Accepted, response);
    }

    [HttpPost("reviews")]
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
    public async Task<ActionResult<ApiResponse<ReviewDto>>> CreateReview(
        CreateTrackingReviewRequest request, CancellationToken cancellationToken)
    {
        var result = await tracking.SubmitReviewAsync(
            request, HttpContext.Connection.RemoteIpAddress, HttpContext.TraceIdentifier, cancellationToken);
        if (result.Response.Success)
            return StatusCode(StatusCodes.Status201Created, result.Response);

        result.Response.TraceId = HttpContext.TraceIdentifier;
        if (result.RetryAfterSeconds is int seconds)
        {
            Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
            return StatusCode(StatusCodes.Status429TooManyRequests, result.Response);
        }
        return result.Response.ErrorCode switch
        {
            "TRACKING_NOT_FOUND" => NotFound(result.Response),
            "INVALID_TRANSITION" or "REVIEW_ALREADY_EXISTS" or "IDEMPOTENCY_CONFLICT" => Conflict(result.Response),
            "TEMPORARY_FAILURE" => StatusCode(StatusCodes.Status503ServiceUnavailable, result.Response),
            _ => BadRequest(result.Response)
        };
    }

    [Authorize]
    [HttpGet("/api/admin/reviews")]
    public async Task<ActionResult<ApiResponse<PageReview>>> ListAdminReviews(
        [FromQuery] int trang = 1,
        [FromQuery] int kichThuocTrang = 20,
        [FromQuery] int? soSao = null,
        CancellationToken cancellationToken = default)
    {
        if (!int.TryParse(User.FindFirst("id")?.Value, out var actorId) || actorId <= 0)
        {
            return Unauthorized(ApiResponse<PageReview>.Fail(
                "Phiên đăng nhập không hợp lệ.",
                "UNAUTHENTICATED",
                null,
                HttpContext.TraceIdentifier));
        }

        var (statusCode, response) = await tracking.ListAdminReviewsAsync(
            actorId, trang, kichThuocTrang, soSao, cancellationToken);
        response.TraceId = HttpContext.TraceIdentifier;
        return StatusCode(statusCode, response);
    }
}
