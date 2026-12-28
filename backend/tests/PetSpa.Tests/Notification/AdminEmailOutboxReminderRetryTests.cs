using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using PetSpa.Api.Services.Notification;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Notification;
using PetSpa.Core.Entities.Notification;
using PetSpa.Core.Enums;
using PetSpa.Tests.Foundation;
using static PetSpa.Tests.Notification.OutboxAdminTestSupport;

namespace PetSpa.Tests.Notification;

/// <summary>
/// O1-05: a DEAD REMINDER_24H can be retried only while the appointment is still in the future, the booking is
/// CONFIRMED (the only state S3-N3 sends reminders for) and the row still matches the booking's current day+shift.
/// E65 (<c>choPhepGuiLai</c>) and E66 (409 INVALID_TRANSITION) must use the same rule. Time comes from the fake clock.
/// </summary>
public sealed class AdminEmailOutboxReminderRetryTests
{
    private const string Rejected = "Không thể gửi lại email nhắc lịch vì lịch hẹn đã qua hoặc không còn phù hợp.";
    private static readonly DateTimeOffset Start = Now.AddHours(24); // appointment start used by default

    private static async Task<(int Status, ApiResponse<PageEmailOutboxItem>? Body, string Raw)> ListAsync(HttpClient client, string query = "") =>
        await ReadAsync<PageEmailOutboxItem>(await client.GetAsync("/api/admin/email-outbox" + query));

    private static async Task<(int Status, ApiResponse<EmailOutboxItem>? Body, string Raw)> RetryAsync(
        HttpClient client, int id, Guid? requestId = null) =>
        await ReadAsync<EmailOutboxItem>(await client.PostAsJsonAsync(
            $"/api/admin/email-outbox/{id}/retry", new { requestId = requestId ?? Guid.NewGuid() }));

    /// <summary>Booking (no spa services, so many can share the seeded slot) starting at <paramref name="start"/>.</summary>
    private static async Task<int> BookingAsync(
        FoundationFixture fixture, BookingState state = BookingState.CONFIRMED, DateTimeOffset? start = null, string delivery = "FAILED")
    {
        await using var db = fixture.Database.CreateContext();
        var booking = await fixture.AddBookingAsync(db, spa: false);
        var begin = start ?? Start;
        booking.TrangThai = state;
        booking.BatDauDuKien = begin;
        booking.KetThucDuKien = begin.AddHours(4);
        booking.MocCuoiCa = begin.AddHours(4);
        booking.EmailDelivery = delivery;
        await db.SaveChangesAsync();
        return booking.Id;
    }

    /// <summary>The dedupe key S3-N3 (ReminderScheduler → EmailOutboxService) builds for the booking's current slot.</summary>
    private static async Task<string> SchedulerKeyAsync(FoundationFixture fixture, int bookingId)
    {
        await using var db = fixture.Database.CreateContext();
        var slot = await db.DonDatLichSet.AsNoTracking().Where(x => x.Id == bookingId)
            .Select(x => new { x.KhungGio.Ngay, x.KhungGio.CaLamViecId }).SingleAsync();
        return $"REMINDER_24H:{bookingId}:{slot.Ngay:yyyy-MM-dd}:{slot.CaLamViecId}";
    }

    private static async Task<int> DeadReminderAsync(FoundationFixture fixture, int bookingId, string? dedupe = null) =>
        await AddRowAsync(fixture, bookingId, EmailOutboxStatus.DEAD, "REMINDER_24H",
            dedupe: dedupe ?? await SchedulerKeyAsync(fixture, bookingId), attempts: 5);

    private static async Task<bool> FlagAsync(HttpClient client, int id) =>
        (await ListAsync(client, "?size=100")).Body!.Data!.Items.Single(x => x.Id == id).ChoPhepGuiLai;

    private static async Task AssertNoMutationAsync(FoundationFixture fixture, int rowId, int bookingId, string deliveryBefore)
    {
        await using var db = fixture.Database.CreateContext();
        var row = await db.EmailOutboxSet.AsNoTracking().SingleAsync(x => x.Id == rowId);
        Assert.Equal(EmailOutboxStatus.DEAD, row.TrangThai);
        Assert.Equal(5, row.SoLanThu);
        Assert.Equal("DELIVERY_FAILED", row.LoiCuoi);
        Assert.Equal(Now, row.GuiLucSomNhat);
        Assert.Equal(0, await db.AuditLogSet.CountAsync(x => x.HanhDong == "EMAIL_OUTBOX_RETRY"));
        var booking = await db.DonDatLichSet.AsNoTracking().SingleAsync(x => x.Id == bookingId);
        Assert.Equal(deliveryBefore, booking.EmailDelivery);
        Assert.Null(booking.EmailAttemptAt);
    }

    private static void AssertRejected((int Status, ApiResponse<EmailOutboxItem>? Body, string Raw) result)
    {
        Assert.Equal(409, result.Status);
        Assert.Equal("INVALID_TRANSITION", result.Body!.ErrorCode);
        Assert.Equal(Rejected, result.Body.Message);
        Assert.False(result.Body.Success);
    }

    // ---- (1) valid reminder: appointment in the future, CONFIRMED, current day + shift ----------------------------

    [Fact]
    public async Task ValidReminder_FutureConfirmedCurrentSlot_IsRetryable_AndRetrySucceeds()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);
        var booking = await BookingAsync(fixture);
        var id = await DeadReminderAsync(fixture, booking);

        Assert.True(await FlagAsync(admin, id));
        var result = await RetryAsync(admin, id);

        Assert.Equal(200, result.Status);
        Assert.Equal("PENDING", result.Body!.Data!.TrangThai);
        await using var db = fixture.Database.CreateContext();
        Assert.Equal("QUEUED", (await db.DonDatLichSet.AsNoTracking().SingleAsync(x => x.Id == booking)).EmailDelivery);
        Assert.Equal(1, await db.AuditLogSet.CountAsync(x => x.HanhDong == "EMAIL_OUTBOX_RETRY"));
    }

    // ---- (2)(3) past appointment / exactly at start ---------------------------------------------------------------

    [Fact]
    public async Task PastAppointment_E65False_E66Returns409_WithoutAnyMutation()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);
        var booking = await BookingAsync(fixture);
        var id = await DeadReminderAsync(fixture, booking);
        fixture.Clock.UtcNow = Start.AddMinutes(1);

        Assert.False(await FlagAsync(admin, id));
        AssertRejected(await RetryAsync(admin, id));
        await AssertNoMutationAsync(fixture, id, booking, "FAILED");
    }

    [Fact]
    public async Task AppointmentStartBoundary_ExactlyAtStartIsNotRetryable_OneTickBeforeIs()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);
        var booking = await BookingAsync(fixture);
        var id = await DeadReminderAsync(fixture, booking);

        fixture.Clock.UtcNow = Start;   // BatDauDuKien == now → not in the future
        Assert.False(await FlagAsync(admin, id));
        AssertRejected(await RetryAsync(admin, id));
        await AssertNoMutationAsync(fixture, id, booking, "FAILED");

        fixture.Clock.UtcNow = Start.AddTicks(-1);
        Assert.True(await FlagAsync(admin, id));
        Assert.Equal(200, (await RetryAsync(admin, id)).Status);
    }

    // ---- (4)(5) booking state ---------------------------------------------------------------------------------------

    [Theory]
    [InlineData(BookingState.CANCELLED)]
    [InlineData(BookingState.COMPLETED)]
    [InlineData(BookingState.IN_PROGRESS)]
    [InlineData(BookingState.PENDING)]
    public async Task BookingNotConfirmed_E65False_E66Returns409(BookingState state)
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);
        var booking = await BookingAsync(fixture, state);   // still in the future, only the state differs
        var id = await DeadReminderAsync(fixture, booking);

        Assert.False(await FlagAsync(admin, id));
        AssertRejected(await RetryAsync(admin, id));
        await AssertNoMutationAsync(fixture, id, booking, "FAILED");
    }

    // ---- (6) rescheduled: the reminder was created for a different appointment ----------------------------------

    [Fact]
    public async Task RescheduledToAnotherShift_OldReminderIsStale_E65False_E66Returns409()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);
        var booking = await BookingAsync(fixture);
        var oldKey = await SchedulerKeyAsync(fixture, booking);
        var id = await DeadReminderAsync(fixture, booking, oldKey);
        await using (var db = fixture.Database.CreateContext())
        {
            var other = await db.KhungGioDatLichSet.OrderBy(x => x.Id).Skip(1).FirstAsync();
            await db.DonDatLichSet.Where(x => x.Id == booking).ExecuteUpdateAsync(s => s.SetProperty(x => x.KhungGioId, other.Id));
        }
        Assert.NotEqual(oldKey, await SchedulerKeyAsync(fixture, booking));   // precondition: the reschedule changed the key

        Assert.False(await FlagAsync(admin, id));
        AssertRejected(await RetryAsync(admin, id));
        await AssertNoMutationAsync(fixture, id, booking, "FAILED");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("REMINDER_24H:1:2035-01-02:1")]        // another booking's key
    [InlineData("BOOKING_CREATED:1")]                    // not a reminder key
    public async Task ReminderWithMissingOrForeignDedupeKey_IsConservativelyNotRetryable(string? key)
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);
        var booking = await BookingAsync(fixture);
        var id = await AddRowAsync(fixture, booking, EmailOutboxStatus.DEAD, "REMINDER_24H", dedupe: key, attempts: 5);

        Assert.False(await FlagAsync(admin, id));
        AssertRejected(await RetryAsync(admin, id));
        await AssertNoMutationAsync(fixture, id, booking, "FAILED");
    }

    // ---- (7) E65 and E66 agree on every scenario ----------------------------------------------------------------------

    [Fact]
    public async Task E65AndE66AgreeOnRetryCondition_ForEveryScenario()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);
        var scenarios = new List<(string Name, int RowId, bool Expected)>();

        async Task AddAsync(string name, bool expected, BookingState state = BookingState.CONFIRMED, TimeSpan? startsIn = null)
        {
            var booking = await BookingAsync(fixture, state, Now + (startsIn ?? TimeSpan.FromHours(24)));
            scenarios.Add((name, await DeadReminderAsync(fixture, booking), expected));
        }

        await AddAsync("future-confirmed", true);
        await AddAsync("one-second-ahead", true, startsIn: TimeSpan.FromSeconds(1));
        await AddAsync("exactly-now", false, startsIn: TimeSpan.Zero);
        await AddAsync("started-1s-ago", false, startsIn: TimeSpan.FromSeconds(-1));
        await AddAsync("cancelled", false, BookingState.CANCELLED);
        await AddAsync("completed", false, BookingState.COMPLETED);
        await AddAsync("in-progress", false, BookingState.IN_PROGRESS);
        await AddAsync("pending", false, BookingState.PENDING);

        var flags = (await ListAsync(admin, "?size=100")).Body!.Data!.Items.ToDictionary(x => x.Id, x => x.ChoPhepGuiLai);
        foreach (var (name, rowId, expected) in scenarios)
        {
            Assert.True(flags[rowId] == expected, $"E65 flag for {name}: expected {expected}");
            var retry = await RetryAsync(admin, rowId);
            Assert.True(retry.Status == (expected ? 200 : 409), $"E66 for {name}: expected {(expected ? 200 : 409)} but was {retry.Status}");
        }
    }

    // ---- (8) booking changes between GET and POST ----------------------------------------------------------------------

    [Fact]
    public async Task BookingCancelledBetweenGetAndPost_RetryIsRevalidated_AndRejected()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);
        var booking = await BookingAsync(fixture);
        var id = await DeadReminderAsync(fixture, booking);
        Assert.True(await FlagAsync(admin, id));   // the (soon stale) page the admin is looking at

        await using (var db = fixture.Database.CreateContext())
            await db.DonDatLichSet.Where(x => x.Id == booking).ExecuteUpdateAsync(s => s.SetProperty(x => x.TrangThai, BookingState.CANCELLED));

        AssertRejected(await RetryAsync(admin, id));
        await AssertNoMutationAsync(fixture, id, booking, "FAILED");
        Assert.False(await FlagAsync(admin, id));   // a refreshed list now agrees
    }

    [Fact]
    public async Task AppointmentPassesBetweenGetAndPost_RetryIsRevalidated_AndRejected()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);
        var booking = await BookingAsync(fixture);
        var id = await DeadReminderAsync(fixture, booking);
        Assert.True(await FlagAsync(admin, id));

        fixture.Clock.UtcNow = Start.AddSeconds(1);

        AssertRejected(await RetryAsync(admin, id));
        await AssertNoMutationAsync(fixture, id, booking, "FAILED");
    }

    // ---- (9) rejected retry leaves no success audit / no booking update (also covered by AssertNoMutation above) -----

    [Fact]
    public async Task RejectedReminderRetry_DoesNotConsumeRequestId_SoALaterValidRetryWithSameIdWorks()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);
        var booking = await BookingAsync(fixture, BookingState.CANCELLED);
        var id = await DeadReminderAsync(fixture, booking);
        var requestId = Guid.NewGuid();

        AssertRejected(await RetryAsync(admin, id, requestId));
        await using (var db = fixture.Database.CreateContext())
            await db.DonDatLichSet.Where(x => x.Id == booking).ExecuteUpdateAsync(s => s.SetProperty(x => x.TrangThai, BookingState.CONFIRMED));

        Assert.Equal(200, (await RetryAsync(admin, id, requestId)).Status);   // no audit row was left behind by the 409
    }

    // ---- (10) replay of an already successful requestId keeps its approved semantics ---------------------------------

    [Fact]
    public async Task ReplayOfSuccessfulRequestId_AfterAppointmentPassed_StillReturnsOriginalResult()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);
        var booking = await BookingAsync(fixture);
        var id = await DeadReminderAsync(fixture, booking);
        var requestId = Guid.NewGuid();
        var first = await RetryAsync(admin, id, requestId);
        Assert.Equal(200, first.Status);

        fixture.Clock.UtcNow = Start.AddHours(1);   // appointment is now in the past, row is no longer DEAD

        var replay = await RetryAsync(admin, id, requestId);
        Assert.Equal(200, replay.Status);
        Assert.Equal("Yêu cầu đã được thực hiện.", replay.Body!.Message);
        Assert.Equal(first.Body!.Data!.Id, replay.Body.Data!.Id);
        await using var db = fixture.Database.CreateContext();
        Assert.Equal(1, await db.AuditLogSet.CountAsync(x => x.HanhDong == "EMAIL_OUTBOX_RETRY"));
    }

    // ---- (11) other email types are not affected -------------------------------------------------------------------------

    [Theory]
    [InlineData("BOOKING_CREATED")]
    [InlineData("BOOKING_CONFIRMED")]
    [InlineData("BOOKING_RESCHEDULED")]
    [InlineData("BOOKING_CANCELLED")]
    [InlineData("SERVICES_CHANGED")]
    [InlineData("REFUND_CONFIRMED")]
    [InlineData("TRACKING_RESEND")]
    public async Task OtherEmailTypes_AreRetryable_EvenWhenBookingIsCancelledAndAppointmentPassed(string loai)
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);
        var booking = await BookingAsync(fixture, BookingState.CANCELLED);
        var id = await AddRowAsync(fixture, booking, EmailOutboxStatus.DEAD, loai, attempts: 5);
        fixture.Clock.UtcNow = Start.AddDays(1);   // past; the 90-day retention window is still open

        Assert.True(await FlagAsync(admin, id));
        var result = await RetryAsync(admin, id);

        Assert.Equal(200, result.Status);
        Assert.Equal("PENDING", result.Body!.Data!.TrangThai);
    }

    // ---- existing conditions still win / still apply to reminders ---------------------------------------------------

    [Fact]
    public async Task ReminderStillHonoursNewerRowAndRetentionRules()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);
        var superseded = await BookingAsync(fixture);
        var supersededId = await DeadReminderAsync(fixture, superseded);
        await AddRowAsync(fixture, superseded, EmailOutboxStatus.PENDING, "BOOKING_CONFIRMED");   // newer row, same booking
        var old = await BookingAsync(fixture);
        var oldId = await AddRowAsync(fixture, old, EmailOutboxStatus.DEAD, "REMINDER_24H",
            createdAt: Now.AddDays(-91), dedupe: await SchedulerKeyAsync(fixture, old), attempts: 5);

        Assert.False(await FlagAsync(admin, supersededId));
        Assert.False(await FlagAsync(admin, oldId));
        var newer = await RetryAsync(admin, supersededId);
        Assert.Equal(409, newer.Status);
        Assert.Equal("Đơn đã có email mới hơn, không thể gửi lại bản này.", newer.Body!.Message);
        var tooOld = await RetryAsync(admin, oldId);
        Assert.Equal(409, tooOld.Status);
        Assert.Equal("Bản email quá cũ (hơn 90 ngày), không thể gửi lại.", tooOld.Body!.Message);
    }

    [Fact]
    public async Task NonDeadReminder_KeepsExistingMessage_NotTheReminderMessage()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);
        var booking = await BookingAsync(fixture, BookingState.CANCELLED);
        var id = await AddRowAsync(fixture, booking, EmailOutboxStatus.SENT, "REMINDER_24H", dedupe: await SchedulerKeyAsync(fixture, booking));

        var result = await RetryAsync(admin, id);

        Assert.Equal(409, result.Status);
        Assert.Equal("Chỉ gửi lại được email ở trạng thái DEAD.", result.Body!.Message);
    }

    // ---- pure rule: day/shift/null handling that is awkward to build through fixtures -------------------------------

    [Theory]
    [InlineData(true, "2035-01-02", 1, "2035-01-02", 1, true)]
    [InlineData(true, "2035-01-02", 1, "2035-01-03", 1, false)]   // rescheduled to another day
    [InlineData(true, "2035-01-02", 1, "2035-01-02", 2, false)]   // rescheduled to another shift
    public void IsRetryAllowed_ComparesDedupeKeyWithBookingsCurrentDayAndShift(
        bool confirmed, string keyDay, int keyShift, string bookingDay, int bookingShift, bool expected)
    {
        var facts = new ReminderBookingFacts(confirmed ? BookingState.CONFIRMED : BookingState.CANCELLED,
            Now.AddHours(24), DateOnly.Parse(bookingDay), bookingShift);
        var key = $"REMINDER_24H:7:{keyDay}:{keyShift}";

        Assert.Equal(expected, ReminderRetryEligibility.IsRetryAllowed("REMINDER_24H", 7, key, facts, Now));
    }

    [Fact]
    public void IsRetryAllowed_MissingData_IsNotEligible_ButOtherTypesAlwaysAre()
    {
        var facts = new ReminderBookingFacts(BookingState.CONFIRMED, Now.AddHours(24), new DateOnly(2035, 1, 2), 1);
        var key = "REMINDER_24H:7:2035-01-02:1";

        Assert.True(ReminderRetryEligibility.IsRetryAllowed("REMINDER_24H", 7, key, facts, Now));
        Assert.False(ReminderRetryEligibility.IsRetryAllowed("REMINDER_24H", null, key, facts, Now));
        Assert.False(ReminderRetryEligibility.IsRetryAllowed("REMINDER_24H", 7, null, facts, Now));
        Assert.False(ReminderRetryEligibility.IsRetryAllowed("REMINDER_24H", 7, key, null, Now));
        Assert.False(ReminderRetryEligibility.IsRetryAllowed("REMINDER_24H", 8, key, facts, Now));
        Assert.True(ReminderRetryEligibility.IsRetryAllowed("BOOKING_CREATED", null, null, null, Now));
    }

    // ---- lyDoKhongChoGuiLai: why a DEAD row cannot be retried (null when it can, or when it is not DEAD) ---------------

    private static async Task<string?> ReasonAsync(HttpClient client, int id) =>
        (await ListAsync(client, "?size=100")).Body!.Data!.Items.Single(x => x.Id == id).LyDoKhongChoGuiLai;

    [Fact]
    public async Task Reason_IsNullForRetryableReminder_AndAppointmentPassedOnceStarted()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);
        var booking = await BookingAsync(fixture);
        var id = await DeadReminderAsync(fixture, booking);

        Assert.True(await FlagAsync(admin, id));
        Assert.Null(await ReasonAsync(admin, id));

        fixture.Clock.UtcNow = Start;   // exactly at the start is already "passed"
        Assert.False(await FlagAsync(admin, id));
        Assert.Equal("APPOINTMENT_PASSED", await ReasonAsync(admin, id));
    }

    [Fact]
    public async Task Reason_CancelledBooking_IsBookingCancelled_EvenWhenAppointmentAlsoPassed()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);
        var cancelled = await BookingAsync(fixture, BookingState.CANCELLED);
        var cancelledId = await DeadReminderAsync(fixture, cancelled);
        var pastCancelled = await BookingAsync(fixture, BookingState.CANCELLED, Now.AddHours(-3));
        var pastCancelledId = await DeadReminderAsync(fixture, pastCancelled);

        Assert.Equal("BOOKING_CANCELLED", await ReasonAsync(admin, cancelledId));
        Assert.Equal("BOOKING_CANCELLED", await ReasonAsync(admin, pastCancelledId));
    }

    [Theory]
    [InlineData(BookingState.COMPLETED)]
    [InlineData(BookingState.IN_PROGRESS)]
    [InlineData(BookingState.PENDING)]
    public async Task Reason_OtherNonConfirmedStates_AreBookingStateInvalid(BookingState state)
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);
        var id = await DeadReminderAsync(fixture, await BookingAsync(fixture, state));

        Assert.Equal("BOOKING_STATE_INVALID", await ReasonAsync(admin, id));
    }

    [Fact]
    public async Task Reason_RescheduledBooking_IsAppointmentChanged()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);
        var booking = await BookingAsync(fixture);
        var id = await DeadReminderAsync(fixture, booking);
        await using (var db = fixture.Database.CreateContext())
        {
            var other = await db.KhungGioDatLichSet.OrderBy(x => x.Id).Skip(1).FirstAsync();
            await db.DonDatLichSet.Where(x => x.Id == booking).ExecuteUpdateAsync(s => s.SetProperty(x => x.KhungGioId, other.Id));
        }
        var foreignKey = await AddRowAsync(fixture, await BookingAsync(fixture), EmailOutboxStatus.DEAD, "REMINDER_24H",
            dedupe: "REMINDER_24H:1:2035-01-02:1", attempts: 5);

        Assert.Equal("APPOINTMENT_CHANGED", await ReasonAsync(admin, id));
        Assert.Equal("APPOINTMENT_CHANGED", await ReasonAsync(admin, foreignKey));
    }

    [Fact]
    public async Task Reason_NewerRowWinsOverBookingRules_AndExpiredRowIsEmailExpired()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);
        var superseded = await BookingAsync(fixture, BookingState.CANCELLED);
        var supersededId = await DeadReminderAsync(fixture, superseded);
        await AddRowAsync(fixture, superseded, EmailOutboxStatus.PENDING, "BOOKING_CANCELLED");
        var old = await BookingAsync(fixture, BookingState.CANCELLED);
        var oldId = await AddRowAsync(fixture, old, EmailOutboxStatus.DEAD, "REMINDER_24H",
            createdAt: Now.AddDays(-91), dedupe: await SchedulerKeyAsync(fixture, old), attempts: 5);

        Assert.Equal("NEWER_EMAIL_EXISTS", await ReasonAsync(admin, supersededId));
        Assert.Equal("EMAIL_EXPIRED", await ReasonAsync(admin, oldId));
    }

    [Fact]
    public async Task Reason_NonReminderEmails_IgnoreBookingStateAndAreNullWhenRetryable_AndNullWhenNotDead()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);
        var cancelled = await BookingAsync(fixture, BookingState.CANCELLED, Now.AddHours(-3));
        var confirmedDead = await AddRowAsync(fixture, cancelled, EmailOutboxStatus.DEAD, "BOOKING_CANCELLED", attempts: 5);
        var sentReminder = await AddRowAsync(fixture, null, EmailOutboxStatus.SENT, "REMINDER_24H");
        var pending = await AddRowAsync(fixture, null, EmailOutboxStatus.PENDING, "REMINDER_24H");

        var items = (await ListAsync(admin, "?size=100")).Body!.Data!.Items.ToDictionary(x => x.Id);
        Assert.True(items[confirmedDead].ChoPhepGuiLai);
        Assert.Null(items[confirmedDead].LyDoKhongChoGuiLai);
        Assert.Null(items[sentReminder].LyDoKhongChoGuiLai);
        Assert.Null(items[pending].LyDoKhongChoGuiLai);
    }

    [Fact]
    public async Task Reason_IsAlwaysNullWhenRetryAllowed_AndNeverReplacedByLastError()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);
        var ok = await DeadReminderAsync(fixture, await BookingAsync(fixture));
        var blocked = await DeadReminderAsync(fixture, await BookingAsync(fixture, BookingState.CANCELLED));

        var items = (await ListAsync(admin, "?size=100")).Body!.Data!.Items.ToDictionary(x => x.Id);
        Assert.All(items.Values, item => Assert.Equal(item.ChoPhepGuiLai, item.LyDoKhongChoGuiLai is null || item.TrangThai != "DEAD"));
        Assert.Null(items[ok].LyDoKhongChoGuiLai);
        Assert.Equal("DELIVERY_FAILED", items[blocked].LoiCuoi);          // the delivery error stays its own field
        Assert.Equal("BOOKING_CANCELLED", items[blocked].LyDoKhongChoGuiLai);
    }

    [Fact]
    public async Task Reason_RawJsonCarriesTheField()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);
        await DeadReminderAsync(fixture, await BookingAsync(fixture, BookingState.CANCELLED));

        var result = await ListAsync(admin);
        Assert.Contains("\"lyDoKhongChoGuiLai\":\"BOOKING_CANCELLED\"", result.Raw);
    }

    [Fact]
    public async Task Reason_RetryResponseCarriesNullReason()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var (admin, _) = await ActorAsync(fixture, "boss", Role.ADMIN);
        var id = await DeadReminderAsync(fixture, await BookingAsync(fixture));

        var retry = await RetryAsync(admin, id);
        Assert.Equal(200, retry.Status);
        Assert.Null(retry.Body!.Data!.LyDoKhongChoGuiLai);
        Assert.False(retry.Body.Data.ChoPhepGuiLai);
    }

    [Theory]
    [InlineData("REMINDER_24H", BookingState.CONFIRMED, 24, "2035-01-02", 1, null)]
    [InlineData("REMINDER_24H", BookingState.CONFIRMED, 0, "2035-01-02", 1, "APPOINTMENT_PASSED")]
    [InlineData("REMINDER_24H", BookingState.CONFIRMED, -5, "2035-01-02", 1, "APPOINTMENT_PASSED")]
    [InlineData("REMINDER_24H", BookingState.CONFIRMED, 24, "2035-01-03", 1, "APPOINTMENT_CHANGED")]
    [InlineData("REMINDER_24H", BookingState.CONFIRMED, -5, "2035-01-03", 1, "APPOINTMENT_CHANGED")]
    [InlineData("REMINDER_24H", BookingState.CANCELLED, 24, "2035-01-02", 1, "BOOKING_CANCELLED")]
    [InlineData("REMINDER_24H", BookingState.COMPLETED, 24, "2035-01-02", 1, "BOOKING_STATE_INVALID")]
    [InlineData("BOOKING_CREATED", BookingState.CANCELLED, -5, "2035-01-02", 1, null)]
    public void BlockReason_AppliesTheSameRuleAsIsRetryAllowed(
        string loai, BookingState state, int startsInHours, string bookingDay, int bookingShift, string? expected)
    {
        var facts = new ReminderBookingFacts(state, Now.AddHours(startsInHours), DateOnly.Parse(bookingDay), bookingShift);
        var reason = ReminderRetryEligibility.BlockReason(loai, 7, "REMINDER_24H:7:2035-01-02:1", facts, Now);

        Assert.Equal(expected, reason);
        Assert.Equal(expected is null, ReminderRetryEligibility.IsRetryAllowed(loai, 7, "REMINDER_24H:7:2035-01-02:1", facts, Now));
    }

    [Fact]
    public void BlockReason_MissingData_IsConservative()
    {
        var facts = new ReminderBookingFacts(BookingState.CONFIRMED, Now.AddHours(24), new DateOnly(2035, 1, 2), 1);
        var key = "REMINDER_24H:7:2035-01-02:1";

        Assert.Equal("BOOKING_STATE_INVALID", ReminderRetryEligibility.BlockReason("REMINDER_24H", null, key, facts, Now));
        Assert.Equal("BOOKING_STATE_INVALID", ReminderRetryEligibility.BlockReason("REMINDER_24H", 7, key, null, Now));
        Assert.Equal("APPOINTMENT_CHANGED", ReminderRetryEligibility.BlockReason("REMINDER_24H", 7, null, facts, Now));
        Assert.Equal("APPOINTMENT_CHANGED", ReminderRetryEligibility.BlockReason("REMINDER_24H", 8, key, facts, Now));
        Assert.Null(ReminderRetryEligibility.BlockReason("BOOKING_CREATED", null, null, null, Now));
    }
}
