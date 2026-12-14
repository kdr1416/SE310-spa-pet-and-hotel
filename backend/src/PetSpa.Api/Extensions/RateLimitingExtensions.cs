using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using PetSpa.Core.Common;

namespace PetSpa.Api.Extensions;

public static class RateLimitingExtensions
{
    public const string PublicBookingPolicy = "public-booking";
    public const string TrackingResendPolicy = "tracking-resend";

    public static IServiceCollection AddPublicBookingRateLimiting(this IServiceCollection services)
    {
        services.AddRateLimiter(options =>
        {
            options.AddPolicy(PublicBookingPolicy, context => BuildIpFixedWindow(
                context,
                permitLimitKey: "RateLimiting:PublicBooking:PermitLimit",
                defaultPermitLimit: 10,
                windowSecondsKey: "RateLimiting:PublicBooking:WindowSeconds",
                defaultWindowSeconds: 3600));

            options.AddPolicy(TrackingResendPolicy, context => BuildIpFixedWindow(
                context,
                permitLimitKey: "RateLimiting:TrackingResend:PermitLimit",
                defaultPermitLimit: 5,
                windowSecondsKey: "RateLimiting:TrackingResend:WindowSeconds",
                defaultWindowSeconds: 3600));

            options.OnRejected = async (rejection, cancellationToken) =>
            {
                var context = rejection.HttpContext;
                var config = context.RequestServices.GetRequiredService<IConfiguration>();
                var policy = context.GetEndpoint()?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName;

                var (fallbackWindow, message) = policy switch
                {
                    "login" => (config.GetValue("RateLimiting:Login:WindowSeconds", 60),
                        "Vui lòng thử đăng nhập lại sau."),
                    TrackingResendPolicy => (config.GetValue("RateLimiting:TrackingResend:WindowSeconds", 3600),
                        "Quá nhiều yêu cầu gửi lại mã tra cứu. Vui lòng thử lại sau."),
                    _ => (config.GetValue("RateLimiting:PublicBooking:WindowSeconds", 3600),
                        "Quá nhiều yêu cầu đặt lịch. Vui lòng thử lại sau.")
                };

                var retryAfter = rejection.Lease.TryGetMetadata(MetadataName.RetryAfter, out var estimate)
                    ? estimate.TotalSeconds
                    : fallbackWindow;

                context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                context.Response.Headers.RetryAfter =
                    Math.Max(1, Math.Ceiling(retryAfter)).ToString(CultureInfo.InvariantCulture);

                await context.Response.WriteAsJsonAsync(
                    ApiResponse<object>.Fail(message, "RATE_LIMITED", traceId: context.TraceIdentifier),
                    cancellationToken);
            };
        });

        return services;
    }

    private static RateLimitPartition<string> BuildIpFixedWindow(
        HttpContext context,
        string permitLimitKey,
        int defaultPermitLimit,
        string windowSecondsKey,
        int defaultWindowSeconds)
    {
        var config = context.RequestServices.GetRequiredService<IConfiguration>();
        if (!config.GetValue("RateLimiting:Enabled", true))
            return RateLimitPartition.GetNoLimiter("disabled");

        var ip = context.Connection.RemoteIpAddress?.MapToIPv6().ToString() ?? "unknown";
        return RateLimitPartition.GetFixedWindowLimiter(ip, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = config.GetValue(permitLimitKey, defaultPermitLimit),
            Window = TimeSpan.FromSeconds(config.GetValue(windowSecondsKey, defaultWindowSeconds)),
            QueueLimit = 0,
            AutoReplenishment = true
        });
    }
}
