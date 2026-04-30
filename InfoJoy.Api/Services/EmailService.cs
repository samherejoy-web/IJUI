using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace InfoJoy.Api.Services;

public interface IEmailService
{
    Task SendAsync(string toEmail, string toName, string subject, string htmlBody);
    Task SendPasswordResetAsync(string toEmail, string toName, string resetLink);
    Task SendVerificationAsync(string toEmail, string toName, string verifyLink);
    Task SendInviteAsync(string toEmail, string inviterName, string tenantName, string inviteLink);
    Task SendNotificationAsync(string toEmail, string toName, string title, string message);
}

public class EmailService : IEmailService
{
    private readonly IConfiguration _config;
    private readonly ILogger<EmailService> _logger;

    public EmailService(IConfiguration config, ILogger<EmailService> logger)
    {
        _config = config;
        _logger = logger;
    }

    public async Task SendAsync(string toEmail, string toName, string subject, string htmlBody)
    {
        try
        {
            var message = new MimeMessage();
            message.From.Add(new MailboxAddress(
                _config["Email:DisplayName"] ?? "InfoJoy",
                _config["Email:From"] ?? "noreply@infojoy.com"));
            message.To.Add(new MailboxAddress(toName, toEmail));
            message.Subject = subject;
            message.Body = new TextPart("html") { Text = htmlBody };

            using var client = new SmtpClient();
            await client.ConnectAsync(
                _config["Email:Host"] ?? "localhost",
                int.Parse(_config["Email:Port"] ?? "1025"),
                SecureSocketOptions.None);

            var user = _config["Email:Username"];
            var pass = _config["Email:Password"];
            if (!string.IsNullOrEmpty(user))
                await client.AuthenticateAsync(user, pass);

            await client.SendAsync(message);
            await client.DisconnectAsync(true);
            _logger.LogInformation("Email sent to {Email} — {Subject}", toEmail, subject);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send email to {Email}", toEmail);
            // Never throw — email failure must not break the request
        }
    }

    public async Task SendPasswordResetAsync(string toEmail, string toName, string resetLink) =>
        await SendAsync(toEmail, toName, "Reset your InfoJoy password",
            $"""
            <h2>Reset your password</h2>
            <p>Hi {toName},</p>
            <p>Click the link below to reset your password. This link expires in 1 hour.</p>
            <p><a href="{resetLink}" style="background:#6366f1;color:white;padding:12px 24px;border-radius:6px;text-decoration:none;">Reset Password</a></p>
            <p>If you didn't request this, ignore this email.</p>
            """);

    public async Task SendVerificationAsync(string toEmail, string toName, string verifyLink) =>
        await SendAsync(toEmail, toName, "Verify your InfoJoy account",
            $"""
            <h2>Verify your email</h2>
            <p>Hi {toName}, welcome to InfoJoy!</p>
            <p>Please verify your email address to activate your account.</p>
            <p><a href="{verifyLink}" style="background:#6366f1;color:white;padding:12px 24px;border-radius:6px;text-decoration:none;">Verify Email</a></p>
            <p>This link expires in 24 hours.</p>
            """);

    public async Task SendInviteAsync(string toEmail, string inviterName, string tenantName, string inviteLink) =>
        await SendAsync(toEmail, toEmail, $"You've been invited to {tenantName} on InfoJoy",
            $"""
            <h2>You're invited!</h2>
            <p>{inviterName} has invited you to join {tenantName} on InfoJoy.</p>
            <p><a href="{inviteLink}" style="background:#6366f1;color:white;padding:12px 24px;border-radius:6px;text-decoration:none;">Accept Invitation</a></p>
            <p>This link expires in 48 hours.</p>
            """);

    public async Task SendNotificationAsync(string toEmail, string toName, string title, string message) =>
        await SendAsync(toEmail, toName, $"InfoJoy: {title}",
            $"<h3>{title}</h3><p>{message}</p>");
}
