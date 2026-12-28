using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PetSpa.Api.Services.Booking;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Booking;

namespace PetSpa.Api.Controllers.Booking;

[ApiController]
[AllowAnonymous]
public sealed class OtpController(OtpService otpService) : ControllerBase
{
    [HttpPost("/api/otp/challenges")]
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
    public async Task<IActionResult> CreateChallenge(
        [FromBody] OtpSendRequest request, CancellationToken ct) =>
        Respond(await otpService.SendChallengeAsync(request, ct));

    [HttpPost("/api/otp/verify")]
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
    public async Task<IActionResult> VerifyChallenge(
        [FromBody] OtpVerifyRequest request, CancellationToken ct) =>
        Respond(await otpService.VerifyChallengeAsync(request, ct));

    [HttpPost("/api/verified-pets/lookup")]
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
    public async Task<IActionResult> LookupVerifiedPets(
        [FromBody] VerifiedPetQueryRequest request, CancellationToken ct) =>
        Respond(await otpService.LookupVerifiedPetsAsync(request, ct));

    private IActionResult Respond<T>(OtpResult<T> result)
    {
        if (result.RetryAfterSeconds is int seconds)
            Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);

        return StatusCode(result.StatusCode,
            result.StatusCode is >= 200 and < 300
                ? ApiResponse<T>.Ok(result.Data!, result.Message)
                : ApiResponse<T>.Fail(result.Message, result.ErrorCode!, traceId: HttpContext.TraceIdentifier));
    }
}
