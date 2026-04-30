using InfoJoy.Api.Data;
using InfoJoy.Api.Entities;
using InfoJoy.Api.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using System.Security.Cryptography;

namespace InfoJoy.Api.Controllers;

[ApiController]
[Route("")]
public class RegistrationController : ControllerBase
{
    private readonly UserManager<AppUser> _userManager;
    private readonly RoleManager<IdentityRole> _roleMgr;
    private readonly InfoJoyContext _db;
    private readonly IEmailService _email;
    private readonly IConfiguration _config;

    public RegistrationController(UserManager<AppUser> userManager, RoleManager<IdentityRole> roleMgr,
        InfoJoyContext db, IEmailService email, IConfiguration config)
    {
        _userManager = userManager;
        _roleMgr = roleMgr;
        _db = db;
        _email = email;
        _config = config;
    }

    public record RegisterRequest(
        string FirstName, string LastName, string Email, string Password,
        string CompanyName, string Country, string? State, string? City,
        string? Title, string? Phone);

    public record VerifyEmailRequest(string Token);
    public record ResendVerificationRequest(string Email);

    [HttpPost, Route("Register")]
    public async Task<IActionResult> Register([FromBody] RegisterRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Email) || string.IsNullOrWhiteSpace(req.Password))
            return BadRequest(new { message = "Email and password are required." });

        var existing = await _userManager.FindByEmailAsync(req.Email);
        if (existing != null)
            return Conflict(new { message = "An account with this email already exists." });

        // Create tenant
        var tenantId = $"tenant-{Guid.NewGuid():N}";
        var tenant = new Tenant
        {
            TenantId = tenantId,
            TenantName = req.CompanyName,
            IsActive = true,
            CreatedOnUtc = DateTime.UtcNow
        };
        _db.Tenants.Add(tenant);

        // Email verification token (plain, stored hashed)
        var verifyToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48))
            .Replace("+", "-").Replace("/", "_").Replace("=", "");
        var verifyTokenHash = Convert.ToBase64String(
            SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(verifyToken)));

        var user = new AppUser
        {
            UserName = req.Email,
            Email = req.Email,
            FirstName = req.FirstName,
            LastName = req.LastName,
            CompanyName = req.CompanyName,
            Country = req.Country ?? "",
            State = req.State ?? "",
            City = req.City ?? "",
            Title = req.Title ?? "",
            ContactNo = req.Phone ?? "",
            TenantId = tenantId,
            Role = "TenantRole",
            IsOwner = true,
            IsActive = true,
            EmailVerificationToken = verifyTokenHash,
            EmailVerificationExpiresUtc = DateTime.UtcNow.AddHours(24),
            IsEmailVerified = false
        };

        var result = await _userManager.CreateAsync(user, req.Password);
        if (!result.Succeeded)
            return BadRequest(new { message = string.Join("; ", result.Errors.Select(e => e.Description)) });

        // Wire tenant owner now that we have the user Id
        tenant.OwnerId = user.Id;

        if (!await _roleMgr.RoleExistsAsync("TenantRole"))
            await _roleMgr.CreateAsync(new IdentityRole("TenantRole"));
        await _userManager.AddToRoleAsync(user, "TenantRole");
        await _db.SaveChangesAsync();

        var frontendUrl = _config["FrontendUrl"] ?? "http://localhost:3001";
        var verifyLink = $"{frontendUrl}/verify-email?token={Uri.EscapeDataString(verifyToken)}";
        await _email.SendVerificationAsync(req.Email, req.FirstName, verifyLink);

        return Ok(new { message = "Registration successful. Please check your email to verify your account." });
    }

    [HttpPost, Route("VerifyEmail")]
    public async Task<IActionResult> VerifyEmail([FromBody] VerifyEmailRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Token))
            return BadRequest(new { message = "Token is required." });

        var tokenHash = Convert.ToBase64String(
            SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(req.Token)));

        var user = _userManager.Users.FirstOrDefault(u => u.EmailVerificationToken == tokenHash);
        if (user == null)
            return BadRequest(new { message = "Invalid or already used verification token." });

        if (user.EmailVerificationExpiresUtc < DateTime.UtcNow)
            return BadRequest(new { message = "Verification token has expired. Please request a new one.", code = "EXPIRED" });

        user.IsEmailVerified = true;
        user.EmailVerificationToken = null;
        user.EmailVerificationExpiresUtc = null;
        await _userManager.UpdateAsync(user);

        return Ok(new { message = "Email verified successfully. You can now sign in." });
    }

    [HttpPost, Route("ResendVerification")]
    public async Task<IActionResult> ResendVerification([FromBody] ResendVerificationRequest req)
    {
        var user = await _userManager.FindByEmailAsync(req.Email);
        if (user != null && !user.IsEmailVerified)
        {
            var verifyToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48))
                .Replace("+", "-").Replace("/", "_").Replace("=", "");
            user.EmailVerificationToken = Convert.ToBase64String(
                SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(verifyToken)));
            user.EmailVerificationExpiresUtc = DateTime.UtcNow.AddHours(24);
            await _userManager.UpdateAsync(user);

            var frontendUrl = _config["FrontendUrl"] ?? "http://localhost:3001";
            var verifyLink = $"{frontendUrl}/verify-email?token={Uri.EscapeDataString(verifyToken)}";
            await _email.SendVerificationAsync(req.Email, user.FirstName, verifyLink);
        }
        return Ok(new { message = "If an unverified account exists, a new verification email has been sent." });
    }
}
