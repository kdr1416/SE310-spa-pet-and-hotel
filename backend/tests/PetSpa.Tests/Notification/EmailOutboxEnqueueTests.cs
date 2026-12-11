using Microsoft.EntityFrameworkCore;
using PetSpa.Api.Services.Notification;
using PetSpa.Core.DTOs.Notification;
using PetSpa.Tests.Foundation;

namespace PetSpa.Tests.Notification;

public sealed class EmailOutboxEnqueueTests
{
    private static readonly DateTimeOffset Now = new(2035, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Enqueue_UsesBusinessTransaction_Deduplicates_AndNeverNeedsSmtp()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        await using var db = fixture.Database.CreateContext();
        var booking = await fixture.AddBookingAsync(db);
        var service = new EmailOutboxService(db, fixture.Clock);
        await using (var transaction = await db.Database.BeginTransactionAsync())
        {
            Assert.True(await service.EnqueueAsync(new("BOOKING_CREATED", booking.Id)));
            Assert.False(await service.EnqueueAsync(new("BOOKING_CREATED", booking.Id)));
            Assert.Single(await db.EmailOutboxSet.ToListAsync());
            await transaction.RollbackAsync();
        }
        Assert.Empty(await db.EmailOutboxSet.ToListAsync());
        await using (var transaction = await db.Database.BeginTransactionAsync())
        {
            Assert.True(await service.EnqueueAsync(new("BOOKING_CREATED", booking.Id)));
            await transaction.CommitAsync();
        }
        var row = await db.EmailOutboxSet.SingleAsync();
        Assert.Equal(booking.EmailSnapshot, row.NguoiNhan);
        Assert.Equal($"BOOKING_CREATED:{booking.Id}", row.DedupeKey);
        Assert.Equal(Now, row.GuiLucSomNhat);
    }

    [Fact]
    public async Task Enqueue_RequiresTransaction_SkipsMissingEmail_AndCoalescesServicesForTenMinutes()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        await using var db = fixture.Database.CreateContext();
        var booking = await fixture.AddBookingAsync(db);
        var service = new EmailOutboxService(db, fixture.Clock);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.EnqueueAsync(new("BOOKING_CONFIRMED", booking.Id)));
        await using var tx = await db.Database.BeginTransactionAsync();
        booking.EmailSnapshot = "";
        await db.SaveChangesAsync();
        Assert.False(await service.EnqueueAsync(new("BOOKING_CONFIRMED", booking.Id)));
        booking.EmailSnapshot = "snapshot@example.test";
        await db.SaveChangesAsync();
        Assert.True(await service.EnqueueAsync(new("SERVICES_CHANGED", booking.Id)));
        fixture.Clock.UtcNow += TimeSpan.FromMinutes(1);
        Assert.False(await service.EnqueueAsync(new("SERVICES_CHANGED", booking.Id)));
        var row = await db.EmailOutboxSet.SingleAsync();
        Assert.Null(row.DedupeKey);
        Assert.Equal(Now.AddMinutes(10), row.GuiLucSomNhat);
        Assert.Equal("snapshot@example.test", row.NguoiNhan);
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE email_outbox SET trang_thai = 'SENDING' WHERE id = {row.Id}");
        Assert.True(await service.EnqueueAsync(new("SERVICES_CHANGED", booking.Id)));
        Assert.Equal(2, await db.EmailOutboxSet.CountAsync());
        await tx.CommitAsync();
    }

    [Fact]
    public async Task Reminder_DeduplicatesByBookingDateAndSlot_AllowsNewSlot()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        await using var db = fixture.Database.CreateContext();
        var booking = await fixture.AddBookingAsync(db);
        await using var tx = await db.Database.BeginTransactionAsync();
        var service = new EmailOutboxService(db, fixture.Clock);
        var request = new EnqueueEmailRequest("REMINDER_24H", booking.Id) { NgayNhac = new(2035, 1, 2), CaId = 1 };
        Assert.True(await service.EnqueueAsync(request));
        Assert.False(await service.EnqueueAsync(request));
        Assert.True(await service.EnqueueAsync(request with { CaId = 2 }));
        var rows = await db.EmailOutboxSet.OrderBy(x => x.Id).ToListAsync();
        Assert.Equal($"REMINDER_24H:{booking.Id}:2035-01-02:1", rows[0].DedupeKey);
        Assert.Equal($"REMINDER_24H:{booking.Id}:2035-01-02:2", rows[1].DedupeKey);
        await tx.CommitAsync();
    }

    [Fact]
    public async Task Enqueue_ReschedulePreservesParameters_AndTrackingResendHasNoBookingAssociation()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        await using var db = fixture.Database.CreateContext();
        var booking = await fixture.AddBookingAsync(db);
        await using var tx = await db.Database.BeginTransactionAsync();
        var service = new EmailOutboxService(db, fixture.Clock);
        var request = new EnqueueEmailRequest("BOOKING_RESCHEDULED", booking.Id)
        {
            RequestId = Guid.NewGuid(), BatDauCu = Now, KetThucCu = Now.AddHours(1),
            BatDauMoi = Now.AddDays(1), KetThucMoi = Now.AddDays(1).AddHours(1)
        };
        Assert.True(await service.EnqueueAsync(request));
        Assert.False(await service.EnqueueAsync(request));
        Assert.True(await service.EnqueueAsync(new("TRACKING_RESEND") { DanhSachMaDon = [booking.Id] }));
        var rows = await db.EmailOutboxSet.OrderBy(x => x.Id).ToListAsync();
        Assert.Contains("batDauCu", rows[0].Payload);
        Assert.Contains("batDauMoi", rows[0].Payload);
        Assert.DoesNotContain(booking.EmailSnapshot, rows[0].Payload);
        Assert.Null(rows[1].DonDatLichId);
        Assert.Null(rows[1].DedupeKey);
        Assert.Equal(booking.EmailSnapshot, rows[1].NguoiNhan);
        await tx.CommitAsync();
    }
}
