using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PetSpa.Api.Data;
using PetSpa.Api.Services.Booking;
using PetSpa.Core.Entities.Identity;
using PetSpa.Core.Entities.Scheduling;
using PetSpa.Tests.Infrastructure;

namespace PetSpa.Tests.Booking;

public sealed class OtpCodeDeriverTests
{
    private static OtpCodeDeriver Deriver(string secret) => new(new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["Otp:SecretKey"] = secret }).Build());

    [Fact]
    public void Derive_IsDeterministic_SixDigits_AndDiffersPerChallenge()
    {
        var deriver = Deriver("unit-test-otp-secret");
        var id = Guid.NewGuid();

        deriver.Derive(id).Should().Be(deriver.Derive(id)).And.MatchRegex("^[0-9]{6}$");
        Enumerable.Range(0, 20).Select(_ => deriver.Derive(Guid.NewGuid())).Distinct().Count().Should().BeGreaterThan(1);
    }

    [Fact]
    public void Derive_DependsOnSecret_AndFallsBackThroughKeyChain()
    {
        var id = Guid.NewGuid();
        var codes = Enumerable.Range(0, 10).Select(i => (Deriver("secret-" + i).Derive(id))).Distinct().Count();
        codes.Should().BeGreaterThan(1);

        var jwtOnly = new OtpCodeDeriver(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Jwt:SecretKey"] = "jwt-secret" }).Build());
        jwtOnly.Derive(id).Should().MatchRegex("^[0-9]{6}$");

        var none = new OtpCodeDeriver(new ConfigurationBuilder().Build());
        var act = () => none.Derive(id);
        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public async Task E40_AcceptsDerivedCode_AndRejectsNeighbourCode()
    {
        using var factory = AuthApplicationFactory.Create(db =>
        {
            db.CauHinhHeThongSet.RemoveRange(db.CauHinhHeThongSet.Where(x => x.Khoa == "EXTENSION_SETTINGS"));
            db.CauHinhHeThongSet.Add(new CauHinhHeThong
            {
                Khoa = "EXTENSION_SETTINGS", GiaTri = "{\"otpEmail\":true,\"cocHotel\":false,\"giuCho\":false}", PhienBan = 1, SuaBoiId = 1
            });
            db.SaveChanges();
        });
        using var client = factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
            s.Replace(ServiceDescriptor.Singleton<IEmailSender>(new NoopEmail())))).CreateClient();
        var id = Guid.NewGuid();
        (await client.PostAsJsonAsync("/api/otp/challenges", new
        {
            requestId = id, mucDich = "BOOKING", soDienThoai = "0901112233", email = "new@example.test"
        })).StatusCode.Should().Be(HttpStatusCode.Accepted);

        var code = factory.Services.GetRequiredService<OtpCodeDeriver>().Derive(id);
        var neighbour = ((int.Parse(code) + 1) % 1_000_000).ToString("D6");

        (await client.PostAsJsonAsync("/api/otp/verify", new { challengeId = id, maOtp = neighbour }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await client.PostAsJsonAsync("/api/otp/verify", new { challengeId = id, maOtp = code }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private sealed class NoopEmail : IEmailSender
    {
        public Task SendTrackingCodeAsync(string recipient, string trackingCode, CancellationToken ct) => Task.CompletedTask;
        public Task SendBookingConfirmedAsync(string recipient, string trackingCode, CancellationToken ct) => Task.CompletedTask;
        public Task SendTrackingResendAsync(string recipient, string trackingCode, CancellationToken ct) => Task.CompletedTask;
        public Task SendRefundConfirmedAsync(string recipient, string trackingCode, int refundId, decimal amount, DateTimeOffset refundedAt, CancellationToken ct) => Task.CompletedTask;
    }
}
