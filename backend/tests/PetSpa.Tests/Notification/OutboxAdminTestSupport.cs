using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PetSpa.Api.Services.Identity;
using PetSpa.Core.Common;
using PetSpa.Core.Entities.Identity;
using PetSpa.Core.Entities.Notification;
using PetSpa.Core.Enums;
using PetSpa.Tests.Foundation;

namespace PetSpa.Tests.Notification;

internal static class OutboxAdminTestSupport
{
    public static readonly DateTimeOffset Now = new(2035, 1, 1, 0, 0, 0, TimeSpan.Zero);
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Creates an employee and returns an authenticated client for it (JWT from the real token service).</summary>
    public static async Task<(HttpClient Client, int ActorId)> ActorAsync(
        FoundationFixture fixture, string user, Role role, bool active = true, bool systemConfig = true)
    {
        await using var db = fixture.Database.CreateContext();
        var actor = new NhanVien
        {
            TenDangNhap = user, TenNhanVien = user, VaiTro = role, IsActive = active, MatKhauHash = "x",
            CreatedAt = Now, UpdatedAt = Now
        };
        db.NhanVienSet.Add(actor);
        await db.SaveChangesAsync();
        if (systemConfig)
        {
            db.NhanVienQuyenSet.Add(new NhanVienQuyen
            { NhanVienId = actor.Id, MaQuyen = "SYSTEM_CONFIG", CapBoiId = actor.Id, CapAt = Now });
            await db.SaveChangesAsync();
        }
        return (ClientFor(fixture, actor), actor.Id);
    }

    public static HttpClient ClientFor(FoundationFixture fixture, NhanVien actor)
    {
        using var scope = fixture.Host.Services.CreateScope();
        var token = scope.ServiceProvider.GetRequiredService<ITokenService>().GenerateToken(actor).Token;
        var client = fixture.Host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    public static async Task RevokeSystemConfigAsync(FoundationFixture fixture, int actorId)
    {
        await using var db = fixture.Database.CreateContext();
        await db.NhanVienQuyenSet.Where(x => x.NhanVienId == actorId && x.MaQuyen == "SYSTEM_CONFIG").ExecuteDeleteAsync();
    }

    public static async Task<int> BookingIdAsync(FoundationFixture fixture, string? delivery = null)
    {
        await using var db = fixture.Database.CreateContext();
        var booking = await fixture.AddBookingAsync(db);
        if (delivery is not null)
        {
            booking.EmailDelivery = delivery;
            await db.SaveChangesAsync();
        }
        return booking.Id;
    }

    public static async Task<int> AddRowAsync(FoundationFixture fixture, int? bookingId, EmailOutboxStatus status = EmailOutboxStatus.DEAD,
        string loai = "BOOKING_CREATED", DateTimeOffset? createdAt = null, string recipient = "guest@example.test",
        int attempts = 0, string? dedupe = null, string payload = "{}", DateTimeOffset? sentAt = null)
    {
        await using var db = fixture.Database.CreateContext();
        var row = new EmailOutbox
        {
            Loai = loai, DonDatLichId = bookingId, NguoiNhan = recipient, TrangThai = status, SoLanThu = attempts,
            GuiLucSomNhat = createdAt ?? Now, CreatedAt = createdAt ?? Now, DedupeKey = dedupe, Payload = payload,
            LoiCuoi = status is EmailOutboxStatus.DEAD or EmailOutboxStatus.FAILED ? "DELIVERY_FAILED" : null,
            SentAt = sentAt ?? (status == EmailOutboxStatus.SENT ? createdAt ?? Now : null),
            KhoaDen = status == EmailOutboxStatus.SENDING ? Now.AddMinutes(2) : null
        };
        db.EmailOutboxSet.Add(row);
        await db.SaveChangesAsync();
        return row.Id;
    }

    public static async Task<(int Status, ApiResponse<T>? Body, string Raw)> ReadAsync<T>(HttpResponseMessage response)
    {
        var raw = await response.Content.ReadAsStringAsync();
        var body = string.IsNullOrWhiteSpace(raw) ? null : JsonSerializer.Deserialize<ApiResponse<T>>(raw, Json);
        return ((int)response.StatusCode, body, raw);
    }
}
