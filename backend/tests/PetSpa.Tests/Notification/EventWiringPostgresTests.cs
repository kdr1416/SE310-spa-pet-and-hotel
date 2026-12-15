using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PetSpa.Api.Services.Notification;
using PetSpa.Core.DTOs.Billing;
using PetSpa.Core.DTOs.Booking;
using PetSpa.Core.DTOs.Notification;
using PetSpa.Core.Enums;
using PetSpa.Core.Interfaces.Billing;
using PetSpa.Tests.Foundation;

namespace PetSpa.Tests.Notification;

public sealed class EventWiringPostgresTests
{
    private static readonly DateTimeOffset BaseNow = new(2035, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    [Fact]
    public async Task DepositExpirySweep_EnqueuesBookingCancelledInSameTransaction_AndSkipsMissingEmail()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(BaseNow);

        int withEmailId;
        int withoutEmailId;
        await using (var db = fixture.Database.CreateContext())
        {
            var withEmail = await fixture.AddBookingAsync(db, spa: true, roomId: null, deposit: true);
            withEmail.EmailDelivery = "SENT";
            withEmail.TienCocDonDatLich!.HetHanAt = BaseNow.AddMinutes(-5);
            withEmailId = withEmail.Id;

            var withoutEmail = await fixture.AddBookingAsync(db, spa: true, roomId: null, deposit: true);
            withoutEmail.EmailSnapshot = "";
            withoutEmail.EmailDelivery = null;
            withoutEmail.TienCocDonDatLich!.HetHanAt = BaseNow.AddMinutes(-5);
            withoutEmailId = withoutEmail.Id;

            await db.SaveChangesAsync();
        }

        await using (var scope = fixture.Host.Services.CreateAsyncScope())
        {
            var expiry = scope.ServiceProvider.GetRequiredService<IDepositExpiryService>();
            var expiredCount = await expiry.ExpireOverdueDepositsAsync(BaseNow, null, CancellationToken.None);
            expiredCount.Should().Be(2);
        }

        await using var verifyDb = fixture.Database.CreateContext();
        var expiredWithEmail = await verifyDb.DonDatLichSet.Include(x => x.TienCocDonDatLich)
            .SingleAsync(x => x.Id == withEmailId);
        expiredWithEmail.TrangThai.Should().Be(BookingState.CANCELLED);
        expiredWithEmail.TienCocDonDatLich!.TrangThaiYeuCau.Should().Be(DepositRequestState.HET_HAN);
        expiredWithEmail.EmailDelivery.Should().Be("QUEUED");

        var expiredWithoutEmail = await verifyDb.DonDatLichSet.Include(x => x.TienCocDonDatLich)
            .SingleAsync(x => x.Id == withoutEmailId);
        expiredWithoutEmail.TrangThai.Should().Be(BookingState.CANCELLED);
        expiredWithoutEmail.TienCocDonDatLich!.TrangThaiYeuCau.Should().Be(DepositRequestState.HET_HAN);
        expiredWithoutEmail.EmailDelivery.Should().BeNull();

        var outboxRows = await verifyDb.EmailOutboxSet.OrderBy(x => x.Id).ToListAsync();
        var cancelledRow = outboxRows.Should().ContainSingle(x => x.DonDatLichId == withEmailId && x.Loai == "BOOKING_CANCELLED").Subject;
        cancelledRow.DedupeKey.Should().Be($"BOOKING_CANCELLED:{withEmailId}");
        cancelledRow.NguoiNhan.Should().Be("guest@example.test");
        cancelledRow.TrangThai.Should().Be(EmailOutboxStatus.PENDING);

        outboxRows.Should().NotContain(x => x.DonDatLichId == withoutEmailId);
    }

    [Fact]
    public async Task NoShowCancel_RescheduleIdempotency_AndRollbackAtomicity_WorkOnPostgres()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(BaseNow);

        int reschedId;
        int completedId;
        string completedPhone;
        string completedCode;
        int noShowId;
        DateTimeOffset noShowShiftEnd;
        int afternoonSlotId;

        await using (var db = fixture.Database.CreateContext())
        {
            var slots = await db.KhungGioDatLichSet.OrderBy(x => x.Id).ToListAsync();
            afternoonSlotId = slots[1].Id;

            var reschedBooking = await fixture.AddBookingAsync(db, spa: true, roomId: null, deposit: false);
            reschedBooking.TrangThai = BookingState.CONFIRMED;
            reschedBooking.EmailDelivery = "SENT";
            reschedId = reschedBooking.Id;

            var completedBooking = await fixture.AddBookingAsync(db, spa: true, roomId: null, deposit: false);
            completedBooking.TrangThai = BookingState.COMPLETED;
            completedBooking.EmailDelivery = "SENT";
            completedId = completedBooking.Id;
            completedPhone = completedBooking.SoDienThoaiSnapshot;
            completedCode = completedBooking.TrackingCode;

            var noShowBooking = await fixture.AddBookingAsync(db, spa: true, roomId: null, deposit: false);
            noShowBooking.TrangThai = BookingState.CONFIRMED;
            noShowBooking.EmailDelivery = "SENT";
            noShowId = noShowBooking.Id;
            noShowShiftEnd = noShowBooking.MocCuoiCa;

            await db.SaveChangesAsync();
        }

        using var admin = await fixture.AdminClientAsync();
        using var publicClient = fixture.Host.CreateClient();

        // AC1.1: E13 reschedule enqueues 1 row with old & new schedule; same requestId replay keeps 1 row.
        var reschedRequestId = Guid.NewGuid();
        var reschedBody = new RescheduleRequest
        {
            RequestId = reschedRequestId,
            MaKhungGio = afternoonSlotId,
            NgayTra = new DateOnly(2035, 1, 1),
            LyDo = "Khách chuyển sang ca chiều"
        };
        var firstResched = await admin.PostAsJsonAsync($"/api/internal/bookings/{reschedId}/reschedule", reschedBody, JsonOptions);
        firstResched.StatusCode.Should().Be(HttpStatusCode.OK, await firstResched.Content.ReadAsStringAsync());

        var replayResched = await admin.PostAsJsonAsync($"/api/internal/bookings/{reschedId}/reschedule", reschedBody, JsonOptions);
        replayResched.StatusCode.Should().Be(HttpStatusCode.OK, await replayResched.Content.ReadAsStringAsync());

        // AC1.1 / AC1.3: failed E13 & E09 on COMPLETED booking return 409 and enqueue 0 rows.
        var failedResched = await admin.PostAsJsonAsync($"/api/internal/bookings/{completedId}/reschedule",
            new RescheduleRequest
            {
                RequestId = Guid.NewGuid(),
                MaKhungGio = afternoonSlotId,
                NgayTra = new DateOnly(2035, 1, 1),
                LyDo = "Không hợp lệ"
            }, JsonOptions);
        failedResched.StatusCode.Should().Be(HttpStatusCode.Conflict);

        var failedTrackingCancel = await publicClient.PostAsJsonAsync("/api/tracking/cancel",
            new TrackingCancel
            {
                SoDienThoai = completedPhone,
                TrackingCode = completedCode,
                RequestId = Guid.NewGuid(),
                LyDo = "Hủy đơn đã hoàn tất"
            }, JsonOptions);
        failedTrackingCancel.StatusCode.Should().Be(HttpStatusCode.Conflict);

        // AC1.2: E12 NO_SHOW after MocCuoiCa + 30 minutes enqueues 1 BOOKING_CANCELLED row.
        fixture.Clock.UtcNow = noShowShiftEnd.AddMinutes(31);
        var noShowResp = await admin.PostAsJsonAsync($"/api/internal/bookings/{noShowId}/cancel",
            new CancelBooking(Guid.NewGuid(), "NO_SHOW", "Khách không liên hệ: không bắt máy"), JsonOptions);
        noShowResp.StatusCode.Should().Be(HttpStatusCode.OK, await noShowResp.Content.ReadAsStringAsync());

        await using var verifyDb = fixture.Database.CreateContext();
        var rows = await verifyDb.EmailOutboxSet.OrderBy(x => x.Id).ToListAsync();

        var reschedRow = rows.Should().ContainSingle(x => x.DonDatLichId == reschedId && x.Loai == "BOOKING_RESCHEDULED").Subject;
        reschedRow.DedupeKey.Should().Be($"BOOKING_RESCHEDULED:{reschedId}:{reschedRequestId}");
        var payload = JsonSerializer.Deserialize<EmailOutboxPayload>(reschedRow.Payload, JsonOptions)!;
        payload.BatDauCu.Should().NotBeNull();
        payload.KetThucCu.Should().NotBeNull();
        payload.BatDauMoi.Should().NotBeNull();
        payload.KetThucMoi.Should().NotBeNull();
        payload.BatDauMoi.Should().NotBe(payload.BatDauCu);
        (await verifyDb.DonDatLichSet.SingleAsync(x => x.Id == reschedId)).EmailDelivery.Should().Be("QUEUED");

        rows.Should().NotContain(x => x.DonDatLichId == completedId);
        (await verifyDb.DonDatLichSet.SingleAsync(x => x.Id == completedId)).EmailDelivery.Should().Be("SENT");

        var noShowRow = rows.Should().ContainSingle(x => x.DonDatLichId == noShowId && x.Loai == "BOOKING_CANCELLED").Subject;
        noShowRow.DedupeKey.Should().Be($"BOOKING_CANCELLED:{noShowId}");
        var cancelledBooking = await verifyDb.DonDatLichSet.SingleAsync(x => x.Id == noShowId);
        cancelledBooking.TrangThai.Should().Be(BookingState.CANCELLED);
        cancelledBooking.LoaiHuy.Should().Be(CancellationType.NO_SHOW);
        cancelledBooking.EmailDelivery.Should().Be("QUEUED");
    }

    [Fact]
    public async Task ServicesChanged_CoalescesViaPostgresPartialUniqueIndex_RendersAllMutations_AndCreatesNewRowAfterSending()
    {
        var now = new DateTimeOffset(2035, 1, 1, 1, 30, 0, TimeSpan.Zero);
        await using var fixture = await FoundationTestSupport.CreateAsync(now);

        int bookingId;
        int petId;
        int slotId;
        int extraServiceId;

        await using (var db = fixture.Database.CreateContext())
        {
            var booking = await fixture.AddBookingAsync(db, spa: true, roomId: null, deposit: false);
            booking.TrangThai = BookingState.IN_PROGRESS;
            booking.EmailDelivery = "SENT";
            var pet = booking.ChiTietDonDonDatLichItems.Single();
            pet.TrangThaiChamSoc = PetCareState.WAITING;
            pet.SizeChot = SizeBand.S;
            pet.CheckInAt = now.AddMinutes(-10);

            bookingId = booking.Id;
            petId = pet.Id;
            slotId = booking.KhungGioId;
            extraServiceId = await db.DichVuSet.Where(x => x.TenDichVu == "Vệ sinh tai").Select(x => x.Id).SingleAsync();

            await db.SaveChangesAsync();
        }

        using var admin = await fixture.AdminClientAsync();

        // 3 changes within 1 minute -> PostgreSQL partial unique index coalesces into 1 PENDING row at now+10m.
        var e20 = await admin.PostAsJsonAsync($"/api/internal/booking-pets/{petId}/extra-services",
            new ExtraServiceRequest
            {
                RequestId = Guid.NewGuid(),
                MaDichVu = extraServiceId,
                MaKhungGio = slotId,
                LyDo = "Thêm vệ sinh tai"
            }, JsonOptions);
        e20.StatusCode.Should().Be(HttpStatusCode.Created, await e20.Content.ReadAsStringAsync());

        var fee1 = await admin.PostAsJsonAsync($"/api/internal/bookings/{bookingId}/fees",
            new FeeCreate
            {
                RequestId = Guid.NewGuid(),
                TenPhuPhi = "Phụ phí chăm sóc đặc biệt",
                SoTien = 30_000m,
                LyDo = "Bé cần giữ thêm"
            }, JsonOptions);
        fee1.StatusCode.Should().Be(HttpStatusCode.Created, await fee1.Content.ReadAsStringAsync());

        var fee2 = await admin.PostAsJsonAsync($"/api/internal/bookings/{bookingId}/fees",
            new FeeCreate
            {
                RequestId = Guid.NewGuid(),
                TenPhuPhi = "Phụ phí vệ sinh thêm",
                SoTien = 20_000m,
                LyDo = "Khử mùi bổ sung"
            }, JsonOptions);
        fee2.StatusCode.Should().Be(HttpStatusCode.Created, await fee2.Content.ReadAsStringAsync());

        await using (var db = fixture.Database.CreateContext())
        {
            var coalesced = await db.EmailOutboxSet
                .Where(x => x.DonDatLichId == bookingId && x.Loai == "SERVICES_CHANGED")
                .OrderBy(x => x.Id)
                .ToListAsync();
            coalesced.Should().ContainSingle();
            coalesced[0].TrangThai.Should().Be(EmailOutboxStatus.PENDING);
            coalesced[0].GuiLucSomNhat.Should().Be(now.AddMinutes(10));
            (await db.DonDatLichSet.SingleAsync(x => x.Id == bookingId)).EmailDelivery.Should().Be("QUEUED");

            // Transition row 1 to SENDING -> next mutation must create a 2nd PENDING row.
            coalesced[0].TrangThai = EmailOutboxStatus.SENDING;
            coalesced[0].KhoaDen = now.AddMinutes(12);
            await db.SaveChangesAsync();
        }

        var fee3 = await admin.PostAsJsonAsync($"/api/internal/bookings/{bookingId}/fees",
            new FeeCreate
            {
                RequestId = Guid.NewGuid(),
                TenPhuPhi = "Phụ phí phát sinh sau",
                SoTien = 15_000m,
                LyDo = "Phát sinh khi bản đầu đang gửi"
            }, JsonOptions);
        fee3.StatusCode.Should().Be(HttpStatusCode.Created, await fee3.Content.ReadAsStringAsync());

        await using var verifyDb = fixture.Database.CreateContext();
        var allRows = await verifyDb.EmailOutboxSet
            .Where(x => x.DonDatLichId == bookingId && x.Loai == "SERVICES_CHANGED")
            .OrderBy(x => x.Id)
            .ToListAsync();
        allRows.Should().HaveCount(2);
        allRows[0].TrangThai.Should().Be(EmailOutboxStatus.SENDING);
        allRows[1].TrangThai.Should().Be(EmailOutboxStatus.PENDING);

        var rendered = await new EmailTemplateRenderer(verifyDb, EmailTemplateRendererTests.Config)
            .RenderAsync(allRows[1]);
        rendered.TextBody.Should().Contain("Tắm sấy vệ sinh");
        rendered.TextBody.Should().Contain("Vệ sinh tai");
        rendered.TextBody.Should().Contain("Phụ phí chăm sóc đặc biệt");
        rendered.TextBody.Should().Contain("Phụ phí vệ sinh thêm");
        rendered.TextBody.Should().Contain("Phụ phí phát sinh sau");
        rendered.HtmlBody.Should().Contain("Vệ sinh tai");
        WebUtility.HtmlDecode(rendered.HtmlBody).Should().Contain("Phụ phí phát sinh sau");
    }
}
