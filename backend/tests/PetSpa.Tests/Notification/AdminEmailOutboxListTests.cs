using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Notification;
using PetSpa.Core.Enums;
using PetSpa.Tests.Foundation;
using static PetSpa.Tests.Notification.OutboxAdminTestSupport;

namespace PetSpa.Tests.Notification;

public sealed class AdminEmailOutboxListTests
{
    private const string Url = "/api/admin/email-outbox";

    private static async Task<(int Status, ApiResponse<PageEmailOutboxItem>? Body, string Raw)> GetAsync(HttpClient client, string query = "") =>
        await ReadAsync<PageEmailOutboxItem>(await client.GetAsync(Url + query));

    [Fact]
    public async Task Authorization_UsesDatabaseGrantOnly_AndChecksItBeforeValidation()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        using var anonymous = fixture.Host.CreateClient();
        var (inactive, _) = await ActorAsync(fixture, "off", Role.ADMIN, active: false);
        var (noGrantAdmin, _) = await ActorAsync(fixture, "nogrant", Role.ADMIN, systemConfig: false);
        var (staffWithGrant, _) = await ActorAsync(fixture, "legacy", Role.STAFF);
        var (revoked, revokedId) = await ActorAsync(fixture, "revoked", Role.ADMIN);

        Assert.Equal(401, (int)(await anonymous.GetAsync(Url)).StatusCode);
        Assert.Equal(403, (await GetAsync(inactive)).Status);
        var denied = await GetAsync(noGrantAdmin, "?size=999&foo=1");
        Assert.Equal(403, denied.Status);
        Assert.Equal("FORBIDDEN", denied.Body!.ErrorCode);
        Assert.Equal(200, (await GetAsync(staffWithGrant)).Status);

        Assert.Equal(200, (await GetAsync(revoked)).Status);
        await RevokeSystemConfigAsync(fixture, revokedId);
        Assert.Equal(403, (await GetAsync(revoked)).Status);
    }

    [Fact]
    public async Task Defaults_PageOneSizeTwenty_SortedNewestFirstWithStableIdTieBreak()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);
        var booking = await BookingIdAsync(fixture);
        var ids = new List<int>();
        for (var i = 0; i < 25; i++)
            ids.Add(await AddRowAsync(fixture, booking, EmailOutboxStatus.SENT, createdAt: Now.AddMinutes(-(i / 2))));

        var page = (await GetAsync(admin)).Body!.Data!;
        Assert.Equal(1, page.Trang);
        Assert.Equal(20, page.KichThuocTrang);
        Assert.Equal(25, page.TongSo);
        Assert.Equal(20, page.Items.Count);
        Assert.Equal(page.Items.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Select(x => x.Id), page.Items.Select(x => x.Id));
        var second = (await GetAsync(admin, "?page=2")).Body!.Data!;
        Assert.Equal(5, second.Items.Count);
        Assert.Empty(page.Items.Select(x => x.Id).Intersect(second.Items.Select(x => x.Id)));
    }

    [Fact]
    public async Task Filters_ByStatusLoaiBookingAndVietnamDay_AndTheyCombine()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);
        var a = await BookingIdAsync(fixture); var b = await BookingIdAsync(fixture);
        // 2026-12-10T17:30Z is already 2026-12-11 in Asia/Ho_Chi_Minh.
        var edge = await AddRowAsync(fixture, a, EmailOutboxStatus.DEAD, "BOOKING_CANCELLED", new DateTimeOffset(2026, 12, 10, 17, 30, 0, TimeSpan.Zero));
        var other = await AddRowAsync(fixture, b, EmailOutboxStatus.SENT, "BOOKING_CREATED", new DateTimeOffset(2026, 12, 10, 16, 30, 0, TimeSpan.Zero));

        Assert.Equal([edge], (await GetAsync(admin, "?trangThai=DEAD")).Body!.Data!.Items.Select(x => x.Id));
        Assert.Equal([other], (await GetAsync(admin, "?loai=BOOKING_CREATED")).Body!.Data!.Items.Select(x => x.Id));
        Assert.Equal([edge], (await GetAsync(admin, $"?maDon={a}")).Body!.Data!.Items.Select(x => x.Id));
        Assert.Equal([edge], (await GetAsync(admin, "?tuNgay=2026-12-11&denNgay=2026-12-11")).Body!.Data!.Items.Select(x => x.Id));
        Assert.Equal([other], (await GetAsync(admin, "?tuNgay=2026-12-10&denNgay=2026-12-10")).Body!.Data!.Items.Select(x => x.Id));
        var combined = (await GetAsync(admin, $"?trangThai=DEAD&loai=BOOKING_CANCELLED&maDon={a}&tuNgay=2026-12-10&denNgay=2026-12-12")).Body!.Data!;
        Assert.Equal([edge], combined.Items.Select(x => x.Id));
        Assert.Equal(1, combined.TongSo);
        Assert.Equal(0, (await GetAsync(admin, $"?trangThai=SENT&maDon={a}")).Body!.Data!.TongSo);
    }

    [Theory]
    [InlineData("?trangThai=XYZ", "VALIDATION_FAILED", "trangThai")]
    [InlineData("?trangThai=", "VALIDATION_FAILED", "trangThai")]
    [InlineData("?loai=FOO", "VALIDATION_FAILED", "loai")]
    [InlineData("?maDon=0", "VALIDATION_FAILED", "maDon")]
    [InlineData("?maDon=abc", "VALIDATION_FAILED", "maDon")]
    [InlineData("?page=0", "VALIDATION_FAILED", "page")]
    [InlineData("?page=x", "VALIDATION_FAILED", "page")]
    [InlineData("?size=0", "VALIDATION_FAILED", "size")]
    [InlineData("?size=101", "VALIDATION_FAILED", "size")]
    [InlineData("?size=", "VALIDATION_FAILED", "size")]
    [InlineData("?foo=1", "VALIDATION_FAILED", "foo")]
    [InlineData("?tuNgay=2026-12-01", "INVALID_DATE_RANGE", "denNgay")]
    [InlineData("?denNgay=2026-12-01", "INVALID_DATE_RANGE", "tuNgay")]
    [InlineData("?tuNgay=2026-12-05&denNgay=2026-12-01", "INVALID_DATE_RANGE", "denNgay")]
    [InlineData("?tuNgay=2026-01-01&denNgay=2026-04-02", "INVALID_DATE_RANGE", "denNgay")]
    [InlineData("?tuNgay=2026-13-01&denNgay=2026-12-01", "VALIDATION_FAILED", "tuNgay")]
    [InlineData("?tuNgay=2026-12-01&denNgay=12/05/2026", "VALIDATION_FAILED", "denNgay")]
    public async Task InvalidQuery_Returns400_WithErrorCodeAndField(string query, string code, string field)
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);
        var result = await GetAsync(admin, query);
        Assert.Equal(400, result.Status);
        Assert.Equal(code, result.Body!.ErrorCode);
        Assert.Contains(result.Body.Errors!, e => e.Field == field);
    }

    // O1-06: trangThai must be exactly one status name (case-sensitive); Enum.TryParse would accept
    // comma-composite values such as "SENDING,SENT" (parsed as a flags combination).
    [Theory]
    [InlineData("SENDING,SENT")]
    [InlineData("SENT,SENT")]
    [InlineData("DEAD,PENDING")]
    [InlineData("DEAD, PENDING")]
    [InlineData("0")]
    [InlineData("4")]
    [InlineData("5")]
    [InlineData("-1")]
    [InlineData("dead")]
    [InlineData("Dead")]
    [InlineData("%20DEAD")]
    [InlineData("DEAD%20")]
    [InlineData("%20")]
    [InlineData("UNKNOWN")]
    public async Task TrangThai_NotExactlyOneStatusName_Returns400OnTrangThaiField(string value)
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);
        await AddRowAsync(fixture, await BookingIdAsync(fixture), EmailOutboxStatus.SENT, createdAt: Now);

        var result = await GetAsync(admin, $"?trangThai={value}");

        Assert.Equal(400, result.Status);
        Assert.Equal("VALIDATION_FAILED", result.Body!.ErrorCode);
        Assert.Contains(result.Body.Errors!, e => e.Field == "trangThai");
    }

    [Fact]
    public async Task TrangThai_RepeatedQueryKey_IsRejectedNotSilentlyAccepted()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);
        await AddRowAsync(fixture, await BookingIdAsync(fixture), EmailOutboxStatus.SENT, createdAt: Now);

        foreach (var query in new[] { "?trangThai=SENT&trangThai=DEAD", "?trangThai=SENT&trangThai=SENT", "?trangThai=DEAD&trangThai=" })
        {
            var result = await GetAsync(admin, query);
            Assert.Equal(400, result.Status);
            Assert.Equal("VALIDATION_FAILED", result.Body!.ErrorCode);
            Assert.Contains(result.Body.Errors!, e => e.Field == "trangThai");
        }
    }

    [Theory]
    [InlineData("PENDING")]
    [InlineData("SENDING")]
    [InlineData("SENT")]
    [InlineData("FAILED")]
    [InlineData("DEAD")]
    public async Task TrangThai_EachValidStatus_FiltersToThatStatusOnly(string status)
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);
        var booking = await BookingIdAsync(fixture);
        var ids = new Dictionary<EmailOutboxStatus, int>();
        foreach (var s in Enum.GetValues<EmailOutboxStatus>())
            ids[s] = await AddRowAsync(fixture, booking, s, createdAt: Now);

        var result = await GetAsync(admin, $"?trangThai={status}");

        Assert.Equal(200, result.Status);
        Assert.Equal([ids[Enum.Parse<EmailOutboxStatus>(status)]], result.Body!.Data!.Items.Select(x => x.Id));
        Assert.Equal(1, result.Body.Data.TongSo);
    }

    [Fact]
    public async Task TrangThai_Absent_ReturnsAllStatuses()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);
        var booking = await BookingIdAsync(fixture);
        foreach (var s in Enum.GetValues<EmailOutboxStatus>())
            await AddRowAsync(fixture, booking, s, createdAt: Now);

        var result = await GetAsync(admin, "");

        Assert.Equal(200, result.Status);
        Assert.Equal(Enum.GetValues<EmailOutboxStatus>().Length, result.Body!.Data!.TongSo);
    }

    [Fact]
    public async Task DateRange_AcceptsExactlyNinetyDaysInclusive_AndRejectsNinetyOne()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);
        Assert.Equal(200, (await GetAsync(admin, "?tuNgay=2026-01-01&denNgay=2026-03-31")).Status); // 90 days
        Assert.Equal(400, (await GetAsync(admin, "?tuNgay=2026-01-01&denNgay=2026-04-01")).Status); // 91 days
    }

    [Theory]
    [InlineData("?tuNgay=9999-10-03&denNgay=9999-12-31")]   // 90 days; end + 1 day would overflow DateOnly
    [InlineData("?tuNgay=9999-12-31&denNgay=9999-12-31")]
    [InlineData("?tuNgay=0001-01-01&denNgay=0001-03-31")]   // Vietnam midnight maps before DateTime.MinValue in UTC
    [InlineData("?tuNgay=0001-01-01&denNgay=0001-01-01")]
    public async Task DateRange_AtCalendarLimits_Returns200WithEmptyPage_NeverAnError(string query)
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);
        await AddRowAsync(fixture, await BookingIdAsync(fixture), EmailOutboxStatus.SENT, createdAt: Now);

        var result = await GetAsync(admin, query);
        Assert.Equal(200, result.Status);
        Assert.True(result.Body!.Success);
        Assert.Empty(result.Body.Data!.Items);
        Assert.Equal(0, result.Body.Data.TongSo);
    }

    [Theory]
    [InlineData("?page=2147483647&size=20")]    // (page - 1) * size overflows Int32
    [InlineData("?page=2147483647&size=100")]
    [InlineData("?page=2147483647&size=1")]     // offset still fits Int32 exactly (int.MaxValue - 1)
    [InlineData("?page=107374183&size=20")]     // offset just below int.MaxValue
    [InlineData("?page=107374184&size=20")]     // offset just above int.MaxValue
    public async Task Paging_AtIntegerLimits_Returns200WithEmptyItemsAndRealTotal(string query)
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);
        await AddRowAsync(fixture, await BookingIdAsync(fixture), EmailOutboxStatus.SENT, createdAt: Now);

        var result = await GetAsync(admin, query);
        Assert.Equal(200, result.Status);
        Assert.Empty(result.Body!.Data!.Items);
        Assert.Equal(1, result.Body.Data.TongSo);
        Assert.Equal(int.Parse(query.Split('&')[0].Split('=')[1]), result.Body.Data.Trang);
    }

    [Fact]
    public async Task Response_NeverLeaksPayloadDedupeLeaseTrackingOrRawRecipient()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);
        var booking = await BookingIdAsync(fixture);
        await AddRowAsync(fixture, booking, EmailOutboxStatus.SENDING, recipient: "khach.hang@example.com",
            dedupe: "secret-dedupe-key", payload: "{\"trackingCode\":\"TRK-SECRET\"}");

        var result = await GetAsync(admin);
        Assert.Equal(200, result.Status);
        Assert.Equal("k***@e***.com", result.Body!.Data!.Items.Single().NguoiNhan);
        foreach (var forbidden in new[] { "khach.hang@example.com", "TRK-SECRET", "secret-dedupe-key", "payload", "dedupeKey", "khoaDen", "trackingCode" })
            Assert.DoesNotContain(forbidden, result.Raw, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ChoPhepGuiLai_IsTrueOnlyForLatestDeadRowWithinRetentionAge()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);
        var latest = await BookingIdAsync(fixture); var superseded = await BookingIdAsync(fixture);
        var deadLatest = await AddRowAsync(fixture, latest, EmailOutboxStatus.DEAD);
        var deadOld = await AddRowAsync(fixture, superseded, EmailOutboxStatus.DEAD);
        await AddRowAsync(fixture, superseded, EmailOutboxStatus.PENDING);
        var failed = await AddRowAsync(fixture, null, EmailOutboxStatus.FAILED);
        var tracking = await AddRowAsync(fixture, null, EmailOutboxStatus.DEAD, "TRACKING_RESEND");
        var tooOld = await AddRowAsync(fixture, null, EmailOutboxStatus.DEAD, "TRACKING_RESEND", Now.AddDays(-90).AddSeconds(-1));

        var items = (await GetAsync(admin, "?size=100")).Body!.Data!.Items.ToDictionary(x => x.Id);
        Assert.True(items[deadLatest].ChoPhepGuiLai);
        Assert.False(items[deadOld].ChoPhepGuiLai);
        Assert.False(items[failed].ChoPhepGuiLai);
        Assert.True(items[tracking].ChoPhepGuiLai);
        Assert.False(items[tooOld].ChoPhepGuiLai);
        Assert.Null(items[tracking].MaDon);
    }
}
