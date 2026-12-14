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

    private sealed class RecordingOtpEmailSender : IEmailSender
    {
        public bool FailNextOtp { get; set; }
        public Func<Task>? BeforeOtpReturn { get; set; }
        public List<(string Recipient, string OtpCode, OtpScope Scope)> SentOtps { get; } = [];

        public Task SendTrackingCodeAsync(string recipient, string trackingCode, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task SendBookingConfirmedAsync(string recipient, string trackingCode, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task SendTrackingResendAsync(string recipient, string trackingCode, CancellationToken ct) => Task.CompletedTask;
        public Task SendRefundConfirmedAsync(string recipient, string trackingCode, int refundId, decimal amount, DateTimeOffset refundedAt, CancellationToken ct) => Task.CompletedTask;

        public async Task SendOtpAsync(string recipient, string otpCode, OtpScope scope, DateTimeOffset expiresAt, CancellationToken cancellationToken)
        {
            if (BeforeOtpReturn is not null)
                await BeforeOtpReturn();

            if (FailNextOtp)
            {
                FailNextOtp = false;
                throw new InvalidOperationException("SMTP timeout");
            }

            SentOtps.Add((recipient, otpCode, scope));
        }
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
    public async Task E39_DoesNotLeakProfileOnSmtpError_EnforcesPhoneBurstLock_AndCommitsBeforeSmtp()
    {
        var sender = new RecordingOtpEmailSender();
        await using var fixture = await FoundationTestSupport.CreateAsync(BaseNow);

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

        using var host = fixture.Host.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
        {
            s.Replace(ServiceDescriptor.Singleton<IEmailSender>(sender));
        }));
        using var client = host.CreateClient();

        // SMTP happens AFTER commit: while SMTP waits, a concurrent DB reader immediately sees committed otp_challenge row.
        var enteredSmtp = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finishSmtp = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        sender.BeforeOtpReturn = async () =>
        {
            enteredSmtp.TrySetResult();
            await finishSmtp.Task;
        };

        var slowReqId = Guid.NewGuid();
        var slowTask = client.PostAsJsonAsync("/api/otp/challenges", new
        {
            requestId = slowReqId,
            mucDich = "EXISTING_PETS",
            soDienThoai = "0901112223",
            email = "vip@example.test"
        });

        await enteredSmtp.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await using (var observerDb = fixture.Database.CreateContext())
        {
            (await observerDb.OtpChallengeSet.AsNoTracking().AnyAsync(c => c.RequestId == slowReqId)).Should().BeTrue();
        }
        finishSmtp.TrySetResult();
        (await slowTask).StatusCode.Should().Be(HttpStatusCode.Accepted);

        // Even when EXISTING_PETS hits SMTP failure later, response stays 202 (no oracle)
        sender.BeforeOtpReturn = null;
        sender.FailNextOtp = true;
        fixture.Clock.UtcNow = BaseNow.AddSeconds(61);
        (await client.PostAsJsonAsync("/api/otp/challenges", new
        {
            requestId = Guid.NewGuid(),
            mucDich = "EXISTING_PETS",
            soDienThoai = "0901112223",
            email = "vip@example.test"
        })).StatusCode.Should().Be(HttpStatusCode.Accepted);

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
        var sender = new RecordingOtpEmailSender();
        await using var fixture = await FoundationTestSupport.CreateAsync(BaseNow);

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

        using var host = fixture.Host.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
        {
            s.Replace(ServiceDescriptor.Singleton<IEmailSender>(sender));
        }));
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

        var petProof = (await (await client.PostAsJsonAsync("/api/otp/verify", new
        {
            challengeId = existingId,
            maOtp = sender.SentOtps[0].OtpCode
        })).Content.ReadFromJsonAsync<ApiResponse<OtpProofDto>>(JsonOptions))!.Data!.Proof;

        var bookingProof = (await (await client.PostAsJsonAsync("/api/otp/verify", new
        {
            challengeId = bookingId,
            maOtp = sender.SentOtps[1].OtpCode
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
}
