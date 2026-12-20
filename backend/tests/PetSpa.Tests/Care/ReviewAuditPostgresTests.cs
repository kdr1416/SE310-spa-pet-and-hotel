using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Booking;
using PetSpa.Core.DTOs.Care;
using PetSpa.Core.Enums;
using PetSpa.Tests.Foundation;
using Xunit;

namespace PetSpa.Tests.Care;

// W2-E1: real PostgreSQL enforces fk_audit_log_actor_id, which the in-memory provider does not.
public sealed class ReviewAuditPostgresTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2035-01-01T06:00:00Z");

    [Fact]
    public async Task CustomerReview_PersistsOnceWithNullEmployeeActor_AndDuplicateReturns409()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        string code, phone;
        await using (var db = fixture.Database.CreateContext())
        {
            var booking = await fixture.AddBookingAsync(db, spa: true, deposit: false);
            booking.TrangThai = BookingState.COMPLETED;
            booking.HoanTatAt = Now.AddMinutes(-10);
            await db.SaveChangesAsync();
            code = booking.TrackingCode;
            phone = booking.SoDienThoaiSnapshot;
        }

        using var client = fixture.Host.CreateClient();
        var created = await client.PostAsJsonAsync("/api/tracking/reviews",
            new CreateTrackingReviewRequest(Guid.NewGuid(), phone, code, 5, "QA review"));
        created.StatusCode.Should().Be(HttpStatusCode.Created);

        var duplicate = await client.PostAsJsonAsync("/api/tracking/reviews",
            new CreateTrackingReviewRequest(Guid.NewGuid(), phone, code, 4, "QA review again"));
        duplicate.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await duplicate.Content.ReadFromJsonAsync<ApiResponse<ReviewDto>>())!.ErrorCode.Should().Be("REVIEW_ALREADY_EXISTS");

        await using (var db = fixture.Database.CreateContext())
        {
            (await db.DanhGiaSet.CountAsync()).Should().Be(1);
            var audit = await db.AuditLogSet.SingleAsync(x => x.HanhDong == "TRACKING_REVIEW_CREATE");
            audit.ActorId.Should().BeNull();
            audit.ActorLoai.Should().Be("CUSTOMER");
        }

        using var admin = await fixture.AdminClientAsync();
        var list = await admin.GetFromJsonAsync<ApiResponse<PageReview>>("/api/admin/reviews");
        list!.Data!.TongSo.Should().Be(1);
        list.Data.Items.Single().BinhLuan.Should().Be("QA review");
    }
}
