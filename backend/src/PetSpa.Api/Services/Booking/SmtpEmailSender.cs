using System.Globalization;
using MailKit;
using MailKit.Security;
using MimeKit;
using PetSpa.Api.Services.Care;
using PetSpa.Api.Services.Notification;
using PetSpa.Core.Enums;

namespace PetSpa.Api.Services.Booking;

public sealed class SmtpEmailSender(IConfiguration configuration) : IEmailSender, IOutboxEmailSender
{
    public Task SendOtpAsync(string recipient, string otpCode, OtpScope scope, DateTimeOffset expiresAt, CancellationToken cancellationToken)
    {
        var purpose = scope == OtpScope.EXISTING_PETS
            ? "xác thực danh sách thú cưng đã lưu"
            : "xác thực đặt lịch";
        var hcmTime = TimeZoneInfo.ConvertTime(expiresAt, GetClinicTimeZone())
            .ToString("dd/MM/yyyy HH:mm", CultureInfo.GetCultureInfo("vi-VN"));
        return SendAsync(recipient, "Mã OTP xác thực PetSpa",
            $"Mã OTP {purpose} của bạn là {otpCode}. Mã có hiệu lực đến {hcmTime} (giờ Việt Nam) và chỉ dùng một lần.",
            cancellationToken);
    }

    private static TimeZoneInfo GetClinicTimeZone()
    {
        try { return CareOperation.ClinicTimeZone; }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or TypeInitializationException)
        {
            return TimeZoneInfo.FindSystemTimeZoneById("SE Asia Standard Time");
        }
    }
    public Task SendAsync(string recipient, RenderedEmail email, CancellationToken cancellationToken) =>
        SendMimeAsync(recipient, email.Subject, new BodyBuilder { HtmlBody = email.HtmlBody, TextBody = email.TextBody }.ToMessageBody(), cancellationToken);

    public Task SendTrackingCodeAsync(string recipient, string trackingCode, CancellationToken cancellationToken) =>
        SendAsync(recipient, "Mã tra cứu lịch PetSpa",
            $"Mã tra cứu lịch hẹn của bạn là {trackingCode}. Vui lòng giữ mã để tra cứu lịch trên PetSpa.", cancellationToken);

    public Task SendBookingConfirmedAsync(string recipient, string trackingCode, CancellationToken cancellationToken) =>
        SendAsync(recipient, "PetSpa đã xác nhận lịch hẹn",
            $"PetSpa đã xác nhận lịch hẹn của bạn. Mã tra cứu lịch hẹn là {trackingCode}.", cancellationToken);

    public Task SendTrackingResendAsync(string recipient, string trackingCode, CancellationToken ct) =>
        SendAsync(recipient, "Gửi lại mã tra cứu PetSpa",
            $"Mã tra cứu lịch hẹn PetSpa của bạn là {trackingCode}. Đây là mã hiện có của lịch hẹn.", ct);

    public Task SendRefundConfirmedAsync(string recipient, string trackingCode, int refundId, decimal amount,
        DateTimeOffset refundedAt, CancellationToken ct)
    {
        var money = amount.ToString("N0", CultureInfo.GetCultureInfo("vi-VN"));
        var time = TimeZoneInfo.ConvertTime(refundedAt, TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh"))
            .ToString("dd/MM/yyyy HH:mm", CultureInfo.GetCultureInfo("vi-VN"));
        return SendAsync(recipient, "PetSpa xác nhận hoàn cọc",
            $"PetSpa đã hoàn {money} VND cho lịch hẹn {trackingCode}. Mã hoàn cọc: {refundId}. Thời gian: {time} (giờ Việt Nam).", ct);
    }

    private Task SendAsync(string recipient, string subject, string body, CancellationToken cancellationToken) =>
        SendMimeAsync(recipient, subject, new TextPart("plain") { Text = body }, cancellationToken);

    private async Task SendMimeAsync(string recipient, string subject, MimeEntity body, CancellationToken cancellationToken)
    {
        var smtp = configuration.GetSection("Smtp");
        var host = smtp["Host"];
        var from = smtp["From"];
        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(from))
            throw new InvalidOperationException("Thiếu cấu hình SMTP.");

        var port = smtp.GetValue("Port", 587);
        var security = smtp.GetValue("EnableSsl", true) ? port switch
        {
            465 => SecureSocketOptions.SslOnConnect,
            587 => SecureSocketOptions.StartTls,
            _ => throw new InvalidOperationException("SMTP TLS chỉ hỗ trợ cổng 465 hoặc 587 trong cấu hình hiện tại.")
        } : SecureSocketOptions.None;
        var message = new MimeMessage();
        message.From.Add(MailboxAddress.Parse(from));
        message.To.Add(MailboxAddress.Parse(recipient));
        message.Subject = subject;
        message.Body = body;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(8));
        using var client = new MailKit.Net.Smtp.SmtpClient { Timeout = 8000 };
        await client.ConnectAsync(host, port, security, timeout.Token);
        if (smtp["Username"] is { Length: > 0 } username)
            await client.AuthenticateAsync(username, smtp["Password"] ?? throw new InvalidOperationException("Thiếu cấu hình mật khẩu SMTP."), timeout.Token);
        await client.SendAsync(message, timeout.Token);
        await client.DisconnectAsync(true, timeout.Token);
    }
}
