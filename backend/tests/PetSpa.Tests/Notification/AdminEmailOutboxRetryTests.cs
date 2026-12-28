using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PetSpa.Api.Services.Notification;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Notification;
using PetSpa.Core.Entities.Identity;
using PetSpa.Core.Enums;
using PetSpa.Core.Interfaces.Notification;
using PetSpa.Tests.Foundation;
using static PetSpa.Tests.Notification.OutboxAdminTestSupport;

namespace PetSpa.Tests.Notification;

public sealed class AdminEmailOutboxRetryTests
{
    private static string Url(object id) => $"/api/admin/email-outbox/{id}/retry";

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, object id, Guid? requestId = null) =>
        client.PostAsJsonAsync(Url(id), new { requestId = requestId ?? Guid.NewGuid() });

    private static async Task<(int Status, ApiResponse<EmailOutboxItem>? Body, string Raw)> RetryAsync(
        HttpClient client, object id, Guid? requestId = null) =>
        await ReadAsync<EmailOutboxItem>(await PostAsync(client, id, requestId));

    private static async Task<int> AuditCountAsync(FoundationFixture fixture)
    {
        await using var db = fixture.Database.CreateContext();
        return await db.AuditLogSet.CountAsync(x => x.HanhDong == "EMAIL_OUTBOX_RETRY");
    }

    [Fact]
    public async Task Authorization_UsesDatabaseGrantOnly()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var booking = await BookingIdAsync(fixture);
        var id = await AddRowAsync(fixture, booking);
        using var anonymous = fixture.Host.CreateClient();
        var (inactive, _) = await ActorAsync(fixture, "off", Role.ADMIN, active: false);
        var (noGrant, _) = await ActorAsync(fixture, "nogrant", Role.ADMIN, systemConfig: false);
        var (revoked, revokedId) = await ActorAsync(fixture, "revoked", Role.STAFF);

        Assert.Equal(401, (int)(await PostAsync(anonymous, id)).StatusCode);
        Assert.Equal(403, (await RetryAsync(inactive, id)).Status);
        var denied = await RetryAsync(noGrant, id);
        Assert.Equal(403, denied.Status);
        Assert.Equal("FORBIDDEN", denied.Body!.ErrorCode);
        Assert.Equal(403, (await RetryAsync(noGrant, 0)).Status);   // existence and validation never leak before 403
        Assert.Equal(403, (await RetryAsync(noGrant, 999_999)).Status);

        await RevokeSystemConfigAsync(fixture, revokedId);
        Assert.Equal(403, (await RetryAsync(revoked, id)).Status);
        Assert.Equal(0, await AuditCountAsync(fixture));
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("99999999999")]   // overflows Int32
    [InlineData("-1")]
    [InlineData("0")]
    [InlineData("1.5")]
    public async Task AuthorizationMatrix_MalformedRouteId_NeverLeaksValidationBeforeAuthorization(string id)
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var booking = await BookingIdAsync(fixture);
        await AddRowAsync(fixture, booking);
        using var anonymous = fixture.Host.CreateClient();
        var (inactive, _) = await ActorAsync(fixture, "off", Role.ADMIN, active: false);
        var (noGrant, _) = await ActorAsync(fixture, "nogrant", Role.ADMIN, systemConfig: false);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);

        Assert.Equal(401, (int)(await PostAsync(anonymous, id)).StatusCode);

        foreach (var denied in new[] { inactive, noGrant })
        {
            var forbidden = await RetryAsync(denied, id);
            Assert.Equal(403, forbidden.Status);
            Assert.Equal("FORBIDDEN", forbidden.Body!.ErrorCode);
        }

        var invalid = await RetryAsync(admin, id);
        Assert.Equal(400, invalid.Status);
        Assert.Equal("VALIDATION_FAILED", invalid.Body!.ErrorCode);
        Assert.Contains(invalid.Body.Errors!, e => e.Field == "id");
        Assert.Equal(0, await AuditCountAsync(fixture));
    }

    [Fact]
    public async Task Validation_Returns400_AndMissingRowReturns404()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);
        var id = await AddRowAsync(fixture, await BookingIdAsync(fixture));

        async Task<(int Status, ApiResponse<EmailOutboxItem>? Body, string Raw)> Raw(string path, string json) =>
            await ReadAsync<EmailOutboxItem>(await admin.PostAsync(path,
                new StringContent(json, System.Text.Encoding.UTF8, "application/json")));

        var missing = await Raw(Url(id), "{}");
        Assert.Equal(400, missing.Status);
        Assert.Equal("VALIDATION_FAILED", missing.Body!.ErrorCode);
        Assert.Equal(400, (await Raw(Url(id), "{\"requestId\":\"not-a-guid\"}")).Status);
        Assert.Equal(400, (await Raw(Url(id), $"{{\"requestId\":\"{Guid.Empty}\"}}")).Status);
        Assert.Equal(400, (await Raw(Url(id), $"{{\"requestId\":\"{Guid.NewGuid()}\",\"extra\":1}}")).Status);

        var zero = await RetryAsync(admin, 0);
        Assert.Equal(400, zero.Status);
        Assert.Equal("VALIDATION_FAILED", zero.Body!.ErrorCode);
        Assert.Contains(zero.Body.Errors!, e => e.Field == "id");
        var text = await RetryAsync(admin, "abc");
        Assert.Equal(400, text.Status);
        Assert.Contains(text.Body!.Errors!, e => e.Field == "id");
        Assert.Equal(400, (await RetryAsync(admin, -3)).Status);

        var notFound = await RetryAsync(admin, 999_999);
        Assert.Equal(404, notFound.Status);
        Assert.Equal("NOT_FOUND", notFound.Body!.ErrorCode);
        Assert.Equal(0, await AuditCountAsync(fixture));
    }

    [Fact]
    public async Task DeadLatest_Retry_Returns200_MutatesRowAndBooking_AuditsOnce_SendsNothing()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var calls = new CountingSender();
        var factory = fixture.Host.WithWebHostBuilder(b => b.ConfigureServices(s =>
        {
            s.RemoveAll<IOutboxEmailSender>();
            s.AddSingleton<IOutboxEmailSender>(calls);
        }));
        var (seed, actorId) = await ActorAsync(fixture, "boss", Role.ADMIN);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = seed.DefaultRequestHeaders.Authorization;
        var booking = await BookingIdAsync(fixture, "FAILED");
        var id = await AddRowAsync(fixture, booking, EmailOutboxStatus.DEAD, attempts: 5, recipient: "khach.hang@example.com");
        fixture.Clock.UtcNow = Now.AddHours(3);

        var result = await RetryAsync(client, id);

        Assert.Equal(200, result.Status);
        var item = result.Body!.Data!;
        Assert.Equal("PENDING", item.TrangThai);
        Assert.Equal(0, item.SoLanThu);
        Assert.False(item.ChoPhepGuiLai);
        Assert.Equal("k***@e***.com", item.NguoiNhan);
        Assert.DoesNotContain("khach.hang@example.com", result.Raw);

        await using var db = fixture.Database.CreateContext();
        var row = await db.EmailOutboxSet.AsNoTracking().SingleAsync(x => x.Id == id);
        Assert.Equal(EmailOutboxStatus.PENDING, row.TrangThai);
        Assert.Equal(0, row.SoLanThu);
        Assert.Equal(Now.AddHours(3), row.GuiLucSomNhat);
        Assert.Null(row.KhoaDen);
        Assert.Null(row.LoiCuoi);
        var don = await db.DonDatLichSet.AsNoTracking().SingleAsync(x => x.Id == booking);
        Assert.Equal("QUEUED", don.EmailDelivery);
        Assert.Equal(Now.AddHours(3), don.EmailAttemptAt);

        var audit = await db.AuditLogSet.AsNoTracking().SingleAsync(x => x.HanhDong == "EMAIL_OUTBOX_RETRY");
        Assert.Equal("EMAIL_OUTBOX", audit.LoaiDoiTuong);
        Assert.Equal(id, audit.DoiTuongId);
        Assert.Equal(actorId, audit.ActorId);
        Assert.DoesNotContain("example.com", (audit.Truoc ?? "") + audit.Sau + audit.KetQua);
        Assert.Equal(0, calls.Count);
    }

    [Theory]
    [InlineData(EmailOutboxStatus.PENDING)]
    [InlineData(EmailOutboxStatus.SENDING)]
    [InlineData(EmailOutboxStatus.SENT)]
    [InlineData(EmailOutboxStatus.FAILED)]
    public async Task NonDead_Returns409_NothingChanges_NoAudit(EmailOutboxStatus status)
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);
        var booking = await BookingIdAsync(fixture, "SENT");
        var id = await AddRowAsync(fixture, booking, status, attempts: 2);

        var result = await RetryAsync(admin, id);

        Assert.Equal(409, result.Status);
        Assert.Equal("INVALID_TRANSITION", result.Body!.ErrorCode);
        await using var db = fixture.Database.CreateContext();
        var row = await db.EmailOutboxSet.AsNoTracking().SingleAsync(x => x.Id == id);
        Assert.Equal(status, row.TrangThai);
        Assert.Equal(2, row.SoLanThu);
        Assert.Equal("SENT", (await db.DonDatLichSet.AsNoTracking().SingleAsync(x => x.Id == booking)).EmailDelivery);
        Assert.Equal(0, await AuditCountAsync(fixture));
    }

    [Theory]
    [InlineData(EmailOutboxStatus.SENT, "BOOKING_CONFIRMED")]
    [InlineData(EmailOutboxStatus.PENDING, "BOOKING_CONFIRMED")]
    [InlineData(EmailOutboxStatus.FAILED, "BOOKING_CANCELLED")]
    [InlineData(EmailOutboxStatus.DEAD, "BOOKING_CANCELLED")]
    [InlineData(EmailOutboxStatus.PENDING, "SERVICES_CHANGED")]
    public async Task DeadWithNewerSibling_Returns409_NothingChanges(EmailOutboxStatus siblingStatus, string siblingLoai)
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);
        var booking = await BookingIdAsync(fixture, "FAILED");
        var id = await AddRowAsync(fixture, booking);
        await AddRowAsync(fixture, booking, siblingStatus, siblingLoai);

        var result = await RetryAsync(admin, id);

        Assert.Equal(409, result.Status);
        Assert.Equal("INVALID_TRANSITION", result.Body!.ErrorCode);
        Assert.Contains("mới hơn", result.Body.Message);
        await using var db = fixture.Database.CreateContext();
        Assert.Equal(EmailOutboxStatus.DEAD, (await db.EmailOutboxSet.AsNoTracking().SingleAsync(x => x.Id == id)).TrangThai);
        Assert.Equal("FAILED", (await db.DonDatLichSet.AsNoTracking().SingleAsync(x => x.Id == booking)).EmailDelivery);
        Assert.Equal(0, await AuditCountAsync(fixture));
    }

    [Fact]
    public async Task TrackingResendDeadWithoutBooking_Returns200_AndTouchesNoBooking()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);
        var untouched = await BookingIdAsync(fixture, "SENT");
        var id = await AddRowAsync(fixture, null, EmailOutboxStatus.DEAD, "TRACKING_RESEND");

        var result = await RetryAsync(admin, id);

        Assert.Equal(200, result.Status);
        Assert.Null(result.Body!.Data!.MaDon);
        await using var db = fixture.Database.CreateContext();
        Assert.Equal(EmailOutboxStatus.PENDING, (await db.EmailOutboxSet.AsNoTracking().SingleAsync(x => x.Id == id)).TrangThai);
        Assert.Equal("SENT", (await db.DonDatLichSet.AsNoTracking().SingleAsync(x => x.Id == untouched)).EmailDelivery);
    }

    [Fact]
    public async Task Replay_SameRequestIdAndId_Returns200_WithoutExtraAudit_EvenAfterRowChanged()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);
        var id = await AddRowAsync(fixture, await BookingIdAsync(fixture, "FAILED"));
        var request = Guid.NewGuid();

        var first = await RetryAsync(admin, id, request);
        await using (var db = fixture.Database.CreateContext())
            await db.EmailOutboxSet.Where(x => x.Id == id).ExecuteUpdateAsync(s => s
                .SetProperty(x => x.TrangThai, EmailOutboxStatus.SENT).SetProperty(x => x.SentAt, Now));
        var replay = await RetryAsync(admin, id, request);

        Assert.Equal(200, first.Status);
        Assert.Equal(200, replay.Status);
        Assert.Equal("PENDING", replay.Body!.Data!.TrangThai);
        Assert.Equal(1, await AuditCountAsync(fixture));
    }

    [Fact]
    public async Task SameRequestIdForDifferentRow_Returns409_IdempotencyConflict()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);
        var first = await AddRowAsync(fixture, await BookingIdAsync(fixture));
        var second = await AddRowAsync(fixture, await BookingIdAsync(fixture));
        var request = Guid.NewGuid();

        Assert.Equal(200, (await RetryAsync(admin, first, request)).Status);
        var conflict = await RetryAsync(admin, second, request);

        Assert.Equal(409, conflict.Status);
        Assert.Equal("IDEMPOTENCY_CONFLICT", conflict.Body!.ErrorCode);
        await using var db = fixture.Database.CreateContext();
        Assert.Equal(EmailOutboxStatus.DEAD, (await db.EmailOutboxSet.AsNoTracking().SingleAsync(x => x.Id == second)).TrangThai);
        Assert.Equal(1, await AuditCountAsync(fixture));
    }

    [Fact]
    public async Task AgeBoundary_NinetyDaysAllowed_OlderRejected()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);
        var onEdge = await AddRowAsync(fixture, null, EmailOutboxStatus.DEAD, "TRACKING_RESEND", Now.AddDays(-90));
        var tooOld = await AddRowAsync(fixture, null, EmailOutboxStatus.DEAD, "TRACKING_RESEND", Now.AddDays(-90).AddSeconds(-1));

        Assert.Equal(200, (await RetryAsync(admin, onEdge)).Status);
        var rejected = await RetryAsync(admin, tooOld);
        Assert.Equal(409, rejected.Status);
        Assert.Equal("INVALID_TRANSITION", rejected.Body!.ErrorCode);
        Assert.Contains("quá cũ", rejected.Body.Message);
        await using var db = fixture.Database.CreateContext();
        Assert.Equal(EmailOutboxStatus.DEAD, (await db.EmailOutboxSet.AsNoTracking().SingleAsync(x => x.Id == tooOld)).TrangThai);
    }

    internal sealed class CountingSender : IOutboxEmailSender
    {
        private int _count;
        public int Count => _count;

        public Task SendAsync(string recipient, RenderedEmail email, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _count);
            return Task.CompletedTask;
        }
    }
}
