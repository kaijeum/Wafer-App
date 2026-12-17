using System.Net;
using System.Net.Mail;

namespace Wafer.Services;

public class EmailService
{
    private readonly IConfiguration _config;
    private readonly ILogger<EmailService> _logger;

    public EmailService(IConfiguration config, ILogger<EmailService> logger)
    {
        _config = config;
        _logger = logger;
    }

    public async Task<bool> SendEmailAsync(string toEmail, string subject, string htmlBody)
    {
        var host = _config["Email:SmtpHost"]?.Trim();
        var portStr = _config["Email:SmtpPort"]?.Trim();
        var user = _config["Email:SmtpUser"]?.Trim();
        var pass = (_config["Email:SmtpPass"] ?? string.Empty).Replace(" ", "").Trim();
        var from = _config["Email:From"]?.Trim();
        if (string.IsNullOrWhiteSpace(from)) from = user ?? "no-reply@wayfer.app";

        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(user) || string.IsNullOrWhiteSpace(pass))
        {
            _logger.LogInformation("Email queued (SMTP not configured) -> To: {To} | Subject: {Subject}", toEmail, subject);
            return false;
        }

        try
        {
            var port = int.TryParse(portStr, out var p) ? p : 587;
            using var client = new SmtpClient(host, port)
            {
                DeliveryMethod = SmtpDeliveryMethod.Network,
                UseDefaultCredentials = false,
                EnableSsl = true, // STARTTLS (Explicit TLS) on port 587
                Timeout = 10000,
                Credentials = new NetworkCredential(user, pass)
            };
            using var msg = new MailMessage(new MailAddress(from, "WAYFER"), new MailAddress(toEmail))
            {
                Subject = subject,
                Body = htmlBody,
                IsBodyHtml = true
            };
            await client.SendMailAsync(msg);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "SMTP send failed for {To} via {Host}:{Port}", toEmail, host, portStr);
            return false;
        }
    }

    public Task<bool> SendVerificationCodeAsync(string toEmail, string code) =>
        SendEmailAsync(
            toEmail,
            $"Your WAYFER verification code: {code}",
            $"<div style='font-family:sans-serif;padding:24px;background:#F7EBD3;color:#521908;border-radius:16px;'>" +
            $"<h2 style='margin:0 0 8px;'>WAYFER Verification Code</h2>" +
            $"<p style='margin:0 0 16px;'>Use this 6-digit code to verify your sign-in:</p>" +
            $"<div style='font-size:28px;font-weight:800;letter-spacing:6px;background:#521908;color:#FFF8EC;padding:12px 20px;border-radius:12px;display:inline-block;'>{code}</div>" +
            $"<p style='margin:16px 0 0;font-size:12px;color:#6E5B4E;'>Expires in 5 minutes.</p></div>");

    public Task<bool> SendPasswordResetLinkAsync(string toEmail, string verifyUrl) =>
        SendEmailAsync(
            toEmail,
            "Verify your WAYFER password reset",
            $"<div style='font-family:sans-serif;padding:24px;background:#F7EBD3;color:#521908;border-radius:16px;'>" +
            $"<h2 style='margin:0 0 8px;'>Reset Your WAYFER Password</h2>" +
            $"<p style='margin:0 0 16px;'>Click the button below to verify your email and set a new password:</p>" +
            $"<a href='{verifyUrl}' style='display:inline-block;background:#521908;color:#FFF8EC;padding:12px 24px;border-radius:999px;text-decoration:none;font-weight:700;'>Verify Email &amp; Reset Password</a>" +
            $"<p style='margin:16px 0 0;font-size:12px;color:#6E5B4E;'>This link expires in 5 minutes. If you didn't request this, ignore this email.</p></div>");
}
