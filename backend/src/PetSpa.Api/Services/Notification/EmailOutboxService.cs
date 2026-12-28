using PetSpa.Api.Data;
using PetSpa.Core.DTOs.Notification;
using PetSpa.Core.Entities.Notification;
using PetSpa.Core.Enums;
using PetSpa.Core.Interfaces.Notification;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PetSpa.Api.Services.Notification;

public sealed class EmailOutboxService(PetSpaDbContext db, TimeProvider clock) : IEmailOutbox
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    public async Task<bool> EnqueueAsync(EnqueueEmailRequest request, CancellationToken cancellationToken = default)
    {
        var isRelational = db.Database.IsRelational();
        if (isRelational && db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Enqueue requires the caller's business transaction.");

        var id = request.DonDatLichId;
        string recipient;
        if (request.Loai == "TRACKING_RESEND")
        {
            if (id is not null || request.DanhSachMaDon is not { Count: > 0 } ids)
                throw new ArgumentException("TRACKING_RESEND requires booking IDs without a booking association.");
            var bookings = await db.DonDatLichSet.AsNoTracking().Where(x => ids.Contains(x.Id))
                .Select(x => new { x.Id, x.EmailSnapshot }).ToListAsync(cancellationToken);
            if (bookings.Count != ids.Distinct().Count() || bookings.Select(x => x.EmailSnapshot).Distinct(StringComparer.OrdinalIgnoreCase).Count() != 1)
                throw new ArgumentException("Tracking bookings must share one email snapshot.");
            recipient = bookings[0].EmailSnapshot;
        }
        else if (request.Loai == "OTP_CHALLENGE")
        {
            if (id is not null || request.ChallengeId is null || string.IsNullOrWhiteSpace(request.MucDich) || request.Recipient is null)
                throw new ArgumentException("OTP_CHALLENGE requires ChallengeId, MucDich and Recipient without a booking association.");
            recipient = request.Recipient;
        }
        else
        {
            recipient = await db.DonDatLichSet.AsNoTracking().Where(x => x.Id == id)
                .Select(x => x.EmailSnapshot).SingleAsync(cancellationToken);
        }
        if (string.IsNullOrWhiteSpace(recipient)) return false;

        string? dedupeKey = request.Loai switch
        {
            "BOOKING_CREATED" or "BOOKING_CONFIRMED" or "BOOKING_CANCELLED" => $"{request.Loai}:{id}",
            "BOOKING_RESCHEDULED" when request.RequestId is not null && request.BatDauCu is not null && request.KetThucCu is not null
                && request.BatDauMoi is not null && request.KetThucMoi is not null => $"BOOKING_RESCHEDULED:{id}:{request.RequestId}",
            "REMINDER_24H" when request.NgayNhac is not null && request.CaId is not null => $"REMINDER_24H:{id}:{request.NgayNhac:yyyy-MM-dd}:{request.CaId}",
            "REFUND_CONFIRMED" when request.HoanCocId is not null => $"REFUND_CONFIRMED:{request.HoanCocId}",
            "OTP_CHALLENGE" => $"OTP_CHALLENGE:{request.ChallengeId:N}",
            "SERVICES_CHANGED" or "TRACKING_RESEND" => null,
            _ => throw new ArgumentException("Unsupported email event or missing event parameters.")
        };
        if (request.Loai == "REFUND_CONFIRMED" && !await db.HoanCocSet.AnyAsync(x =>
                x.Id == request.HoanCocId && x.TienCoc.DonDatLichId == id, cancellationToken))
            throw new ArgumentException("Refund does not belong to the booking.");
        var payload = JsonSerializer.Serialize(new EmailOutboxPayload
        {
            HoanCocId = request.HoanCocId, BatDauCu = request.BatDauCu, KetThucCu = request.KetThucCu,
            BatDauMoi = request.BatDauMoi, KetThucMoi = request.KetThucMoi,
            DanhSachMaDon = request.DanhSachMaDon?.Distinct().Order().ToArray(),
            ChallengeId = request.ChallengeId, MucDich = request.MucDich
        }, Json);
        var now = clock.GetUtcNow();
        var earliest = request.Loai == "SERVICES_CHANGED" ? now.AddMinutes(10) : now;
        if (!isRelational)
        {
            if (dedupeKey is not null && await db.EmailOutboxSet.AnyAsync(x => x.DedupeKey == dedupeKey, cancellationToken))
                return false;
            if (request.Loai == "SERVICES_CHANGED" && id is int bookingId &&
                await db.EmailOutboxSet.AnyAsync(x => x.DonDatLichId == bookingId && x.Loai == "SERVICES_CHANGED" && x.TrangThai == EmailOutboxStatus.PENDING, cancellationToken))
                return false;

            db.EmailOutboxSet.Add(new EmailOutbox
            {
                Loai = request.Loai,
                DonDatLichId = id,
                NguoiNhan = recipient,
                Payload = payload,
                DedupeKey = dedupeKey,
                TrangThai = EmailOutboxStatus.PENDING,
                GuiLucSomNhat = earliest,
                CreatedAt = now
            });
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        // The caller has already saved its business state. This is the last write; no extra row locks or SaveChanges.
        return await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO email_outbox (loai, don_dat_lich_id, nguoi_nhan, payload, dedupe_key, gui_luc_som_nhat, created_at)
            VALUES ({request.Loai}, {id}, {recipient}, CAST({payload} AS jsonb), {dedupeKey}, {earliest}, {now})
            ON CONFLICT DO NOTHING
            """, cancellationToken) == 1;
    }
}
