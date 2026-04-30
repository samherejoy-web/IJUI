using InfoJoy.Api.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using OtpNet;
using QRCoder;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;

namespace InfoJoy.Api.Controllers;

[ApiController]
[Route("")]
[Authorize]
public class TwoFactorController : ControllerBase
{
    private readonly UserManager<AppUser> _userManager;

    public TwoFactorController(UserManager<AppUser> userManager)
    {
        _userManager = userManager;
    }

    private AppUser? GetCurrentUser() => _userManager.Users
        .FirstOrDefault(u => u.Id == User.FindFirstValue(ClaimTypes.NameIdentifier));

    public record Verify2FARequest(string Code);
    public record Disable2FARequest(string Password);
    public record ValidateRecoveryCodeRequest(string Code);

    [HttpGet, Route("Get2FAStatus")]
    public IActionResult Get2FAStatus()
    {
        var user = GetCurrentUser();
        if (user == null) return Unauthorized();
        return Ok(new {
            IsEnabled = user.TwoFactorEnabled,
            HasRecoveryCodes = !string.IsNullOrEmpty(user.RecoveryCodesJson),
            HasSecret = !string.IsNullOrEmpty(user.TwoFactorSecret)
        });
    }

    [HttpPost, Route("Enable2FA")]
    public async Task<IActionResult> Enable2FA()
    {
        var user = GetCurrentUser();
        if (user == null) return Unauthorized();
        if (user.TwoFactorEnabled)
            return BadRequest(new { message = "2FA is already enabled." });

        var key = KeyGeneration.GenerateRandomKey(20);
        var base32Secret = Base32Encoding.ToString(key);
        user.TwoFactorSecret = base32Secret;
        await _userManager.UpdateAsync(user);

        var issuer = "InfoJoy";
        var otpUri = $"otpauth://totp/{Uri.EscapeDataString(issuer)}:{Uri.EscapeDataString(user.Email ?? "")}?secret={base32Secret}&issuer={Uri.EscapeDataString(issuer)}&algorithm=SHA1&digits=6&period=30";

        using var qrGenerator = new QRCodeGenerator();
        using var qrData = qrGenerator.CreateQrCode(otpUri, QRCodeGenerator.ECCLevel.Q);
        using var qrCode = new PngByteQRCode(qrData);
        var qrBytes = qrCode.GetGraphic(4);
        var qrBase64 = Convert.ToBase64String(qrBytes);

        return Ok(new {
            QrCodeImageBase64 = $"data:image/png;base64,{qrBase64}",
            ManualEntryKey = base32Secret,
            OtpUri = otpUri
        });
    }

    [HttpPost, Route("Verify2FA")]
    public async Task<IActionResult> Verify2FA([FromBody] Verify2FARequest req)
    {
        var user = GetCurrentUser();
        if (user == null) return Unauthorized();
        if (string.IsNullOrEmpty(user.TwoFactorSecret))
            return BadRequest(new { message = "2FA setup not initiated. Call Enable2FA first." });

        var key = Base32Encoding.ToBytes(user.TwoFactorSecret);
        var totp = new Totp(key);
        var isValid = totp.VerifyTotp(req.Code, out _, new VerificationWindow(1, 1));

        if (!isValid)
            return BadRequest(new { message = "Invalid code. Please try again." });

        await _userManager.SetTwoFactorEnabledAsync(user, true);

        var codes = Enumerable.Range(0, 8)
            .Select(_ => $"{RandomNumberGenerator.GetInt32(100000, 999999)}-{RandomNumberGenerator.GetInt32(100000, 999999)}")
            .ToArray();
        var hashedCodes = codes.Select(c =>
            Convert.ToBase64String(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(c)))).ToArray();
        user.RecoveryCodesJson = JsonSerializer.Serialize(hashedCodes);
        await _userManager.UpdateAsync(user);

        return Ok(new { message = "2FA enabled successfully.", RecoveryCodes = codes });
    }

    [HttpPost, Route("Disable2FA")]
    public async Task<IActionResult> Disable2FA([FromBody] Disable2FARequest req)
    {
        var user = GetCurrentUser();
        if (user == null) return Unauthorized();

        var passwordValid = await _userManager.CheckPasswordAsync(user, req.Password);
        if (!passwordValid)
            return BadRequest(new { message = "Incorrect password." });

        await _userManager.SetTwoFactorEnabledAsync(user, false);
        user.TwoFactorSecret = null;
        user.RecoveryCodesJson = null;
        await _userManager.UpdateAsync(user);

        return Ok(new { message = "2FA has been disabled." });
    }

    [HttpPost, Route("GenerateRecoveryCodes")]
    public async Task<IActionResult> GenerateRecoveryCodes()
    {
        var user = GetCurrentUser();
        if (user == null) return Unauthorized();
        if (!user.TwoFactorEnabled)
            return BadRequest(new { message = "2FA must be enabled first." });

        var codes = Enumerable.Range(0, 8)
            .Select(_ => $"{RandomNumberGenerator.GetInt32(100000, 999999)}-{RandomNumberGenerator.GetInt32(100000, 999999)}")
            .ToArray();
        var hashedCodes = codes.Select(c =>
            Convert.ToBase64String(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(c)))).ToArray();
        user.RecoveryCodesJson = JsonSerializer.Serialize(hashedCodes);
        await _userManager.UpdateAsync(user);

        return Ok(new { RecoveryCodes = codes });
    }

    [HttpPost, Route("ValidateRecoveryCode"), AllowAnonymous]
    public async Task<IActionResult> ValidateRecoveryCode([FromBody] ValidateRecoveryCodeRequest req)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId)) return Unauthorized();
        var user = await _userManager.FindByIdAsync(userId);
        if (user == null) return Unauthorized();

        if (string.IsNullOrEmpty(user.RecoveryCodesJson))
            return BadRequest(new { message = "No recovery codes available." });

        var codeHash = Convert.ToBase64String(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(req.Code)));
        var codes = JsonSerializer.Deserialize<string[]>(user.RecoveryCodesJson) ?? [];
        if (!codes.Contains(codeHash))
            return BadRequest(new { message = "Invalid recovery code." });

        user.RecoveryCodesJson = JsonSerializer.Serialize(codes.Where(c => c != codeHash).ToArray());
        await _userManager.UpdateAsync(user);

        return Ok(new { message = "Recovery code accepted." });
    }
}
