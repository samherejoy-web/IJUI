using InfoJoy.Api.Data;
using InfoJoy.Api.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;

namespace InfoJoy.Api.Controllers;

[ApiController]
[Route("")]
public class AuthController : ControllerBase
{
    private readonly UserManager<AppUser> _userManager;
    private readonly IConfiguration _config;
    private readonly InfoJoyContext _db;

    public AuthController(UserManager<AppUser> userManager, IConfiguration config, InfoJoyContext db)
    {
        _userManager = userManager;
        _config = config;
        _db = db;
    }

    public record IsEmailRegisteredRequest(string Email);
    public record GetUserContextRequest(string Email, string Password, bool RememberMe);

    [HttpPost, Route("IsEmailRegistered")]
    public async Task<IActionResult> IsEmailRegistered([FromBody] IsEmailRegisteredRequest req)
    {
        var user = await _userManager.FindByEmailAsync(req.Email);
        // Always return 200 — the client checks the 'exists' flag, never treat missing email as an HTTP error
        return Ok(new { exists = user != null });
    }

    [HttpPost, Route("GetUserContext")]
    public async Task<IActionResult> GetUserContext([FromBody] GetUserContextRequest req)
    {
        var user = await _userManager.FindByEmailAsync(req.Email);
        if (user == null)
            return Unauthorized(new { message = "Invalid email or password." });

        // Check lockout
        if (user.LockedUntilUtc.HasValue && user.LockedUntilUtc > DateTime.UtcNow)
            return Unauthorized(new { message = $"Account locked until {user.LockedUntilUtc:HH:mm} UTC." });

        var passwordValid = await _userManager.CheckPasswordAsync(user, req.Password);
        if (!passwordValid)
        {
            user.FailedLoginCount++;
            if (user.FailedLoginCount >= 5)
                user.LockedUntilUtc = DateTime.UtcNow.AddMinutes(15);
            await _userManager.UpdateAsync(user);
            return Unauthorized(new { message = "Invalid email or password." });
        }

        if (!user.IsActive)
            return Unauthorized(new { message = "Account is deactivated. Please contact support." });

        var token = GenerateJwt(user);

        // Issue refresh token cookie
        var refreshToken = GenerateRefreshToken();
        user.RefreshTokenHash = HashToken(refreshToken);
        user.RefreshTokenFamily = Guid.NewGuid().ToString();
        user.RefreshTokenExpiresUtc = DateTime.UtcNow.AddDays(
            int.Parse(_config["Jwt:RefreshTokenDays"] ?? "7"));
        user.LastLoginUtc = DateTime.UtcNow;
        user.FailedLoginCount = 0;
        await _userManager.UpdateAsync(user);
        SetRefreshCookie(Response, refreshToken);

        return Ok(new
        {
            Token = token,
            UserId = user.Id,
            Role = user.Role,
            FirstName = user.FirstName,
            LastName = user.LastName,
            Email = user.Email ?? "",
            TenantId = user.TenantId
        });
    }

    private string GenerateJwt(AppUser user)
    {
        var accessMinutes = int.Parse(_config["Jwt:AccessTokenMinutes"] ?? "15");
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_config["Jwt:Key"] ?? throw new InvalidOperationException("Jwt:Key not configured")));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id),
            new Claim(JwtRegisteredClaimNames.Email, user.Email ?? ""),
            new Claim(ClaimTypes.NameIdentifier, user.Id),
            new Claim(ClaimTypes.Email, user.Email ?? ""),
            new Claim("role", user.Role),
            new Claim(ClaimTypes.Role, user.Role),
            new Claim("firstName", user.FirstName),
            new Claim("lastName", user.LastName),
            new Claim("tenantId", user.TenantId),
        };

        var token = new JwtSecurityToken(
            issuer: _config["Jwt:Issuer"],
            audience: _config["Jwt:Audience"],
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(accessMinutes),
            signingCredentials: creds
        );

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    // ── Token helper ────────────────────────────────────────────────────────────
    private static string GenerateRefreshToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));

    private static string HashToken(string token) =>
        Convert.ToBase64String(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token)));

    private void SetRefreshCookie(HttpResponse response, string token)
    {
        response.Cookies.Append("ij_refresh", token, new CookieOptions
        {
            HttpOnly = true,
            Secure = false, // set true in production behind HTTPS
            SameSite = SameSiteMode.Strict,
            Expires = DateTimeOffset.UtcNow.AddDays(7),
            Path = "/"
        });
    }

    // ── RefreshToken ─────────────────────────────────────────────────────────────
    [HttpPost, Route("RefreshToken")]
    public async Task<IActionResult> RefreshToken()
    {
        var refreshToken = Request.Cookies["ij_refresh"];
        if (string.IsNullOrEmpty(refreshToken))
            return Unauthorized(new { message = "No refresh token." });

        var tokenHash = HashToken(refreshToken);
        var user = await _userManager.Users
            .FirstOrDefaultAsync(u => u.RefreshTokenHash == tokenHash, HttpContext.RequestAborted);

        if (user == null)
            return Unauthorized(new { message = "Invalid refresh token." });

        if (user.RefreshTokenExpiresUtc < DateTime.UtcNow)
        {
            user.RefreshTokenHash = null;
            user.RefreshTokenFamily = null;
            await _userManager.UpdateAsync(user);
            Response.Cookies.Delete("ij_refresh");
            return Unauthorized(new { message = "Refresh token expired. Please log in again." });
        }

        // Rotate refresh token
        var newRefresh = GenerateRefreshToken();
        user.RefreshTokenHash = HashToken(newRefresh);
        user.RefreshTokenFamily ??= Guid.NewGuid().ToString();
        user.RefreshTokenExpiresUtc = DateTime.UtcNow.AddDays(
            int.Parse(_config["Jwt:RefreshTokenDays"] ?? "7"));
        await _userManager.UpdateAsync(user);

        SetRefreshCookie(Response, newRefresh);

        var accessToken = GenerateJwt(user);
        return Ok(new { Token = accessToken });
    }

    // ── Logout ───────────────────────────────────────────────────────────────────
    [HttpPost, Route("Logout"), Authorize]
    public async Task<IActionResult> Logout()
    {
        var userId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        if (userId != null)
        {
            var user = await _userManager.FindByIdAsync(userId);
            if (user != null)
            {
                user.RefreshTokenHash = null;
                user.RefreshTokenFamily = null;
                user.RefreshTokenExpiresUtc = null;
                await _userManager.UpdateAsync(user);
            }
        }
        Response.Cookies.Delete("ij_refresh");
        return Ok(new { message = "Logged out." });
    }
}
