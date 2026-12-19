using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace PetSpa.Api.Services.Booking;

/// <summary>
/// Derives the 6-digit OTP from the challenge id with the server secret, so the outbox payload never needs the code:
/// whoever renders the mail recomputes it. Key chain: Otp:SecretKey → Tracking:SecretKey → Jwt:SecretKey.
/// </summary>
public sealed class OtpCodeDeriver(IConfiguration configuration)
{
    public string Derive(Guid challengeId)
    {
        var hash = HMACSHA256.HashData(GetSecretKey(), Encoding.UTF8.GetBytes($"petspa:otp:code:v1:{challengeId:N}"));
        return (BinaryPrimitives.ReadUInt64BigEndian(hash) % 1_000_000UL).ToString("D6");
    }

    public byte[] GetSecretKey()
    {
        var secret = configuration["Otp:SecretKey"];
        if (string.IsNullOrWhiteSpace(secret))
            secret = configuration["Tracking:SecretKey"];
        if (string.IsNullOrWhiteSpace(secret))
            secret = configuration["Jwt:SecretKey"];
        if (string.IsNullOrWhiteSpace(secret))
            throw new InvalidOperationException("Otp:SecretKey, Tracking:SecretKey hoặc Jwt:SecretKey chưa được cấu hình.");
        return Encoding.UTF8.GetBytes(secret);
    }
}
