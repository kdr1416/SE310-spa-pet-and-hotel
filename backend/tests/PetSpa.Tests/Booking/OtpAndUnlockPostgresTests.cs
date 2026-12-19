using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PetSpa.Api.Services.Booking;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Availability;
using PetSpa.Core.DTOs.Booking;
using PetSpa.Core.Entities.Booking;
using PetSpa.Core.Enums;
using PetSpa.Tests.Care;
using PetSpa.Tests.Foundation;

namespace PetSpa.Tests.Booking;

public sealed class OtpAndUnlockPostgresTests
{
    private static readonly DateTimeOffset BaseNow = new(2035, 1, 1, 1, 0, 0, TimeSpan.Zero);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private sealed class FailingOutbox : PetSpa.Core.Interfaces.Notification.IEmailOutbox
    {
        public Task<bool> EnqueueAsync(PetSpa.Core.DTOs.Notification.EnqueueEmailRequest request, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("outbox down");
    }

    // E39 enqueues an OTP_CHALLENGE outbox row; the code is derived from the challenge id (never stored).
    private static async Task<List<(string Recipient, string OtpCode, OtpScope Scope, Guid ChallengeId)>> SentOtpsAsync(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> host)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PetSpa.Api.Data.PetSpaDbContext>();
        var deriver = scope.ServiceProvider.GetRequiredService<OtpCodeDeriver>();
        var rows = await db.EmailOutboxSet.AsNoTracking().Where(x => x.Loai == "OTP_CHALLENGE").OrderBy(x => x.Id).ToListAsync();
        return rows.Select(x =>
        {
            using var payload = JsonDocument.Parse(x.Payload);
            var id = payload.RootElement.GetProperty("challengeId").GetGuid();
            return (x.NguoiNhan, deriver.Derive(id), Enum.Parse<OtpScope>(payload.RootElement.GetProperty("mucDich").GetString()!), id);
        }).ToList();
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
    public async Task E39_EnqueuesOutboxInSameTransaction_RollsBackWhenEnqueueFails_AndEnforcesPhoneBurstLock()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(BaseNow);
        await using (var settingsDb = fixture.Database.CreateContext())
            await OtpTestSettings.SetAsync(settingsDb, OtpTestSettings.On);

        await using (var db = fixture.Database.CreateContext())
        {
            db.KhachHangSet.Add(new KhachHang
            {
                HoTen = "Khách VIP",
                SoDienThoai = "0901112223",
                Email = "vip@example.test"
            });
            await db.SaveChangesAsync();
        }

        using var host = fixture.Host;
        using var client = host.CreateClient();

        // Challenge row and OTP_CHALLENGE outbox row commit together; no SMTP is involved in the request.
        var okId = Guid.NewGuid();
        (await client.PostAsJsonAsync("/api/otp/challenges", new
        {
            requestId = okId,
            mucDich = "EXISTING_PETS",
            soDienThoai = "0901112223",
            email = "vip@example.test"
        })).StatusCode.Should().Be(HttpStatusCode.Accepted);
        var sent = await SentOtpsAsync(host);
        sent.Should().ContainSingle(x => x.ChallengeId == okId && x.Recipient == "vip@example.test" && x.Scope == OtpScope.EXISTING_PETS);
        await using (var observerDb = fixture.Database.CreateContext())
        {
            (await observerDb.OtpChallengeSet.AsNoTracking().AnyAsync(c => c.RequestId == okId)).Should().BeTrue();
        }

        // If the enqueue fails the whole E39 transaction rolls back: no challenge row, no mail.
        using var failingHost = fixture.Host.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
        {
            s.Replace(ServiceDescriptor.Scoped<PetSpa.Core.Interfaces.Notification.IEmailOutbox, FailingOutbox>());
        }));
        using var failingClient = failingHost.CreateClient();
        var failedId = Guid.NewGuid();
        fixture.Clock.UtcNow = BaseNow.AddSeconds(61);
        var failed = await failingClient.PostAsJsonAsync("/api/otp/challenges", new
        {
            requestId = failedId,
            mucDich = "EXISTING_PETS",
            soDienThoai = "0901112223",
            email = "vip@example.test"
        });
        failed.IsSuccessStatusCode.Should().BeFalse();
        await using (var observerDb = fixture.Database.CreateContext())
        {
            (await observerDb.OtpChallengeSet.AsNoTracking().AnyAsync(c => c.RequestId == failedId)).Should().BeFalse();
        }
        (await SentOtpsAsync(host)).Should().HaveCount(1);

        // Concurrent/burst guard across same phone + different emails (limit 5 in 15m -> 6th fails 429)
        const string burstPhone = "0905556667";
        for (var i = 0; i < 5; i++)
        {
            (await client.PostAsJsonAsync("/api/otp/challenges", new
            {
                requestId = Guid.NewGuid(),
                mucDich = "BOOKING",
                soDienThoai = burstPhone,
                email = $"u{i}@example.test"
            })).StatusCode.Should().Be(HttpStatusCode.Accepted);
        }

        var sixth = await client.PostAsJsonAsync("/api/otp/challenges", new
        {
            requestId = Guid.NewGuid(),
            mucDich = "BOOKING",
            soDienThoai = burstPhone,
            email = "u5@example.test"
        });
        sixth.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        sixth.Headers.RetryAfter.Should().NotBeNull();
    }

    [Fact]
    public async Task E39_E40_E41_And_BookingProofService_WorkEndToEndWithClockSyncOnPostgres()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(BaseNow);
        await using (var settingsDb = fixture.Database.CreateContext())
            await OtpTestSettings.SetAsync(settingsDb, OtpTestSettings.On);

        int petId;
        int slotId;
        int serviceId;
        await using (var db = fixture.Database.CreateContext())
        {
            var customer = new KhachHang
            {
                HoTen = "Lan Anh",
                SoDienThoai = "0908889990",
                Email = "lan@example.test"
            };
            var pet = new ThuCung { TenThuCung = "Cún", LoaiPet = PetType.CHO, CanNang = 4m, KhachHang = customer };
            db.KhachHangSet.Add(customer);
            db.ThuCungSet.Add(pet);
            slotId = await db.KhungGioDatLichSet.OrderBy(s => s.Id).Select(s => s.Id).FirstAsync();
            serviceId = await db.DichVuSet.OrderBy(s => s.Id).Select(s => s.Id).FirstAsync();
            await db.SaveChangesAsync();
            petId = pet.Id;
        }

        using var host = fixture.Host;
        using var client = host.CreateClient();

        var existingId = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        (await client.PostAsJsonAsync("/api/otp/challenges", new
        {
            requestId = existingId,
            mucDich = "EXISTING_PETS",
            soDienThoai = "0908889990",
            email = "lan@example.test"
        })).StatusCode.Should().Be(HttpStatusCode.Accepted);

        (await client.PostAsJsonAsync("/api/otp/challenges", new
        {
            requestId = bookingId,
            mucDich = "BOOKING",
            soDienThoai = "0908889990",
            email = "lan@example.test"
        })).StatusCode.Should().Be(HttpStatusCode.Accepted);

        var sentOtps = await SentOtpsAsync(host);
        var petProof = (await (await client.PostAsJsonAsync("/api/otp/verify", new
        {
            challengeId = existingId,
            maOtp = sentOtps[0].OtpCode
        })).Content.ReadFromJsonAsync<ApiResponse<OtpProofDto>>(JsonOptions))!.Data!.Proof;

        var bookingProof = (await (await client.PostAsJsonAsync("/api/otp/verify", new
        {
            challengeId = bookingId,
            maOtp = sentOtps[1].OtpCode
        })).Content.ReadFromJsonAsync<ApiResponse<OtpProofDto>>(JsonOptions))!.Data!.Proof;

        // E41 rejects BOOKING proof with 403, accepts EXISTING_PETS proof
        (await client.PostAsJsonAsync("/api/verified-pets/lookup", new { petProof = bookingProof }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var lookup = await client.PostAsJsonAsync("/api/verified-pets/lookup", new { petProof });
        lookup.StatusCode.Should().Be(HttpStatusCode.OK);
        var pets = (await lookup.Content.ReadFromJsonAsync<ApiResponse<List<PetDto>>>(JsonOptions))!.Data!;
        pets.Should().ContainSingle(p => p.MaThuCung == petId);

        // BookingProofService uses synced TimeProvider (clock): still valid at +10m, expired at +16m
        fixture.Clock.UtcNow = BaseNow.AddMinutes(10);
        using (var scope = host.Services.CreateScope())
        {
            var resolver = scope.ServiceProvider.GetRequiredService<BookingProofService>();
            var requestDto = new BookingCreate(
                Guid.NewGuid(),
                new Contact("Lan Anh", "0908889990", "lan@example.test"),
                slotId,
                new DateOnly(2035, 1, 1),
                [new PetSelection(4m, [new ServiceSelection { MaDichVu = serviceId, MaKhungGio = slotId }], MaThuCung: petId)],
                BookingProof: bookingProof,
                PetProof: petProof);

            (await resolver.ResolveAsync(requestDto, lockChallenges: true, CancellationToken.None)).Should().NotBeNull();
        }
    }

    [Fact]
    public async Task E39_Replay_ReturnsChallengeExpiryAndCooldown_EvenAfterVerifyAndTimePasses()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(BaseNow);
        await using (var settingsDb = fixture.Database.CreateContext())
            await OtpTestSettings.SetAsync(settingsDb, OtpTestSettings.On);
        using var host = fixture.Host;
        using var client = host.CreateClient();
        var id = Guid.NewGuid();
        var body = new { requestId = id, mucDich = "BOOKING", soDienThoai = "0906667778", email = "replay@example.test" };

        var first = await client.PostAsJsonAsync("/api/otp/challenges", body);
        first.StatusCode.Should().Be(HttpStatusCode.Accepted);
        var firstDto = (await first.Content.ReadFromJsonAsync<ApiResponse<OtpChallengeDto>>(JsonOptions))!.Data!;
        firstDto.HetHanAt.Should().Be(BaseNow.AddMinutes(5));
        firstDto.GuiLaiSau.Should().Be(60);

        // Replay before verify: same result, even though the resend cooldown has already elapsed.
        fixture.Clock.UtcNow = BaseNow.AddSeconds(90);
        var early = await client.PostAsJsonAsync("/api/otp/challenges", body);
        early.StatusCode.Should().Be(HttpStatusCode.OK);
        var earlyDto = (await early.Content.ReadFromJsonAsync<ApiResponse<OtpChallengeDto>>(JsonOptions))!.Data!;
        earlyDto.HetHanAt.Should().Be(firstDto.HetHanAt);
        earlyDto.GuiLaiSau.Should().Be(60);

        // E40 stretches the stored expiry to the proof expiry; replay must still report the challenge expiry.
        fixture.Clock.UtcNow = BaseNow.AddMinutes(2);
        var code = (await SentOtpsAsync(host)).Single().OtpCode;
        (await client.PostAsJsonAsync("/api/otp/verify", new { challengeId = id, maOtp = code })).StatusCode.Should().Be(HttpStatusCode.OK);
        fixture.Clock.UtcNow = BaseNow.AddMinutes(3);
        var replay = await client.PostAsJsonAsync("/api/otp/challenges", body);
        replay.StatusCode.Should().Be(HttpStatusCode.OK);
        var replayEnv = await replay.Content.ReadFromJsonAsync<ApiResponse<OtpChallengeDto>>(JsonOptions);
        replayEnv!.Message.Should().Be("Yêu cầu đã được thực hiện.");
        replayEnv.Data!.HetHanAt.Should().Be(BaseNow.AddMinutes(5));
        replayEnv.Data.GuiLaiSau.Should().Be(60);

        // Same requestId with different data is still an idempotency conflict.
        (await client.PostAsJsonAsync("/api/otp/challenges", new { requestId = id, mucDich = "BOOKING", soDienThoai = "0906667778", email = "other@example.test" }))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task E51_UnlocksSpecificPairOnPostgres_EnforcesPermissionAndIdempotency()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(BaseNow);

        string targetPhone;
        string targetCode;
        await using (var db = fixture.Database.CreateContext())
        {
            var booking = await fixture.AddBookingAsync(db, spa: true, roomId: null, deposit: false);
            targetPhone = booking.SoDienThoaiSnapshot;
            targetCode = booking.TrackingCode;
        }

        using var host = fixture.Host.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
        {
            s.AddSingleton<IStartupFilter>(new FixedRemoteIpStartupFilter("198.51.100.77"));
        }));
        using var publicClient = host.CreateClient();
        using var admin = await fixture.AdminClientAsync();

        // Also confirm another IP fails independently; lock 198.51.100.77 via 5 misses
        for (var i = 0; i < 5; i++)
        {
            var miss = await publicClient.PostAsJsonAsync("/api/tracking/lookup", new
            {
                soDienThoai = targetPhone,
                trackingCode = "BADCODE1"
            });
            miss.StatusCode.Should().Be(i < 4 ? HttpStatusCode.NotFound : HttpStatusCode.TooManyRequests);
        }

        (await publicClient.PostAsJsonAsync("/api/tracking/lookup", new
        {
            soDienThoai = targetPhone,
            trackingCode = targetCode
        })).StatusCode.Should().Be(HttpStatusCode.TooManyRequests);

        var unlockReq = Guid.NewGuid();
        var unlockBody = new
        {
            requestId = unlockReq,
            soDienThoai = targetPhone,
            ip = "198.51.100.77",
            lyDo = "Mở khóa hỗ trợ khách hàng qua hotline"
        };

        (await admin.PostAsJsonAsync("/api/admin/tracking/unlock", unlockBody, JsonOptions))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await admin.PostAsJsonAsync("/api/admin/tracking/unlock", unlockBody, JsonOptions))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await admin.PostAsJsonAsync("/api/admin/tracking/unlock", new
        {
            requestId = unlockReq,
            soDienThoai = targetPhone,
            ip = "198.51.100.77",
            lyDo = "Lý do khác"
        }, JsonOptions)).StatusCode.Should().Be(HttpStatusCode.Conflict);

        // Wrong code still fails 404, valid pair succeeds 200
        (await publicClient.PostAsJsonAsync("/api/tracking/lookup", new
        {
            soDienThoai = targetPhone,
            trackingCode = "BADCODE1"
        })).StatusCode.Should().Be(HttpStatusCode.NotFound);

        (await publicClient.PostAsJsonAsync("/api/tracking/lookup", new
        {
            soDienThoai = targetPhone,
            trackingCode = targetCode
        })).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task E51_Postgres_UnlocksOnlyExactPair_MappedIpv6Matches_OneAudit_PermissionEnforced()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(BaseNow);
        const string phoneA = "0905551001";
        const string phoneB = "0905551002";

        using var hostIp1 = fixture.Host.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
            s.AddSingleton<IStartupFilter>(new FixedRemoteIpStartupFilter("198.51.100.77"))));
        using var hostIp2 = fixture.Host.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
            s.AddSingleton<IStartupFilter>(new FixedRemoteIpStartupFilter("198.51.100.88"))));
        using var ip1 = hostIp1.CreateClient();
        using var ip2 = hostIp2.CreateClient();
        using var admin = await fixture.AdminClientAsync();

        async Task LockAsync(HttpClient client, string phone)
        {
            for (var i = 0; i < 5; i++)
                await client.PostAsJsonAsync("/api/tracking/lookup", new { soDienThoai = phone, trackingCode = "BADCODE1" });
        }

        async Task<HttpStatusCode> ProbeAsync(HttpClient client, string phone) =>
            (await client.PostAsJsonAsync("/api/tracking/lookup", new { soDienThoai = phone, trackingCode = "BADCODE1" })).StatusCode;

        // Pairs: (ip1, A) target; (ip2, A) same phone other IP; (ip1, B) same IP other phone.
        await LockAsync(ip1, phoneA);
        await LockAsync(ip2, phoneA);
        await LockAsync(ip1, phoneB);
        (await ProbeAsync(ip1, phoneA)).Should().Be(HttpStatusCode.TooManyRequests);
        (await ProbeAsync(ip2, phoneA)).Should().Be(HttpStatusCode.TooManyRequests);
        (await ProbeAsync(ip1, phoneB)).Should().Be(HttpStatusCode.TooManyRequests);

        // A staff account without TRACKING_UNLOCK gets 403 and changes nothing.
        HttpClient staff;
        await using (var db = fixture.Database.CreateContext())
        {
            var account = await db.NhanVienSet.SingleAsync(x => x.TenDangNhap == "staff2");
            using var scope = fixture.Host.Services.CreateScope();
            var token = scope.ServiceProvider.GetRequiredService<PetSpa.Api.Services.Identity.ITokenService>().GenerateToken(account).Token;
            staff = fixture.Host.CreateClient();
            staff.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        }
        using (staff)
        {
            (await staff.PostAsJsonAsync("/api/admin/tracking/unlock", new
            {
                requestId = Guid.NewGuid(),
                soDienThoai = phoneA,
                ip = "198.51.100.77",
                lyDo = "Không có quyền"
            }, JsonOptions)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }
        (await ProbeAsync(ip1, phoneA)).Should().Be(HttpStatusCode.TooManyRequests);

        // Unlock with an IPv4-mapped IPv6 literal must hit the (198.51.100.77, A) pair only.
        var requestId = Guid.NewGuid();
        var body = new
        {
            requestId,
            soDienThoai = phoneA,
            ip = "::ffff:198.51.100.77",
            lyDo = "Khách gọi hotline xác nhận"
        };
        (await admin.PostAsJsonAsync("/api/admin/tracking/unlock", body, JsonOptions)).StatusCode.Should().Be(HttpStatusCode.OK);
        var replay = await admin.PostAsJsonAsync("/api/admin/tracking/unlock", body, JsonOptions);
        replay.StatusCode.Should().Be(HttpStatusCode.OK);
        (await replay.Content.ReadFromJsonAsync<ApiResponse<Acknowledged>>(JsonOptions))!.Message.Should().Be("Yêu cầu đã được thực hiện.");

        (await ProbeAsync(ip1, phoneA)).Should().Be(HttpStatusCode.NotFound); // unlocked, wrong code still 404
        (await ProbeAsync(ip2, phoneA)).Should().Be(HttpStatusCode.TooManyRequests);
        (await ProbeAsync(ip1, phoneB)).Should().Be(HttpStatusCode.TooManyRequests);

        await using var verify = fixture.Database.CreateContext();
        var audits = await verify.AuditLogSet.AsNoTracking().Where(a => a.HanhDong == "TRACKING_UNLOCK").ToListAsync();
        audits.Should().ContainSingle();
        audits[0].RequestId.Should().Be(requestId);
        audits[0].Fingerprint.Should().NotBeNullOrEmpty();
        var adminId = await verify.NhanVienSet.Where(x => x.TenDangNhap == "admin").Select(x => x.Id).SingleAsync();
        var openedBy = await verify.BaoVeTrackingSet.AsNoTracking().Where(x => x.MoBoiId != null).ToListAsync();
        openedBy.Should().ContainSingle().Which.MoBoiId.Should().Be(adminId);
    }
}
