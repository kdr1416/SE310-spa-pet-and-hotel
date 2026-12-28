using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PetSpa.Api.Data;
using PetSpa.Core.DTOs.Notification;
using PetSpa.Core.Entities.Notification;

namespace PetSpa.Api.Services.Notification;

/// <summary>Decides, just before SMTP, whether an OTP mail is still worth sending (D21 exception: it must not outlive its challenge).</summary>
public static class OtpChallengeMailGuard
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <returns>null to send, otherwise the <c>loi_cuoi</c> code that marks the row DEAD.</returns>
    public static async Task<string?> GetSkipReasonAsync(PetSpaDbContext db, EmailOutbox row, DateTimeOffset now, CancellationToken ct)
    {
        Guid? challengeId;
        try { challengeId = JsonSerializer.Deserialize<EmailOutboxPayload>(row.Payload, Json)?.ChallengeId; }
        catch (JsonException) { challengeId = null; }
        if (challengeId is null) return "OTP_CHALLENGE_MISSING";

        var challenge = await db.OtpChallengeSet.AsNoTracking().Where(x => x.RequestId == challengeId)
            .Select(x => new { x.SuDungAt, x.ProofDigest, x.HetHanAt }).SingleOrDefaultAsync(ct);
        if (challenge is null) return "OTP_CHALLENGE_MISSING";
        // E40 replaces HetHanAt with the proof expiry, so "used" must be checked before "expired".
        if (challenge.SuDungAt is not null || challenge.ProofDigest is not null) return "OTP_ALREADY_USED";
        return challenge.HetHanAt <= now ? "OTP_EXPIRED" : null;
    }
}
