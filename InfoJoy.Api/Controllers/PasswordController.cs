using InfoJoy.Api.Entities;
using InfoJoy.Api.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using System.Security.Cryptography;

namespace InfoJoy.Api.Controllers;

[ApiController]
[Route("")]
public class PasswordController : ControllerBase
{
    private readonly UserManager<AppUser> _userManager;
    private readonly IEmailService _email;
    private readonly IConfiguration _config;

    public PasswordController(UserManager<AppUser> userManager, IEmailService email, IConfiguration config)
    {
        _userManager = userManager;
        _email = email;
        _config = config;
    }

    public record ForgotPasswordRequest(string Email);
    public record ResetPasswordRequest(string Token, string NewPassword, string ConfirmPassword);

    [HttpPost, Route("ForgotPassword")]
    public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordRequest req)
    {
        // Always return 200 regardless of whether email exists (prevents enumeration)
        if (!string.IsNullOrWhiteSpace(req.Email))
        {
            var user = await _userManager.FindByEmailAsync(req.Email);
            if (user != null && user.IsActive)
            {
                var resetToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48))
                    .Replace("+", "-").Replace("/", "_").Replace("=", "");
                user.PasswordResetTokenHash = Convert.ToBase64String(
                    SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(resetToken)));
                user.PasswordResetExpiresUtc = DateTime.UtcNow.AddHours(1);
                await _userManager.UpdateAsync(user);

                var frontendUrl = _config["FrontendUrl"] ?? "http://localhost:3001";
                var resetLink = $"{frontendUrl}/reset-password?token={Uri.EscapeDataString(resetToken)}";
                await _email.SendPasswordResetAsync(req.Email, user.FirstName, resetLink);
            }
        }
        return Ok(new { message = "If an account exists, a password reset link has been sent." });
    }

    [HttpGet, Route("ValidateResetToken")]
    public IActionResult ValidateResetToken([FromQuery] string token)
    {
        if (string.IsNullOrWhiteSpace(token))
            return BadRequest(new { valid = false });

        var tokenHash = Convert.ToBase64String(
            SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token)));
        var user = _userManager.Users.FirstOrDefault(u => u.PasswordResetTokenHash == tokenHash);

        if (user == null || user.PasswordResetExpiresUtc < DateTime.UtcNow)
            return Ok(new { valid = false, message = "Token is invalid or has expired." });

        return Ok(new { valid = true });
    }

    [HttpPost, Route("ResetPassword")]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequest req)
    {
        if (req.NewPassword != req.ConfirmPassword)
            return BadRequest(new { message = "Passwords do not match." });

        if (string.IsNullOrWhiteSpace(req.Token))
            return BadRequest(new { message = "Token is required." });

        var tokenHash = Convert.ToBase64String(
            SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(req.Token)));
        var user = _userManager.Users.FirstOrDefault(u => u.PasswordResetTokenHash == tokenHash);

        if (user == null)
            return BadRequest(new { message = "Invalid or already used reset token." });

        if (user.PasswordResetExpiresUtc < DateTime.UtcNow)
            return BadRequest(new { message = "Reset token has expired. Please request a new one.", code = "EXPIRED" });

        var removeResult = await _userManager.RemovePasswordAsync(user);
        if (!removeResult.Succeeded)
            return BadRequest(new { message = "Failed to update password." });

        var addResult = await _userManager.AddPasswordAsync(user, req.NewPassword);
        if (!addResult.Succeeded)
            return BadRequest(new { message = string.Join("; ", addResult.Errors.Select(e => e.Description)) });

        // Invalidate token + all refresh tokens
        user.PasswordResetTokenHash = null;
        user.PasswordResetExpiresUtc = null;
        user.RefreshTokenHash = null;
        user.RefreshTokenFamily = null;
        user.RefreshTokenExpiresUtc = null;
        await _userManager.UpdateAsync(user);

        return Ok(new { message = "Password has been reset successfully. Please sign in with your new password." });
    }
}
