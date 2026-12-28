using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using PetSpa.Api.Data;
using PetSpa.Api.Services.Booking;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Availability;
using PetSpa.Core.DTOs.Booking;
using PetSpa.Core.Entities.Booking;
using PetSpa.Core.Entities.Identity;
using PetSpa.Core.Entities.Scheduling;
using PetSpa.Core.Enums;
using PetSpa.Tests.Infrastructure;

namespace PetSpa.Tests.Booking;

public sealed class OtpAndUnlockEndpointTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    // E39 no longer talks to SMTP: the mail is an OTP_CHALLENGE outbox row whose code is derived from the challenge id.
    private static List<(string Recipient, string OtpCode, OtpScope Scope)> SentOtps(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
        var deriver = scope.ServiceProvider.GetRequiredService<OtpCodeDeriver>();
        return db.EmailOutboxSet.AsNoTracking().Where(x => x.Loai == "OTP_CHALLENGE").OrderBy(x => x.Id).AsEnumerable()
            .Select(x =>
            {
                using var payload = JsonDocument.Parse(x.Payload);
                var challengeId = payload.RootElement.GetProperty("challengeId").GetGuid();
                return (x.NguoiNhan, deriver.Derive(challengeId), Enum.Parse<OtpScope>(payload.RootElement.GetProperty("mucDich").GetString()!));
            }).ToList();
    }

    private static string CreateToken(int employeeId, Role role)
    {
        var handler = new JwtSecurityTokenHandler();
        var key = Encoding.UTF8.GetBytes(AuthApplicationFactory.TestJwtSecret);
        var claims = new List<Claim>
        {
            new("id", employeeId.ToString()),
            new("username", $"user_{employeeId}"),
            new("role", role.ToString())
        };
        var descriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Expires = DateTime.UtcNow.AddHours(1),
            Issuer = "PetSpaApi",
            Audience = "PetSpaClient",
            SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(key), SecurityAlgorithms.HmacSha256Signature)
        };
        return handler.WriteToken(handler.CreateToken(descriptor));
    }

    private static HttpClient CreateClient(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory, int employeeId, Role role)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken(employeeId, role));
        return client;
    }

    private static void SeedData(PetSpaDbContext db)
    {
        var now = DateTimeOffset.UtcNow;

        var admin = new NhanVien { Id = 1, TenDangNhap = "admin", TenNhanVien = "Admin", VaiTro = Role.ADMIN, IsActive = true };
        var staff = new NhanVien { Id = 2, TenDangNhap = "staff", TenNhanVien = "Staff", VaiTro = Role.STAFF, IsActive = true };
        db.NhanVienSet.AddRange(admin, staff);

        foreach (var perm in new[] { "TRACKING_UNLOCK", "BOOKING_APPROVE" })
            db.QuyenSet.Add(new Quyen { MaQuyen = perm, TenQuyen = perm });

        db.NhanVienQuyenSet.AddRange(
            new NhanVienQuyen { NhanVienId = 1, MaQuyen = "TRACKING_UNLOCK" },
            new NhanVienQuyen { NhanVienId = 1, MaQuyen = "BOOKING_APPROVE" },
            new NhanVienQuyen { NhanVienId = 2, MaQuyen = "BOOKING_APPROVE" });

        db.CauHinhHeThongSet.Add(new CauHinhHeThong
        {
            Khoa = "EXTENSION_SETTINGS",
            GiaTri = "{\"otpEmail\":true,\"cocHotel\":false,\"giuCho\":false}",
            PhienBan = 1,
            SuaBoiId = 1
        });

        var shift = new CaLamViec
        {
            Id = 1, TenCa = "Sáng", GioBatDau = new TimeOnly(8, 0), GioKetThuc = new TimeOnly(12, 0),
            SucChuaPet = 10, TranPhut = 240, IsActive = true
        };
        var slot = new KhungGioDatLich
        {
            Id = 1, CaLamViecId = 1, Ngay = DateOnly.FromDateTime(now.UtcDateTime).AddDays(2),
            MoNhanKhach = true, TongSlot = 10, TranPhut = 240
        };
        db.CaLamViecSet.Add(shift);
        db.KhungGioDatLichSet.Add(slot);

        var cust1 = new KhachHang { Id = 1, HoTen = "Nguyễn Văn A", SoDienThoai = "0901234567", Email = "master@petspa.vn" };
        // Ambiguous pair: 2 customers share exact same phone + email
        var dup1 = new KhachHang { Id = 2, HoTen = "Trùng 1", SoDienThoai = "0909999999", Email = "dup@petspa.vn" };
        var dup2 = new KhachHang { Id = 3, HoTen = "Trùng 2", SoDienThoai = "0909999999", Email = "dup@petspa.vn" };
        db.KhachHangSet.AddRange(cust1, dup1, dup2);

        db.ThuCungSet.AddRange(
            new ThuCung { Id = 1, KhachHangId = 1, TenThuCung = "Bông", LoaiPet = PetType.CHO, CanNang = 4.5m },
            new ThuCung { Id = 2, KhachHangId = 1, TenThuCung = "Mít", LoaiPet = PetType.MEO, CanNang = 3.2m },
            new ThuCung { Id = 3, KhachHangId = 2, TenThuCung = "Của Trùng", LoaiPet = PetType.CHO, CanNang = 5m });

        db.DonDatLichSet.Add(new DonDatLich
        {
            Id = 1,
            RequestId = Guid.NewGuid(),
            Fingerprint = "fp-1",
            TrackingCode = "TRK-1111",
            KhachHangId = 1,
            KhungGioId = 1,
            TrangThai = BookingState.CONFIRMED,
            BatDauDuKien = now.AddDays(2),
            KetThucDuKien = now.AddDays(2).AddHours(2),
            MocCuoiCa = now.AddDays(2).AddHours(4),
            TenNguoiDat = "Nguyễn Văn A",
            SoDienThoaiSnapshot = "0901234567",
            EmailSnapshot = "master@petspa.vn",
            EmailDelivery = "SENT",
            TongTamTinh = 200_000m,
            ChinhSachSnapshot = "{}"
        });

        db.SaveChanges();
    }

    [Fact]
    public async Task E39_E40_E41_ExistingPetsFlowReturnsCustomerPetsWithoutExposingOtpOrMaster()
    {
        using var factory = AuthApplicationFactory.Create(SeedData);
        using var client = factory.CreateClient();

        var requestId = Guid.NewGuid();
        var sendPayload = new
        {
            requestId,
            mucDich = "EXISTING_PETS",
            soDienThoai = "0901234567",
            email = "MASTER@petspa.vn"
        };

        var sendRes = await client.PostAsJsonAsync("/api/otp/challenges", sendPayload);
        sendRes.StatusCode.Should().Be(HttpStatusCode.Accepted);
        var challengeEnv = await sendRes.Content.ReadFromJsonAsync<ApiResponse<OtpChallengeDto>>(JsonOptions);
        challengeEnv!.Success.Should().BeTrue();
        challengeEnv.Data!.ChallengeId.Should().Be(requestId);
        challengeEnv.Data.GuiLaiSau.Should().BeGreaterThan(0);

        SentOtps(factory).Should().HaveCount(1);
        var sentOtp = SentOtps(factory)[0];
        sentOtp.Recipient.Should().Be("master@petspa.vn");
        sentOtp.OtpCode.Should().MatchRegex("^[0-9]{6}$");

        // Idempotent replay with same requestId -> 200, no second email
        var replay = await client.PostAsJsonAsync("/api/otp/challenges", sendPayload);
        replay.StatusCode.Should().Be(HttpStatusCode.OK);
        SentOtps(factory).Should().HaveCount(1);

        // Resend cooldown with new requestId -> 429 RATE_LIMITED + Retry-After
        var tooSoon = await client.PostAsJsonAsync("/api/otp/challenges", new
        {
            requestId = Guid.NewGuid(),
            mucDich = "EXISTING_PETS",
            soDienThoai = "0901234567",
            email = "master@petspa.vn"
        });
        tooSoon.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        tooSoon.Headers.RetryAfter.Should().NotBeNull();

        // Wrong OTP -> 400 OTP_INVALID
        var wrongVerify = await client.PostAsJsonAsync("/api/otp/verify", new
        {
            challengeId = requestId,
            maOtp = sentOtp.OtpCode == "000000" ? "111111" : "000000"
        });
        wrongVerify.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var wrongEnv = await wrongVerify.Content.ReadFromJsonAsync<ApiResponse<OtpProofDto>>(JsonOptions);
        wrongEnv!.ErrorCode.Should().Be("OTP_INVALID");

        // Correct OTP -> 200 OtpProof
        var verifyRes = await client.PostAsJsonAsync("/api/otp/verify", new
        {
            challengeId = requestId,
            maOtp = sentOtp.OtpCode
        });
        verifyRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var proofEnv = await verifyRes.Content.ReadFromJsonAsync<ApiResponse<OtpProofDto>>(JsonOptions);
        proofEnv!.Data!.MucDich.Should().Be("EXISTING_PETS");
        proofEnv.Data.Proof.Length.Should().BeGreaterThanOrEqualTo(16);

        // E41: lookup pets with EXISTING_PETS proof -> returns Bông and Mít
        var lookupRes = await client.PostAsJsonAsync("/api/verified-pets/lookup", new
        {
            petProof = proofEnv.Data.Proof
        });
        lookupRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var petsEnv = await lookupRes.Content.ReadFromJsonAsync<ApiResponse<List<PetDto>>>(JsonOptions);
        petsEnv!.Data!.Select(p => p.TenThuCung).Should().Equal("Bông", "Mít");

        // Proof digest is stored hashed in DB (not plaintext OTP or proof)
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
        var saved = await db.OtpChallengeSet.SingleAsync(x => x.RequestId == requestId);
        saved.OtpDigest.Should().NotContain(sentOtp.OtpCode);
        saved.ProofDigest.Should().NotBeNullOrWhiteSpace();
        saved.ProofDigest.Should().NotBe(proofEnv.Data.Proof);
    }

    [Fact]
    public async Task E39_DoesNotRevealMissingOrAmbiguousCustomerAndE41RejectsBookingScopedProof()
    {
        using var factory = AuthApplicationFactory.Create(SeedData);
        using var client = factory.CreateClient();

        // Unknown email for EXISTING_PETS -> generic 202, NO email sent
        var unknownId = Guid.NewGuid();
        var unknownRes = await client.PostAsJsonAsync("/api/otp/challenges", new
        {
            requestId = unknownId,
            mucDich = "EXISTING_PETS",
            soDienThoai = "0901234567",
            email = "wrong@petspa.vn"
        });
        unknownRes.StatusCode.Should().Be(HttpStatusCode.Accepted);
        SentOtps(factory).Should().BeEmpty();

        // Ambiguous customer pair -> generic 202, NO email sent
        var dupId = Guid.NewGuid();
        var dupRes = await client.PostAsJsonAsync("/api/otp/challenges", new
        {
            requestId = dupId,
            mucDich = "EXISTING_PETS",
            soDienThoai = "0909999999",
            email = "dup@petspa.vn"
        });
        dupRes.StatusCode.Should().Be(HttpStatusCode.Accepted);
        SentOtps(factory).Should().BeEmpty();

        // BOOKING scope works with ANY new email, but resulting proof is rejected by E41
        var bookingChallengeId = Guid.NewGuid();
        var sendBooking = await client.PostAsJsonAsync("/api/otp/challenges", new
        {
            requestId = bookingChallengeId,
            mucDich = "BOOKING",
            soDienThoai = "0987654321",
            email = "newcustomer@petspa.vn"
        });
        sendBooking.StatusCode.Should().Be(HttpStatusCode.Accepted);
        SentOtps(factory).Should().HaveCount(1);

        var verifyBooking = await client.PostAsJsonAsync("/api/otp/verify", new
        {
            challengeId = bookingChallengeId,
            maOtp = SentOtps(factory)[0].OtpCode
        });
        verifyBooking.StatusCode.Should().Be(HttpStatusCode.OK);
        var bookingProof = (await verifyBooking.Content.ReadFromJsonAsync<ApiResponse<OtpProofDto>>(JsonOptions))!.Data!.Proof;

        var forbiddenLookup = await client.PostAsJsonAsync("/api/verified-pets/lookup", new
        {
            petProof = bookingProof
        });
        forbiddenLookup.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var errEnv = await forbiddenLookup.Content.ReadFromJsonAsync<ApiResponse<List<PetDto>>>(JsonOptions);
        errEnv!.ErrorCode.Should().Be("PROOF_SCOPE_INVALID");
    }

    [Fact]
    public async Task E40_BlocksAfterFiveWrongAttemptsWithRateLimitAndRetryAfter()
    {
        using var factory = AuthApplicationFactory.Create(SeedData);
        using var client = factory.CreateClient();

        var challengeId = Guid.NewGuid();
        await client.PostAsJsonAsync("/api/otp/challenges", new
        {
            requestId = challengeId,
            mucDich = "BOOKING",
            soDienThoai = "0911111111",
            email = "lock@petspa.vn"
        });
        var realCode = SentOtps(factory).Single().OtpCode;
        var badCode = realCode == "999999" ? "888888" : "999999";

        for (var i = 1; i <= 4; i++)
        {
            var res = await client.PostAsJsonAsync("/api/otp/verify", new { challengeId, maOtp = badCode });
            res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        // 5th wrong attempt triggers 429 RATE_LIMITED with Retry-After, and valid OTP afterwards is blocked
        var fifth = await client.PostAsJsonAsync("/api/otp/verify", new { challengeId, maOtp = badCode });
        fifth.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        fifth.Headers.RetryAfter.Should().NotBeNull();

        var evenRight = await client.PostAsJsonAsync("/api/otp/verify", new { challengeId, maOtp = realCode });
        evenRight.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    private sealed class FixedRemoteIpStartupFilter(string ipAddress) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((ctx, nextMiddleware) =>
            {
                ctx.Connection.RemoteIpAddress = IPAddress.Parse(ipAddress);
                return nextMiddleware();
            });
            next(app);
        };
    }

    [Fact]
    public async Task E51_RequiresPermission_UnlocksOnlyTargetedScope_AndPreservesPairVerification()
    {
        using var baseFactory = AuthApplicationFactory.Create(SeedData);
        using var factory = baseFactory.WithWebHostBuilder(b => b.ConfigureServices(s =>
        {
            s.AddSingleton<IStartupFilter>(new FixedRemoteIpStartupFilter("203.0.113.10"));
        }));
        using var publicClient = factory.CreateClient();
        using var staffNoPerm = CreateClient(factory, 2, Role.STAFF);
        using var admin = CreateClient(factory, 1, Role.ADMIN);

        // Lock tracking for (0901234567, 203.0.113.10) via 5 bad attempts
        for (var i = 0; i < 5; i++)
        {
            var miss = await publicClient.PostAsJsonAsync("/api/tracking/lookup", new
            {
                soDienThoai = "0901234567",
                trackingCode = "WRONG999"
            });
            miss.StatusCode.Should().Be(i < 4 ? HttpStatusCode.NotFound : HttpStatusCode.TooManyRequests);
        }

        // Valid pair is currently blocked by lockout
        var lockedAttempt = await publicClient.PostAsJsonAsync("/api/tracking/lookup", new
        {
            soDienThoai = "0901234567",
            trackingCode = "TRK-1111"
        });
        lockedAttempt.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);

        // Also seed a second locked scope (same phone, different IP 198.51.100.5) to confirm scoped unlock
        using (var seedScope = factory.Services.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
            var lockedRow = await db.BaoVeTrackingSet.SingleAsync();
            db.BaoVeTrackingSet.Add(new BaoVeTracking
            {
                Id = 99,
                KhoaIpHash = "OTHER-IP-HASH",
                KhoaSdtHash = lockedRow.KhoaSdtHash,
                SoLanSai = 5,
                BatDauCuaSo = DateTimeOffset.UtcNow,
                KhoaDen = DateTimeOffset.UtcNow.AddMinutes(15)
            });
            await db.SaveChangesAsync();
        }

        var reqId = Guid.NewGuid();
        var unlockBody = new
        {
            requestId = reqId,
            soDienThoai = "0901234567",
            ip = "203.0.113.10",
            lyDo = "Khách gọi hotline xác nhận bị khóa nhầm"
        };

        (await publicClient.PostAsJsonAsync("/api/admin/tracking/unlock", unlockBody))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        (await staffNoPerm.PostAsJsonAsync("/api/admin/tracking/unlock", unlockBody))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var badIp = await admin.PostAsJsonAsync("/api/admin/tracking/unlock", new
        {
            requestId = Guid.NewGuid(),
            soDienThoai = "0901234567",
            ip = "not-an-ip",
            lyDo = "Sai IP"
        });
        badIp.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var ok = await admin.PostAsJsonAsync("/api/admin/tracking/unlock", unlockBody);
        ok.StatusCode.Should().Be(HttpStatusCode.OK);
        var ackEnv = await ok.Content.ReadFromJsonAsync<ApiResponse<Acknowledged>>(JsonOptions);
        ackEnv!.Data!.DaTiepNhan.Should().BeTrue();

        // Idempotent replay -> 200 OK; different payload -> 409 IDEMPOTENCY_CONFLICT
        (await admin.PostAsJsonAsync("/api/admin/tracking/unlock", unlockBody)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await admin.PostAsJsonAsync("/api/admin/tracking/unlock", new
        {
            requestId = reqId,
            soDienThoai = "0901234567",
            ip = "203.0.113.10",
            lyDo = "Khác lý do"
        })).StatusCode.Should().Be(HttpStatusCode.Conflict);

        // Unlocked pair can now look up valid TRK-1111, while WRONG999 still fails 404 (never bypasses pair!)
        (await publicClient.PostAsJsonAsync("/api/tracking/lookup", new
        {
            soDienThoai = "0901234567",
            trackingCode = "WRONG999"
        })).StatusCode.Should().Be(HttpStatusCode.NotFound);

        (await publicClient.PostAsJsonAsync("/api/tracking/lookup", new
        {
            soDienThoai = "0901234567",
            trackingCode = "TRK-1111"
        })).StatusCode.Should().Be(HttpStatusCode.OK);

        // Unrelated locked scope (Id = 99) remains locked, and unlock audit log is recorded
        using var verifyScope = factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
        var otherScope = await verifyDb.BaoVeTrackingSet.SingleAsync(x => x.Id == 99);
        otherScope.KhoaDen.Should().NotBeNull();
        var audit = await verifyDb.AuditLogSet.SingleAsync(a => a.HanhDong == "TRACKING_UNLOCK" && a.RequestId == reqId);
        audit.LyDo.Should().Be("Khách gọi hotline xác nhận bị khóa nhầm");
    }

    [Fact]
    public async Task E39_EnqueuesOutboxMail_AndProofIntegratesWithBookingProofService()
    {
        using var factory = AuthApplicationFactory.Create(SeedData);
        using var client = factory.CreateClient();

        // Now send BOTH BOOKING and EXISTING_PETS OTPs and verify compatibility with BookingProofService
        var bookingOtpId = Guid.NewGuid();
        var petOtpId = Guid.NewGuid();
        (await client.PostAsJsonAsync("/api/otp/challenges", new
        {
            requestId = bookingOtpId,
            mucDich = "BOOKING",
            soDienThoai = "0901234567",
            email = "master@petspa.vn"
        })).StatusCode.Should().Be(HttpStatusCode.Accepted);

        (await client.PostAsJsonAsync("/api/otp/challenges", new
        {
            requestId = petOtpId,
            mucDich = "EXISTING_PETS",
            soDienThoai = "0901234567",
            email = "master@petspa.vn"
        })).StatusCode.Should().Be(HttpStatusCode.Accepted);

        // Dummy challenge for an unknown customer MUST still return generic 202 (no error oracle) and enqueue nothing.
        var existingPetsUnknown = await client.PostAsJsonAsync("/api/otp/challenges", new
        {
            requestId = Guid.NewGuid(),
            mucDich = "EXISTING_PETS",
            soDienThoai = "0907778889",
            email = "oracle@petspa.vn"
        });
        existingPetsUnknown.StatusCode.Should().Be(HttpStatusCode.Accepted);
        SentOtps(factory).Should().HaveCount(2);

        var bookingVerify = await client.PostAsJsonAsync("/api/otp/verify", new { challengeId = bookingOtpId, maOtp = SentOtps(factory)[0].OtpCode });
        var petVerify = await client.PostAsJsonAsync("/api/otp/verify", new { challengeId = petOtpId, maOtp = SentOtps(factory)[1].OtpCode });
        var bookingProof = (await bookingVerify.Content.ReadFromJsonAsync<ApiResponse<OtpProofDto>>(JsonOptions))!.Data!.Proof;
        var petProof = (await petVerify.Content.ReadFromJsonAsync<ApiResponse<OtpProofDto>>(JsonOptions))!.Data!.Proof;

        using var proofScope = factory.Services.CreateScope();
        var proofService = proofScope.ServiceProvider.GetRequiredService<BookingProofService>();
        var requestDto = new BookingCreate(
            Guid.NewGuid(),
            new Contact("Nguyễn Văn A", "0901234567", "master@petspa.vn"),
            1,
            DateOnly.FromDateTime(DateTime.UtcNow).AddDays(2),
            [
                new PetSelection(
                    4.5m,
                    [new ServiceSelection { MaDichVu = 1, MaKhungGio = 1 }],
                    MaThuCung: 1)
            ],
            BookingProof: bookingProof,
            PetProof: petProof);

        var resolved = await proofService.ResolveAsync(requestDto, lockChallenges: false, CancellationToken.None);
        resolved.Should().NotBeNull();
        resolved!.CustomerId.Should().Be(1);
        resolved.Pets.Should().ContainKey(1);
        resolved.ChallengeIds.Should().HaveCount(2);

        // Once consumed (SuDungAt != null), E41 rejects the proof
        var proofDb = proofScope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
        await proofDb.OtpChallengeSet.Where(c => resolved.ChallengeIds.Contains(c.Id))
            .ForEachAsync(c => c.SuDungAt = DateTimeOffset.UtcNow);
        await proofDb.SaveChangesAsync();

        var afterConsumed = await client.PostAsJsonAsync("/api/verified-pets/lookup", new { petProof });
        afterConsumed.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    private static async Task SetOtpSettingAsync(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory, string json)
    {
        using var scope = factory.Services.CreateScope();
        await OtpTestSettings.SetAsync(scope.ServiceProvider.GetRequiredService<PetSpaDbContext>(), json);
    }

    [Theory]
    [InlineData("EXISTING_PETS", OtpTestSettings.Off)]
    [InlineData("BOOKING", OtpTestSettings.Off)]
    [InlineData("EXISTING_PETS", "{\"cocHotel\":false}")]
    [InlineData("BOOKING", "{\"cocHotel\":false}")]
    [InlineData("EXISTING_PETS", "{\"otpEmail\":\"yes\"}")]
    [InlineData("BOOKING", "[1,2]")]
    [InlineData("BOOKING", "not json")]
    public async Task E39_OtpNotEnabled_ReturnsDummy202_NoMailNoOutbox(string scope, string settingsJson)
    {
        using var factory = AuthApplicationFactory.Create(SeedData);
        await SetOtpSettingAsync(factory, settingsJson);
        using var client = factory.CreateClient();
        var id = Guid.NewGuid();

        var res = await client.PostAsJsonAsync("/api/otp/challenges", new
        {
            requestId = id, mucDich = scope, soDienThoai = "0901234567", email = "master@petspa.vn"
        });

        res.StatusCode.Should().Be(HttpStatusCode.Accepted);
        SentOtps(factory).Should().BeEmpty();
        using var check = factory.Services.CreateScope();
        var db = check.ServiceProvider.GetRequiredService<PetSpaDbContext>();
        (await db.EmailOutboxSet.CountAsync()).Should().Be(0);
        var row = await db.OtpChallengeSet.SingleAsync(c => c.RequestId == id);
        row.KhachHangId.Should().BeNull();

        // The dummy challenge can never be verified, even with the code a live challenge would have had.
        var code = factory.Services.GetRequiredService<OtpCodeDeriver>().Derive(id);
        (await client.PostAsJsonAsync("/api/otp/verify", new { challengeId = id, maOtp = code }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task E40_AfterOtpTurnedOff_ReturnsGenericOtpInvalid_NoProof()
    {
        using var factory = AuthApplicationFactory.Create(SeedData);
        using var client = factory.CreateClient();
        var id = Guid.NewGuid();
        (await client.PostAsJsonAsync("/api/otp/challenges", new
        {
            requestId = id, mucDich = "BOOKING", soDienThoai = "0901234567", email = "master@petspa.vn"
        })).StatusCode.Should().Be(HttpStatusCode.Accepted);
        var code = SentOtps(factory).Single().OtpCode;

        await SetOtpSettingAsync(factory, OtpTestSettings.Off);

        var res = await client.PostAsJsonAsync("/api/otp/verify", new { challengeId = id, maOtp = code });
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await res.Content.ReadFromJsonAsync<ApiResponse<OtpProofDto>>(JsonOptions);
        body!.Data.Should().BeNull();
        body.ErrorCode.Should().Be("OTP_INVALID");
        using var scope = factory.Services.CreateScope();
        var row = await scope.ServiceProvider.GetRequiredService<PetSpaDbContext>().OtpChallengeSet.SingleAsync(c => c.RequestId == id);
        row.ProofDigest.Should().BeNull();
    }

    [Fact]
    public async Task E41_AfterOtpTurnedOff_RejectsPreviouslyIssuedProof()
    {
        using var factory = AuthApplicationFactory.Create(SeedData);
        using var client = factory.CreateClient();
        var id = Guid.NewGuid();
        (await client.PostAsJsonAsync("/api/otp/challenges", new
        {
            requestId = id, mucDich = "EXISTING_PETS", soDienThoai = "0901234567", email = "master@petspa.vn"
        })).StatusCode.Should().Be(HttpStatusCode.Accepted);
        var verify = await client.PostAsJsonAsync("/api/otp/verify", new { challengeId = id, maOtp = SentOtps(factory).Single().OtpCode });
        var proof = (await verify.Content.ReadFromJsonAsync<ApiResponse<OtpProofDto>>(JsonOptions))!.Data!.Proof;
        (await client.PostAsJsonAsync("/api/verified-pets/lookup", new { petProof = proof })).StatusCode.Should().Be(HttpStatusCode.OK);

        await SetOtpSettingAsync(factory, OtpTestSettings.Off);

        (await client.PostAsJsonAsync("/api/verified-pets/lookup", new { petProof = proof })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
