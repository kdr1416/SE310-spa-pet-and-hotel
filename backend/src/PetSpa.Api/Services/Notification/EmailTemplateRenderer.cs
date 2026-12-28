using PetSpa.Api.Data;
using PetSpa.Api.Services.Booking;
using PetSpa.Core.Entities.Notification;
using PetSpa.Core.DTOs.Notification;
using PetSpa.Core.Enums;
using Microsoft.EntityFrameworkCore;
using System.Globalization;
using System.Net;
using System.Text.Json;

namespace PetSpa.Api.Services.Notification;

public sealed class EmailTemplateRenderer(PetSpaDbContext db, IConfiguration configuration, OtpCodeDeriver? otpCodes = null)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");
    private static readonly TimeZoneInfo Vietnam = TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh");

    public async Task<RenderedEmail> RenderAsync(EmailOutbox row, CancellationToken cancellationToken = default)
    {
        if (row.Loai == "OTP_CHALLENGE") return RenderOtp(row);
        var subject = row.Loai switch
        {
            "BOOKING_CREATED" => "Mã tra cứu lịch PetSpa",
            "BOOKING_CONFIRMED" => "PetSpa đã xác nhận lịch hẹn",
            "BOOKING_RESCHEDULED" => "PetSpa đã đổi lịch hẹn",
            "BOOKING_CANCELLED" => "PetSpa thông báo hủy lịch hẹn",
            "SERVICES_CHANGED" => "PetSpa cập nhật dịch vụ và phụ phí",
            "REMINDER_24H" => "PetSpa nhắc lịch hẹn",
            "REFUND_CONFIRMED" => "PetSpa xác nhận hoàn cọc",
            "TRACKING_RESEND" => "Gửi lại mã tra cứu PetSpa",
            _ => throw new InvalidOperationException("Unsupported email template.")
        };
        if (!Uri.TryCreate(configuration["PublicBaseUrl"], UriKind.Absolute, out var baseUri)
            || baseUri.Scheme is not ("https" or "http") || baseUri.UserInfo.Length > 0
            || baseUri.Query.Length > 0 || baseUri.Fragment.Length > 0)
            throw new InvalidOperationException("PublicBaseUrl must be an absolute HTTP(S) URL without credentials, query or fragment.");
        var payload = JsonSerializer.Deserialize<EmailOutboxPayload>(row.Payload, Json) ?? throw new InvalidOperationException("Invalid email payload.");
        var ids = row.Loai == "TRACKING_RESEND" ? payload.DanhSachMaDon?.Distinct().ToArray()
            : row.DonDatLichId is int id ? [id] : null;
        if (ids is not { Length: > 0 }) throw new InvalidOperationException("Missing email booking IDs.");
        var bookings = await db.DonDatLichSet.AsNoTracking()
            .Include(x => x.ChiTietDonDonDatLichItems).ThenInclude(x => x.DichVuTrongDonChiTietDonItems)
            .Include(x => x.PhuPhiDonDatLichItems).Include(x => x.TienCocDonDatLich)
            .AsSplitQuery().Where(x => ids.Contains(x.Id)).OrderBy(x => x.Id).ToListAsync(cancellationToken);
        if (bookings.Count != ids.Length) throw new InvalidOperationException("Email booking no longer exists.");
        var text = new List<string> { subject };
        var html = new List<string> { $"<h1>{WebUtility.HtmlEncode(subject)}</h1>" };
        void Line(string value) { text.Add(value); html.Add($"<p>{WebUtility.HtmlEncode(value)}</p>"); }
        foreach (var booking in bookings)
        {
            Line($"Mã tra cứu: {booking.TrackingCode}");
            var start = booking.BatDauDuKien;
            var end = booking.KetThucDuKien;
            if (row.Loai == "BOOKING_RESCHEDULED")
            {
                if (payload.BatDauCu is not { } oldStart || payload.KetThucCu is not { } oldEnd)
                    throw new InvalidOperationException("Missing previous schedule.");
                start = payload.BatDauMoi ?? throw new InvalidOperationException("Missing rescheduled start.");
                end = payload.KetThucMoi ?? throw new InvalidOperationException("Missing rescheduled end.");
                Line($"Lịch cũ: {Time(oldStart)} → {Time(oldEnd)} (giờ Việt Nam).");
            }
            Line($"Lịch hẹn: {Time(start)} → {Time(end)} (giờ Việt Nam).");
            if (row.Loai == "BOOKING_CANCELLED")
            {
                Line(booking.LoaiHuy switch
                {
                    CancellationType.CUSTOMER_CANCELLED => "Lịch hẹn đã hủy theo yêu cầu của khách hàng.",
                    CancellationType.NO_SHOW => "Lịch hẹn đã hủy do khách hàng không đến.",
                    CancellationType.STAFF_REJECTED => "PetSpa chưa thể tiếp nhận lịch hẹn này.",
                    _ => "PetSpa đã hủy lịch hẹn. Vui lòng liên hệ cửa hàng để được hỗ trợ."
                });
                if (booking.TienCocDonDatLich is not null) Line("Nếu có khoản cọc cần hoàn, vui lòng liên hệ PetSpa để được hướng dẫn.");
            }
            foreach (var pet in booking.ChiTietDonDonDatLichItems.Where(x => x.HuyAt is null).OrderBy(x => x.Id))
            {
                Line($"Thú cưng: {pet.TenPetSnapshot}");
                foreach (var service in pet.DichVuTrongDonChiTietDonItems.Where(x => x.HuyAt is null).OrderBy(x => x.Id))
                    Line($"Dịch vụ: {service.TenSnapshot}" + (service.GiaChot is { } price ? $" — {Money(price)} VND" : ""));
            }
            foreach (var fee in booking.PhuPhiDonDatLichItems.Where(x => x.HuyAt is null).OrderBy(x => x.Id))
                Line($"Phụ phí: {fee.TenPhuPhi} — {Money(fee.SoTien)} VND");
            Line($"Tổng tạm tính: {Money(booking.TongTamTinh)} VND");
            if (row.Loai == "BOOKING_CREATED" && booking.TienCocDonDatLich is { } deposit)
                Line($"Cọc yêu cầu: {Money(deposit.SoTienYeuCau)} VND; hạn cọc: {Time(deposit.HetHanAt)} (giờ Việt Nam).");
            if (row.Loai == "REMINDER_24H") Line("Vui lòng mang giấy tiêm chủng nếu chính sách dịch vụ yêu cầu.");
            if (row.Loai == "REFUND_CONFIRMED")
            {
                var refund = await db.HoanCocSet.AsNoTracking().SingleAsync(x => x.Id == payload.HoanCocId
                    && x.TienCoc.DonDatLichId == booking.Id, cancellationToken);
                if (refund.HoanAt is not { } refundedAt) throw new InvalidOperationException("Refund has not been completed.");
                Line($"PetSpa đã hoàn {Money(refund.SoTien)} VND. Mã hoàn cọc: {refund.Id}. Thời gian: {Time(refundedAt)} (giờ Việt Nam).");
            }
            var url = baseUri.AbsoluteUri.TrimEnd('/') + "/tracking?code=" + Uri.EscapeDataString(booking.TrackingCode);
            text.Add($"Tra cứu lịch hẹn: {url}");
            html.Add($"<p><a href=\"{WebUtility.HtmlEncode(url)}\">Tra cứu lịch hẹn</a></p>");
        }
        return new(subject, "<!doctype html><html lang=\"vi\"><body>" + string.Join("\n", html) + "</body></html>", string.Join("\n", text));
    }

    // The payload only holds the challenge id; the code is recomputed here so it never sits in the database.
    private RenderedEmail RenderOtp(EmailOutbox row)
    {
        var payload = JsonSerializer.Deserialize<EmailOutboxPayload>(row.Payload, Json);
        if (payload?.ChallengeId is not { } challengeId || otpCodes is null)
            throw new InvalidOperationException("Invalid OTP email payload.");
        var code = otpCodes.Derive(challengeId);
        const string subject = "Mã xác thực OTP PetSpa";
        const string note = "Mã có hiệu lực trong 5 phút. Không chia sẻ mã này với bất kỳ ai.";
        return new(subject,
            "<!doctype html><html lang=\"vi\"><body>" + $"<h1>{WebUtility.HtmlEncode(subject)}</h1><p>Mã OTP của bạn: <strong>{code}</strong></p><p>{note}</p>" + "</body></html>",
            $"{subject}\nMã OTP của bạn: {code}\n{note}");
    }

    private static string Time(DateTimeOffset value) => TimeZoneInfo.ConvertTime(value, Vietnam).ToString("dd/MM/yyyy HH:mm", Vietnamese);
    private static string Money(decimal value) => value.ToString("N0", Vietnamese);
}
