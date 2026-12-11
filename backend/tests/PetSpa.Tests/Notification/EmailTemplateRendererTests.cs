using Microsoft.Extensions.Configuration;
using PetSpa.Api.Services.Notification;
using PetSpa.Core.DTOs.Notification;
using PetSpa.Core.Entities.Notification;
using PetSpa.Core.Enums;
using PetSpa.Core.Entities.Billing;
using Microsoft.EntityFrameworkCore;
using PetSpa.Api.Data;
using PetSpa.Tests.Foundation;
using System.Text.Json;

namespace PetSpa.Tests.Notification;

public sealed class EmailTemplateRendererTests
{
    private static readonly DateTimeOffset Now = new(2035, 1, 1, 0, 0, 0, TimeSpan.Zero);
    internal static IConfiguration Config => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    { ["PublicBaseUrl"] = "https://petspa.example.test" }).Build();

    [Theory]
    [InlineData(null)]
    [InlineData("javascript:alert(1)")]
    [InlineData("https://petspa.example.test/?email=private@example.test")]
    [InlineData("https://user:password@petspa.example.test")]
    public async Task InvalidPublicBaseUrl_FailsBeforeSending(string? url)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["PublicBaseUrl"] = url }).Build();
        await using var db = new PetSpaDbContext(new DbContextOptionsBuilder<PetSpaDbContext>()
            .UseNpgsql("Host=127.0.0.1;Port=1;Database=unused").Options);
        await Assert.ThrowsAsync<InvalidOperationException>(() => new EmailTemplateRenderer(db, config)
            .RenderAsync(new EmailOutbox { Loai = "BOOKING_CREATED", DonDatLichId = 1 }));
    }

    [Theory]
    [InlineData("BOOKING_CREATED")]
    [InlineData("BOOKING_CONFIRMED")]
    [InlineData("BOOKING_RESCHEDULED")]
    [InlineData("BOOKING_CANCELLED")]
    [InlineData("SERVICES_CHANGED")]
    [InlineData("REMINDER_24H")]
    public async Task BookingTemplates_HtmlAndText_EncodeContent_UseVietnamTimeAndCodeOnlyLink(string type)
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        await using var db = fixture.Database.CreateContext();
        var booking = await fixture.AddBookingAsync(db);
        booking.LyDoHuy = "PRIVATE INTERNAL NOTE";
        booking.LoaiHuy = CancellationType.NO_SHOW;
        booking.ChiTietDonDonDatLichItems.First().TenPetSnapshot = "<script>Pet</script>";
        await db.SaveChangesAsync();
        var row = new EmailOutbox { Loai = type, DonDatLichId = booking.Id, NguoiNhan = booking.EmailSnapshot,
            Payload = JsonSerializer.Serialize(new EmailOutboxPayload { BatDauCu = Now.AddDays(-1), KetThucCu = Now,
                BatDauMoi = booking.BatDauDuKien, KetThucMoi = booking.KetThucDuKien }) };
        var email = await new EmailTemplateRenderer(db, Config).RenderAsync(row);
        Assert.NotEmpty(email.Subject);
        Assert.Contains(booking.TrackingCode, email.TextBody);
        Assert.Contains(booking.TrackingCode, email.HtmlBody);
        Assert.Contains("01/01/2035 08:00", email.TextBody);
        Assert.Contains("giờ Việt Nam", email.TextBody);
        var url = $"https://petspa.example.test/tracking?code={booking.TrackingCode}";
        Assert.Contains(url, email.TextBody);
        Assert.Contains(url, email.HtmlBody);
        Assert.DoesNotContain(booking.SoDienThoaiSnapshot, email.HtmlBody);
        Assert.DoesNotContain(booking.EmailSnapshot, email.HtmlBody);
        Assert.DoesNotContain("PRIVATE INTERNAL NOTE", email.TextBody + email.HtmlBody);
        Assert.DoesNotContain("<script>", email.HtmlBody);
        Assert.Contains("&lt;script&gt;", email.HtmlBody);
        if (type == "BOOKING_CREATED") Assert.Contains("45.000", email.TextBody);
        if (type == "BOOKING_CANCELLED") Assert.Contains("không đến", email.TextBody);
        if (type == "BOOKING_RESCHEDULED") Assert.Contains("31/12/2034 07:00", email.TextBody);
    }

    [Fact]
    public async Task Rescheduled_RenderAfterAnotherReschedule_PreservesBothEventSchedules()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        await using var db = fixture.Database.CreateContext();
        var booking = await fixture.AddBookingAsync(db);
        var row = new EmailOutbox { Loai = "BOOKING_RESCHEDULED", DonDatLichId = booking.Id,
            Payload = JsonSerializer.Serialize(new EmailOutboxPayload { BatDauCu = Now, KetThucCu = Now.AddHours(1),
                BatDauMoi = Now.AddDays(1), KetThucMoi = Now.AddDays(1).AddHours(1) }) };
        booking.BatDauDuKien = Now.AddDays(3);
        booking.KetThucDuKien = Now.AddDays(3).AddHours(1);
        await db.SaveChangesAsync();
        var email = await new EmailTemplateRenderer(db, Config).RenderAsync(row);
        Assert.Contains("01/01/2035 07:00", email.TextBody);
        Assert.Contains("02/01/2035 07:00", email.TextBody);
        Assert.Contains("02/01/2035 08:00", email.TextBody);
        Assert.DoesNotContain("04/01/2035", email.TextBody + email.HtmlBody);
    }

    [Fact]
    public async Task ServicesChanged_RendersCurrentServicesAndTotal_NotEnqueuedSnapshot()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        await using var db = fixture.Database.CreateContext();
        var booking = await fixture.AddBookingAsync(db);
        var row = new EmailOutbox { Loai = "SERVICES_CHANGED", DonDatLichId = booking.Id };
        booking.ChiTietDonDonDatLichItems.First().DichVuTrongDonChiTietDonItems.First().TenSnapshot = "Dịch vụ mới nhất";
        booking.TongTamTinh = 345000;
        await db.SaveChangesAsync();
        var email = await new EmailTemplateRenderer(db, Config).RenderAsync(row);
        Assert.Contains("Dịch vụ mới nhất", email.TextBody);
        Assert.Contains("345.000", email.TextBody);
    }

    [Fact]
    public async Task RefundConfirmed_PreservesAmountIdAndVietnamTime_ExcludesPrivateDetails()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        await using var db = fixture.Database.CreateContext();
        var booking = await fixture.AddBookingAsync(db);
        var refund = new HoanCoc { RequestId = Guid.NewGuid(), TienCoc = booking.TienCocDonDatLich!,
            SoTien = 45000, HoanAt = Now, TrangThai = RefundState.DA_HOAN, LyDo = "PRIVATE REASON",
            ThamChieu = "PRIVATE BANK", BangChungPath = "private/proof", TaoBoiId = (await db.NhanVienSet.FirstAsync()).Id };
        db.HoanCocSet.Add(refund);
        await db.SaveChangesAsync();
        var row = new EmailOutbox { Loai = "REFUND_CONFIRMED", DonDatLichId = booking.Id,
            Payload = JsonSerializer.Serialize(new EmailOutboxPayload { HoanCocId = refund.Id }) };
        var email = await new EmailTemplateRenderer(db, Config).RenderAsync(row);
        Assert.Contains("45.000", email.TextBody);
        Assert.Contains($"Mã hoàn cọc: {refund.Id}", email.TextBody);
        Assert.Contains("01/01/2035 07:00", email.TextBody);
        Assert.DoesNotContain("PRIVATE", email.TextBody + email.HtmlBody);
        Assert.DoesNotContain("private/proof", email.TextBody + email.HtmlBody);
    }

    [Fact]
    public async Task TrackingResend_RendersMultipleBookingsWithoutRecipientInLink()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        await using var db = fixture.Database.CreateContext();
        var a = await fixture.AddBookingAsync(db);
        var b = await fixture.AddBookingAsync(db);
        var row = new EmailOutbox { Loai = "TRACKING_RESEND", NguoiNhan = a.EmailSnapshot,
            Payload = JsonSerializer.Serialize(new EmailOutboxPayload { DanhSachMaDon = [a.Id, b.Id] }) };
        var email = await new EmailTemplateRenderer(db, Config).RenderAsync(row);
        Assert.Contains(a.TrackingCode, email.TextBody);
        Assert.Contains(b.TrackingCode, email.TextBody);
        Assert.DoesNotContain(a.EmailSnapshot, email.TextBody);
    }
}
