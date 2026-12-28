using System.Globalization;
using PetSpa.Core.Enums;

namespace PetSpa.Api.Services.Notification;

/// <summary>The booking fields that decide whether an old REMINDER_24H row still describes the current appointment.</summary>
public sealed record ReminderBookingFacts(
    BookingState TrangThai, DateTimeOffset BatDauDuKien, DateOnly Ngay, int CaLamViecId);

/// <summary>
/// S3-O1 (O1-05): single rule shared by E65 (<c>choPhepGuiLai</c>) and E66 (re-validation at mutation time), so the
/// list and the retry can never disagree. A DEAD REMINDER_24H may be retried only while it is still appropriate:
/// <list type="number">
/// <item>the appointment is strictly in the future (<c>BatDauDuKien &gt; now</c>; equal to the start is NOT eligible);</item>
/// <item>the booking is CONFIRMED — the only state <see cref="ReminderScheduler"/> (S3-N3) enqueues reminders for;</item>
/// <item>the row's dedupe key equals the key the scheduler would build for the booking's current day and shift, i.e.
/// the reminder was not produced for an appointment that has since been rescheduled to another day/shift.</item>
/// </list>
/// The reminder payload carries no schedule data, so the dedupe key (<c>REMINDER_24H:{bookingId}:{yyyy-MM-dd}:{caId}</c>)
/// is the only existing record of which appointment the reminder was created for. Known limit: a reschedule inside the
/// same day and shift keeps the key; that is benign because the renderer reads the live booking time.
/// Any missing/malformed data is treated as "not eligible" (conservative).
/// </summary>
/// <summary>Stable codes for <c>lyDoKhongChoGuiLai</c> (E65). The UI maps them to Vietnamese text.</summary>
public static class OutboxRetryBlockReason
{
    public const string AppointmentPassed = "APPOINTMENT_PASSED";
    public const string AppointmentChanged = "APPOINTMENT_CHANGED";
    public const string BookingCancelled = "BOOKING_CANCELLED";
    public const string BookingStateInvalid = "BOOKING_STATE_INVALID";
    public const string NewerEmailExists = "NEWER_EMAIL_EXISTS";
    public const string EmailExpired = "EMAIL_EXPIRED";
}

public static class ReminderRetryEligibility
{
    public const string ReminderLoai = "REMINDER_24H";

    public const string RejectedMessage = "Không thể gửi lại email nhắc lịch vì lịch hẹn đã qua hoặc không còn phù hợp.";

    public static string ExpectedDedupeKey(int bookingId, DateOnly ngay, int caLamViecId) =>
        string.Create(CultureInfo.InvariantCulture, $"{ReminderLoai}:{bookingId}:{ngay:yyyy-MM-dd}:{caLamViecId}");

    /// <summary>True for every email type other than REMINDER_24H; for reminders applies the rule above.</summary>
    public static bool IsRetryAllowed(
        string loai, int? bookingId, string? dedupeKey, ReminderBookingFacts? booking, DateTimeOffset now) =>
        BlockReason(loai, bookingId, dedupeKey, booking, now) is null;

    /// <summary>
    /// Why the reminder rule rejects a retry, or null when it allows it (always null for other email types). It is the
    /// single source of truth: <see cref="IsRetryAllowed"/> is defined as "no block reason". Checked in order:
    /// missing/cancelled/other booking state → appointment changed (dedupe key no longer matches the booking's current
    /// day + shift, or no key) → appointment passed (<c>BatDauDuKien &lt;= now</c>).
    /// </summary>
    public static string? BlockReason(
        string loai, int? bookingId, string? dedupeKey, ReminderBookingFacts? booking, DateTimeOffset now)
    {
        if (!string.Equals(loai, ReminderLoai, StringComparison.Ordinal)) return null;
        if (bookingId is not int id || booking is null) return OutboxRetryBlockReason.BookingStateInvalid;
        if (booking.TrangThai == BookingState.CANCELLED) return OutboxRetryBlockReason.BookingCancelled;
        if (booking.TrangThai != BookingState.CONFIRMED) return OutboxRetryBlockReason.BookingStateInvalid;
        if (dedupeKey is null
            || !string.Equals(dedupeKey, ExpectedDedupeKey(id, booking.Ngay, booking.CaLamViecId), StringComparison.Ordinal))
            return OutboxRetryBlockReason.AppointmentChanged;
        return booking.BatDauDuKien > now ? null : OutboxRetryBlockReason.AppointmentPassed;
    }
}
