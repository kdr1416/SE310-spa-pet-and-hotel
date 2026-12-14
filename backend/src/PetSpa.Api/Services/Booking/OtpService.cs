using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using PetSpa.Api.Data;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Booking;
using PetSpa.Core.Entities.Identity;
using PetSpa.Core.Enums;

namespace PetSpa.Api.Services.Booking;

public sealed record OtpResult<T>(
    int StatusCode,
    T? Data = default,
    string Message = "",
    string? ErrorCode = null,
    int? RetryAfterSeconds = null);

public sealed class OtpService(
    PetSpaDbContext db,
    IEmailSender emailSender,
    IConfiguration configuration,
    TimeProvider clock,
    ILogger<OtpService> logger)
{
    private static readonly TimeSpan OtpTtl = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan ResendCooldown = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan BurstWindow = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan ProofTtl = TimeSpan.FromMinutes(15);
    private const int BurstLimit = 5;
    private const int VerifyAttemptLimit = 5;

    public async Task<OtpResult<OtpChallengeDto>> SendChallengeAsync(
        OtpSendRequest request, CancellationToken ct)
    {
        if (!Enum.TryParse<OtpScope>(request.MucDich, out var scope))
            return new OtpResult<OtpChallengeDto>(StatusCodes.Status400BadRequest, ErrorCode: "VALIDATION_FAILED", Message: "Mục đích OTP không hợp lệ.");

        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var phone = request.SoDienThoai.Trim();
        var now = clock.GetUtcNow();

        try
        {
            var existingReplay = await CheckReplayAsync(request.RequestId, scope, normalizedEmail, phone, now, ct);
            if (existingReplay is not null)
                return existingReplay;

            OtpChallenge challenge;
            string otpCode;
            string? recipientToSend;
            bool isDummyChallenge;

            await using (var transaction = db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync(ct)
                : null)
            {
                // Fixed lock order: phone first, then email -> serializes same-phone multi-email bursts without deadlock.
                await AcquireAdvisoryLockAsync($"otp:phone:{phone}", ct);
                await AcquireAdvisoryLockAsync($"otp:email:{normalizedEmail}", ct);

                existingReplay = await CheckReplayAsync(request.RequestId, scope, normalizedEmail, phone, now, ct);
                if (existingReplay is not null)
                    return existingReplay;

                // Resend cooldown >= 60s for the same target contact and scope
                var latestSame = await db.OtpChallengeSet.AsNoTracking()
                    .Where(c => c.MucDich == scope && c.SoDienThoai == phone && c.Email.ToLower() == normalizedEmail)
                    .OrderByDescending(c => c.CreatedAt)
                    .ThenByDescending(c => c.Id)
                    .FirstOrDefaultAsync(ct);

                if (latestSame is not null && latestSame.GuiLaiSau > now)
                {
                    var retryAfter = Math.Max(1, (int)Math.Ceiling((latestSame.GuiLaiSau - now).TotalSeconds));
                    return new OtpResult<OtpChallengeDto>(StatusCodes.Status429TooManyRequests,
                        ErrorCode: "RATE_LIMITED",
                        Message: "Vui lòng đợi trước khi yêu cầu gửi lại mã OTP.",
                        RetryAfterSeconds: retryAfter);
                }

                // Per-contact burst guard over sliding 15-minute window
                var windowStart = now - BurstWindow;
                var recentChallenges = await db.OtpChallengeSet.AsNoTracking()
                    .Where(c => (c.SoDienThoai == phone || c.Email.ToLower() == normalizedEmail) && c.CreatedAt >= windowStart)
                    .OrderBy(c => c.CreatedAt)
                    .Select(c => c.CreatedAt)
                    .ToListAsync(ct);

                if (recentChallenges.Count >= BurstLimit)
                {
                    var retryAfter = Math.Max(1, (int)Math.Ceiling((recentChallenges[0] + BurstWindow - now).TotalSeconds));
                    return new OtpResult<OtpChallengeDto>(StatusCodes.Status429TooManyRequests,
                        ErrorCode: "RATE_LIMITED",
                        Message: "Bạn đã yêu cầu OTP quá nhiều lần. Vui lòng thử lại sau.",
                        RetryAfterSeconds: retryAfter);
                }

                int? matchedCustomerId = null;
                recipientToSend = null;
                isDummyChallenge = false;

                if (scope == OtpScope.EXISTING_PETS)
                {
                    var matches = await db.KhachHangSet.AsNoTracking()
                        .Where(k => k.DeletedAt == null && k.SoDienThoai == phone && k.Email.ToLower() == normalizedEmail)
                        .Select(k => new { k.Id, k.Email })
                        .Take(2)
                        .ToListAsync(ct);

                    if (matches.Count == 1)
                    {
                        matchedCustomerId = matches[0].Id;
                        recipientToSend = matches[0].Email;
                    }
                    else
                    {
                        // Missing or ambiguous profile: persist an unverifiable dummy challenge and emit no email.
                        isDummyChallenge = true;
                    }
                }
                else
                {
                    recipientToSend = normalizedEmail;
                }

                var secretKey = GetSecretKeyBytes();
                otpCode = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
                var otpDigest = isDummyChallenge
                    ? Convert.ToHexString(RandomNumberGenerator.GetBytes(32))
                    : HashOtp(secretKey, request.RequestId, otpCode);

                var expiresAt = now + OtpTtl;
                var resendAfterAt = now + ResendCooldown;

                challenge = new OtpChallenge
                {
                    RequestId = request.RequestId,
                    MucDich = scope,
                    Email = (recipientToSend ?? normalizedEmail).ToLowerInvariant(),
                    SoDienThoai = phone,
                    OtpDigest = otpDigest,
                    HetHanAt = expiresAt,
                    GuiLaiSau = resendAfterAt,
                    SoLanSai = 0,
                    KhachHangId = matchedCustomerId,
                    CreatedAt = now,
                    UpdatedAt = now
                };

                db.OtpChallengeSet.Add(challenge);
                await db.SaveChangesAsync(ct);
                if (transaction is not null)
                    await transaction.CommitAsync(CancellationToken.None);
            }

            // Deliver OTP via MailKit outside the DB transaction / advisory locks.
            if (!isDummyChallenge && recipientToSend is not null)
            {
                using var smtpTimeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                smtpTimeout.CancelAfter(TimeSpan.FromSeconds(8));
                try
                {
                    await emailSender.SendOtpAsync(recipientToSend, otpCode, scope, challenge.HetHanAt, smtpTimeout.Token);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception failure)
                {
                    logger.LogWarning("OtpEmailDeliveryFailed ChallengeId: {ChallengeId} Scope: {Scope} FailureType: {FailureType}",
                        challenge.RequestId, scope, failure.GetType().Name);

                    // EXISTING_PETS must NEVER expose 503 oracle distinguishing existing vs non-existing customer profiles.
                    if (scope == OtpScope.BOOKING)
                    {
                        db.OtpChallengeSet.Remove(challenge);
                        await db.SaveChangesAsync(CancellationToken.None);
                        return new OtpResult<OtpChallengeDto>(StatusCodes.Status503ServiceUnavailable,
                            ErrorCode: "TEMPORARY_FAILURE",
                            Message: "Chưa thể gửi mã OTP qua email. Vui lòng thử lại sau.");
                    }
                }
            }

            var dto = new OtpChallengeDto(challenge.RequestId, challenge.HetHanAt, (int)ResendCooldown.TotalSeconds);
            var genericMessage = scope == OtpScope.EXISTING_PETS
                ? "Nếu thông tin khớp hồ sơ khách hàng, mã OTP đã được gửi tới email đã đăng ký."
                : "Mã OTP đã được gửi tới email của bạn.";

            return new OtpResult<OtpChallengeDto>(StatusCodes.Status202Accepted, dto, genericMessage);
        }
        catch (DbUpdateException ex) when (IsRequestUniqueViolation(ex))
        {
            db.ChangeTracker.Clear();
            return await CheckReplayAsync(request.RequestId, scope, normalizedEmail, phone, clock.GetUtcNow(), ct)
                ?? new OtpResult<OtpChallengeDto>(StatusCodes.Status409Conflict,
                    ErrorCode: "IDEMPOTENCY_CONFLICT", Message: "RequestId đã được sử dụng với dữ liệu khác.");
        }
        catch (Exception ex) when (IsTransient(ex))
        {
            return new OtpResult<OtpChallengeDto>(StatusCodes.Status503ServiceUnavailable,
                ErrorCode: "TEMPORARY_FAILURE", Message: "Hệ thống đang bận, vui lòng thử lại.");
        }
    }

    public async Task<OtpResult<OtpProofDto>> VerifyChallengeAsync(
        OtpVerifyRequest request, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var secretKey = GetSecretKeyBytes();

        try
        {
            await using var transaction = db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync(ct)
                : null;

            await AcquireAdvisoryLockAsync($"otp:verify:{request.ChallengeId:N}", ct);

            var challenge = await db.OtpChallengeSet
                .SingleOrDefaultAsync(c => c.RequestId == request.ChallengeId, ct);

            if (challenge is null || challenge.SuDungAt != null || challenge.ProofDigest != null || challenge.HetHanAt <= now)
            {
                return new OtpResult<OtpProofDto>(StatusCodes.Status400BadRequest,
                    ErrorCode: "OTP_INVALID", Message: "Mã OTP hoặc phiên xác minh không hợp lệ hoặc đã hết hạn.");
            }

            if (challenge.SoLanSai >= VerifyAttemptLimit)
            {
                var retryAfter = Math.Max(1, (int)Math.Ceiling((challenge.HetHanAt - now).TotalSeconds));
                return new OtpResult<OtpProofDto>(StatusCodes.Status429TooManyRequests,
                    ErrorCode: "RATE_LIMITED",
                    Message: "Bạn đã nhập sai OTP quá số lần cho phép. Vui lòng thử lại sau.",
                    RetryAfterSeconds: retryAfter);
            }

            var expectedDigest = HashOtp(secretKey, challenge.RequestId, request.MaOtp);
            var scopeSatisfied = challenge.MucDich != OtpScope.EXISTING_PETS || challenge.KhachHangId.HasValue;
            var matches = scopeSatisfied && CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(expectedDigest),
                Encoding.UTF8.GetBytes(challenge.OtpDigest));

            if (!matches)
            {
                challenge.SoLanSai++;
                challenge.UpdatedAt = now;
                await db.SaveChangesAsync(ct);
                if (transaction is not null)
                    await transaction.CommitAsync(CancellationToken.None);

                if (challenge.SoLanSai >= VerifyAttemptLimit)
                {
                    var retryAfter = Math.Max(1, (int)Math.Ceiling((challenge.HetHanAt - now).TotalSeconds));
                    return new OtpResult<OtpProofDto>(StatusCodes.Status429TooManyRequests,
                        ErrorCode: "RATE_LIMITED",
                        Message: "Bạn đã nhập sai OTP quá số lần cho phép. Vui lòng thử lại sau.",
                        RetryAfterSeconds: retryAfter);
                }

                return new OtpResult<OtpProofDto>(StatusCodes.Status400BadRequest,
                    ErrorCode: "OTP_INVALID", Message: "Mã OTP hoặc phiên xác minh không hợp lệ hoặc đã hết hạn.");
            }

            var proof = GenerateOpaqueProof();
            var proofExpiresAt = now + ProofTtl;
            challenge.ProofDigest = DigestProof(proof);
            challenge.HetHanAt = proofExpiresAt;
            challenge.UpdatedAt = now;

            await db.SaveChangesAsync(ct);
            if (transaction is not null)
                await transaction.CommitAsync(CancellationToken.None);

            var result = new OtpProofDto(proof, challenge.MucDich.ToString(), proofExpiresAt);
            return new OtpResult<OtpProofDto>(StatusCodes.Status200OK, result, "Xác thực OTP thành công.");
        }
        catch (Exception ex) when (IsTransient(ex))
        {
            return new OtpResult<OtpProofDto>(StatusCodes.Status503ServiceUnavailable,
                ErrorCode: "TEMPORARY_FAILURE", Message: "Hệ thống đang bận, vui lòng thử lại.");
        }
    }

    public async Task<OtpResult<IReadOnlyList<PetDto>>> LookupVerifiedPetsAsync(
        VerifiedPetQueryRequest request, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var digest = DigestProof(request.PetProof);

        try
        {
            var challenge = await db.OtpChallengeSet.AsNoTracking()
                .SingleOrDefaultAsync(c => c.ProofDigest == digest && c.SuDungAt == null && c.HetHanAt > now, ct);

            if (challenge is null || challenge.MucDich != OtpScope.EXISTING_PETS || !challenge.KhachHangId.HasValue)
            {
                return new OtpResult<IReadOnlyList<PetDto>>(StatusCodes.Status403Forbidden,
                    ErrorCode: "PROOF_SCOPE_INVALID", Message: "Phiên xác minh không hợp lệ, sai phạm vi hoặc đã hết hạn.");
            }

            var customerActive = await db.KhachHangSet.AsNoTracking()
                .AnyAsync(k => k.Id == challenge.KhachHangId.Value && k.DeletedAt == null, ct);
            if (!customerActive)
            {
                return new OtpResult<IReadOnlyList<PetDto>>(StatusCodes.Status403Forbidden,
                    ErrorCode: "PROOF_SCOPE_INVALID", Message: "Phiên xác minh không hợp lệ, sai phạm vi hoặc đã hết hạn.");
            }

            var pets = await db.ThuCungSet.AsNoTracking()
                .Where(p => p.KhachHangId == challenge.KhachHangId.Value && p.DeletedAt == null)
                .OrderBy(p => p.Id)
                .Select(p => new PetDto(
                    p.Id,
                    p.TenThuCung,
                    p.LoaiPet.ToString(),
                    p.Giong,
                    p.CanNang,
                    p.NgaySinh,
                    p.LoaiLong,
                    p.GhiChuDiUng))
                .ToListAsync(ct);

            return new OtpResult<IReadOnlyList<PetDto>>(StatusCodes.Status200OK, pets, "Thành công");
        }
        catch (Exception ex) when (IsTransient(ex))
        {
            return new OtpResult<IReadOnlyList<PetDto>>(StatusCodes.Status503ServiceUnavailable,
                ErrorCode: "TEMPORARY_FAILURE", Message: "Hệ thống đang bận, vui lòng thử lại.");
        }
    }

    private async Task<OtpResult<OtpChallengeDto>?> CheckReplayAsync(
        Guid requestId, OtpScope scope, string email, string phone, DateTimeOffset now, CancellationToken ct)
    {
        var existing = await db.OtpChallengeSet.AsNoTracking()
            .SingleOrDefaultAsync(c => c.RequestId == requestId, ct);
        if (existing is null)
            return null;

        if (existing.MucDich == scope &&
            existing.Email.Equals(email, StringComparison.OrdinalIgnoreCase) &&
            existing.SoDienThoai == phone)
        {
            var remainingCooldown = Math.Max(0, (int)Math.Ceiling((existing.GuiLaiSau - now).TotalSeconds));
            return new OtpResult<OtpChallengeDto>(
                StatusCodes.Status200OK,
                new OtpChallengeDto(existing.RequestId, existing.HetHanAt, remainingCooldown),
                "Yêu cầu đã được thực hiện.");
        }

        return new OtpResult<OtpChallengeDto>(StatusCodes.Status409Conflict,
            ErrorCode: "IDEMPOTENCY_CONFLICT", Message: "RequestId đã được sử dụng với dữ liệu khác.");
    }

    private byte[] GetSecretKeyBytes()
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

    private async Task AcquireAdvisoryLockAsync(string lockKey, CancellationToken ct)
    {
        if (!db.Database.IsRelational())
            return;

        var numericKey = BinaryPrimitives.ReadInt64BigEndian(SHA256.HashData(Encoding.UTF8.GetBytes(lockKey)));
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({numericKey})", ct);
    }

    private static string HashOtp(byte[] key, Guid challengeId, string otpCode) =>
        Convert.ToHexString(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes($"petspa:otp:v1:{challengeId:N}:{otpCode}")));

    private static string DigestProof(string proof) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(proof)));

    private static string GenerateOpaqueProof() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');

    private static bool IsRequestUniqueViolation(DbUpdateException ex) =>
        ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "ix_otp_challenge_request_id" };

    private static bool IsTransient(Exception ex) =>
        ex is NpgsqlException { IsTransient: true } || ex.InnerException is NpgsqlException { IsTransient: true };
}
