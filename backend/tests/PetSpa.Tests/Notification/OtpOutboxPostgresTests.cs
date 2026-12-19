using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PetSpa.Api.Data;
using PetSpa.Api.Services.Booking;
using PetSpa.Api.Services.Notification;
using PetSpa.Core.DTOs.Notification;
using PetSpa.Core.Entities.Identity;
using PetSpa.Core.Entities.Notification;
using PetSpa.Core.Enums;
using PetSpa.Tests.Foundation;

namespace PetSpa.Tests.Notification;

public sealed class OtpOutboxPostgresTests
{
    private static readonly DateTimeOffset Now = new(2035, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static IConfiguration Config => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["PublicBaseUrl"] = "https://petspa.example.test", ["Otp:SecretKey"] = "otp-outbox-test-secret"
    }).Build();

    private static ServiceProvider Services(FoundationFixture fixture, IOutboxEmailSender sender) => new ServiceCollection()
        .AddDbContext<PetSpaDbContext>(o => o.UseNpgsql(fixture.Database.ConnectionString))
        .AddSingleton(Config).AddSingleton<OtpCodeDeriver>().AddScoped<EmailTemplateRenderer>()
        .AddSingleton(sender).BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

    private static async Task<(Guid Id, int RowId)> AddOtpRowAsync(FoundationFixture fixture, Action<OtpChallenge>? tweak = null, bool withChallenge = true)
    {
        var id = Guid.NewGuid();
        await using var db = fixture.Database.CreateContext();
        if (withChallenge)
        {
            var challenge = new OtpChallenge
            {
                RequestId = id, MucDich = OtpScope.BOOKING, Email = "user@example.test", SoDienThoai = "0901112233",
                OtpDigest = "digest", HetHanAt = Now.AddMinutes(5), GuiLaiSau = Now.AddSeconds(60), CreatedAt = Now, UpdatedAt = Now
            };
            tweak?.Invoke(challenge);
            db.OtpChallengeSet.Add(challenge);
        }
        var row = new EmailOutbox
        {
            Loai = "OTP_CHALLENGE", DonDatLichId = null, NguoiNhan = "user@example.test", GuiLucSomNhat = Now, CreatedAt = Now,
            DedupeKey = $"OTP_CHALLENGE:{id:N}", Payload = JsonSerializer.Serialize(new { challengeId = id, mucDich = "BOOKING" })
        };
        db.EmailOutboxSet.Add(row);
        await db.SaveChangesAsync();
        return (id, row.Id);
    }

    [Fact]
    public async Task OtpOutbox_Enqueue_StoresOnlyChallengeIdAndScope_WithoutBooking_AndDeduplicates()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        await using var db = fixture.Database.CreateContext();
        var service = new EmailOutboxService(db, fixture.Clock);
        var id = Guid.NewGuid();
        var request = new EnqueueEmailRequest("OTP_CHALLENGE") { ChallengeId = id, MucDich = "BOOKING", Recipient = "user@example.test" };

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.EnqueueAsync(request));
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            Assert.True(await service.EnqueueAsync(request));
            Assert.False(await service.EnqueueAsync(request));
            await tx.CommitAsync();
        }
        var row = await db.EmailOutboxSet.SingleAsync();
        Assert.Equal("OTP_CHALLENGE", row.Loai);
        Assert.Null(row.DonDatLichId);
        Assert.Equal("user@example.test", row.NguoiNhan);
        Assert.Equal($"OTP_CHALLENGE:{id:N}", row.DedupeKey);
        using var payload = JsonDocument.Parse(row.Payload);
        Assert.Equal(["challengeId", "mucDich"], payload.RootElement.EnumerateObject().Select(x => x.Name).Order().ToArray());
        Assert.DoesNotContain("user@example.test", row.Payload);
        Assert.DoesNotContain(new OtpCodeDeriver(Config).Derive(id), row.Payload);

        await using var tx2 = await db.Database.BeginTransactionAsync();
        await Assert.ThrowsAsync<ArgumentException>(() => service.EnqueueAsync(request with { Recipient = null }));
        await Assert.ThrowsAsync<ArgumentException>(() => service.EnqueueAsync(new("OTP_CHALLENGE", 1) { ChallengeId = Guid.NewGuid(), MucDich = "BOOKING", Recipient = "a@example.test" }));
    }

    [Fact]
    public async Task OtpOutbox_Render_ContainsDerivedCode_AndNeedsNoBooking()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (id, rowId) = await AddOtpRowAsync(fixture);
        await using var db = fixture.Database.CreateContext();
        var row = await db.EmailOutboxSet.SingleAsync(x => x.Id == rowId);

        var email = await new EmailTemplateRenderer(db, Config, new OtpCodeDeriver(Config)).RenderAsync(row);

        var code = new OtpCodeDeriver(Config).Derive(id);
        Assert.Contains(code, email.TextBody);
        Assert.Contains(code, email.HtmlBody);
        Assert.Contains("OTP", email.Subject);
        Assert.DoesNotContain("tracking?code", email.HtmlBody);
    }

    [Fact]
    public async Task OtpOutbox_Worker_SendsFreshChallenge()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (id, rowId) = await AddOtpRowAsync(fixture);
        var sent = new List<(string To, RenderedEmail Mail)>();
        using var services = Services(fixture, new EmailOutboxWorkerTests.Sender((to, mail, _) => { sent.Add((to, mail)); return Task.CompletedTask; }));
        using var worker = EmailOutboxWorkerTests.Worker(services, fixture.Clock);

        Assert.Equal(1, await worker.ProcessBatchAsync());

        Assert.Equal("user@example.test", Assert.Single(sent).To);
        Assert.Contains(new OtpCodeDeriver(Config).Derive(id), sent[0].Mail.TextBody);
        await using var db = fixture.Database.CreateContext();
        Assert.Equal(EmailOutboxStatus.SENT, (await db.EmailOutboxSet.SingleAsync(x => x.Id == rowId)).TrangThai);
    }

    [Theory]
    [InlineData("expired", "OTP_EXPIRED")]
    [InlineData("used", "OTP_ALREADY_USED")]
    [InlineData("proof", "OTP_ALREADY_USED")]
    [InlineData("missing", "OTP_CHALLENGE_MISSING")]
    public async Task OtpOutbox_Worker_SkipsStaleChallenge_AsDead_WithoutRenderingOrSending(string state, string expectedCode)
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (_, rowId) = await AddOtpRowAsync(fixture, c =>
        {
            if (state == "expired") c.HetHanAt = Now.AddSeconds(-1);
            if (state == "used") c.SuDungAt = Now.AddSeconds(-5);
            if (state == "proof") { c.ProofDigest = "proof"; c.HetHanAt = Now.AddMinutes(15); }
        }, withChallenge: state != "missing");
        var calls = 0;
        using var services = Services(fixture, new EmailOutboxWorkerTests.Sender((_, _, _) => { calls++; return Task.CompletedTask; }));
        using var worker = EmailOutboxWorkerTests.Worker(services, fixture.Clock);

        Assert.Equal(1, await worker.ProcessBatchAsync());

        Assert.Equal(0, calls);
        await using var db = fixture.Database.CreateContext();
        var row = await db.EmailOutboxSet.SingleAsync(x => x.Id == rowId);
        Assert.Equal(EmailOutboxStatus.DEAD, row.TrangThai);
        Assert.Equal(expectedCode, row.LoiCuoi);
        Assert.Equal(0, row.SoLanThu);
        Assert.Null(row.KhoaDen);
    }
}
