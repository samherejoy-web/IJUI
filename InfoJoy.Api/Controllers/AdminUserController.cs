using InfoJoy.Api.Data;
using InfoJoy.Api.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Text.RegularExpressions;

namespace InfoJoy.Api.Controllers;

[ApiController]
[Route("")]
[Authorize(Roles = "SuperAdmin")]
public class AdminUserController : ControllerBase
{
    private readonly InfoJoyContext _db;
    private readonly UserManager<AppUser> _userManager;
    private readonly IConfiguration _config;

    public AdminUserController(InfoJoyContext db, UserManager<AppUser> userManager, IConfiguration config)
    {
        _db = db;
        _userManager = userManager;
        _config = config;
    }

    // ── Request records ───────────────────────────────────────────────────────

    public record CreateAdminUserRequest(
        string Email,
        string FirstName,
        string LastName,
        string Password,
        string Role,
        string TenantId,
        bool IsOwner);

    public record UpdateUserRequest(
        string UserId,
        string? FirstName,
        string? LastName,
        string? Role,
        string? TenantId,
        bool? IsActive,
        bool? IsOwner);

    public record ResetUserPasswordRequest(string UserId, string NewPassword);

    // ── GET GetAllUsers ────────────────────────────────────────────────────────

    [HttpGet, Route("GetAllUsers")]
    public async Task<IActionResult> GetAllUsers(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        [FromQuery] string? search = null,
        [FromQuery] string? tenantId = null,
        [FromQuery] string? role = null,
        [FromQuery] bool? isActive = null)
    {
        pageSize = Math.Clamp(pageSize, 1, 100);
        page = Math.Max(1, page);

        var query = _userManager.Users.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
            query = query.Where(u =>
                u.Email!.Contains(search) ||
                u.FirstName.Contains(search) ||
                u.LastName.Contains(search));

        if (!string.IsNullOrWhiteSpace(tenantId))
            query = query.Where(u => u.TenantId == tenantId);

        if (!string.IsNullOrWhiteSpace(role))
            query = query.Where(u => u.Role == role);

        if (isActive.HasValue)
            query = query.Where(u => u.IsActive == isActive.Value);

        var total = await query.CountAsync();

        var users = await query
            .OrderByDescending(u => u.CreatedOnUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(u => new
            {
                UserId = u.Id,
                u.Email,
                u.FirstName,
                u.LastName,
                u.Role,
                u.TenantId,
                u.IsActive,
                u.IsOwner,
                u.CreatedOnUtc,
                u.LastLoginUtc,
                u.FailedLoginCount
            })
            .ToListAsync();

        return Ok(new { Users = users, Total = total, Page = page, PageSize = pageSize });
    }

    // ── GET GetUserById ────────────────────────────────────────────────────────

    [HttpGet, Route("GetUserById/{userId}")]
    public async Task<IActionResult> GetUserById(string userId)
    {
        var user = await _userManager.FindByIdAsync(userId);
        if (user == null)
            return NotFound(new { message = "User not found." });

        var tenant = await _db.Tenants.AsNoTracking()
            .FirstOrDefaultAsync(t => t.TenantId == user.TenantId);

        return Ok(new
        {
            UserId = user.Id,
            user.Email,
            user.FirstName,
            user.LastName,
            user.Title,
            user.CompanyName,
            user.City,
            user.State,
            user.Country,
            user.ContactNo,
            user.Role,
            user.TenantId,
            TenantName = tenant?.TenantName,
            user.IsActive,
            user.IsOwner,
            user.IsEmailVerified,
            user.CreatedOnUtc,
            user.LastLoginUtc,
            user.FailedLoginCount,
            user.LockedUntilUtc,
            user.TwoFactorEnabled
        });
    }

    // ── POST CreateAdminUser ───────────────────────────────────────────────────

    [HttpPost, Route("CreateAdminUser")]
    public async Task<IActionResult> CreateAdminUser([FromBody] CreateAdminUserRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Email))
            return BadRequest(new { message = "Email is required." });

        if (!IsValidEmail(req.Email))
            return BadRequest(new { message = "Email format is invalid." });

        var passwordError = ValidatePasswordStrength(req.Password);
        if (passwordError != null)
            return BadRequest(new { message = passwordError });

        if (string.IsNullOrWhiteSpace(req.Role))
            return BadRequest(new { message = "Role is required." });

        // Check email uniqueness
        var existing = await _userManager.FindByEmailAsync(req.Email);
        if (existing != null)
            return Conflict(new { message = $"A user with email '{req.Email}' already exists." });

        // Validate tenant exists
        if (!string.IsNullOrWhiteSpace(req.TenantId))
        {
            var tenant = await _db.Tenants.AnyAsync(t => t.TenantId == req.TenantId);
            if (!tenant)
                return NotFound(new { message = $"Tenant '{req.TenantId}' not found." });
        }

        var user = new AppUser
        {
            UserName = req.Email.Trim().ToLower(),
            Email = req.Email.Trim().ToLower(),
            FirstName = req.FirstName.Trim(),
            LastName = req.LastName.Trim(),
            TenantId = req.TenantId,
            Role = req.Role,
            IsOwner = req.IsOwner,
            IsActive = true,
            IsEmailVerified = true,
            EmailConfirmed = true,
            CreatedOnUtc = DateTime.UtcNow
        };

        var result = await _userManager.CreateAsync(user, req.Password);
        if (!result.Succeeded)
            return BadRequest(new { message = "User creation failed.", errors = result.Errors.Select(e => e.Description) });

        await _userManager.AddToRoleAsync(user, req.Role);

        return Ok(new { message = "User created.", UserId = user.Id, user.Email, user.Role, user.TenantId });
    }

    // ── PUT UpdateUser ─────────────────────────────────────────────────────────

    [HttpPut, Route("UpdateUser")]
    public async Task<IActionResult> UpdateUser([FromBody] UpdateUserRequest req)
    {
        var user = await _userManager.FindByIdAsync(req.UserId);
        if (user == null)
            return NotFound(new { message = "User not found." });

        // Guard: cannot demote last SuperAdmin
        if (!string.IsNullOrWhiteSpace(req.Role) && req.Role != "SuperAdmin" && user.Role == "SuperAdmin")
        {
            var superAdminCount = await _userManager.GetUsersInRoleAsync("SuperAdmin");
            if (superAdminCount.Count <= 1)
                return Conflict(new { message = "Cannot demote the last SuperAdmin. Promote another user first." });
        }

        if (req.IsActive.HasValue && !req.IsActive.Value && user.Role == "SuperAdmin")
        {
            var superAdminCount = await _userManager.GetUsersInRoleAsync("SuperAdmin");
            if (superAdminCount.Count <= 1)
                return Conflict(new { message = "Cannot deactivate the last SuperAdmin." });
        }

        if (!string.IsNullOrWhiteSpace(req.FirstName)) user.FirstName = req.FirstName.Trim();
        if (!string.IsNullOrWhiteSpace(req.LastName)) user.LastName = req.LastName.Trim();
        if (!string.IsNullOrWhiteSpace(req.TenantId)) user.TenantId = req.TenantId;
        if (req.IsActive.HasValue) user.IsActive = req.IsActive.Value;
        if (req.IsOwner.HasValue) user.IsOwner = req.IsOwner.Value;

        if (!string.IsNullOrWhiteSpace(req.Role) && req.Role != user.Role)
        {
            await _userManager.RemoveFromRoleAsync(user, user.Role);
            user.Role = req.Role;
            await _userManager.AddToRoleAsync(user, req.Role);
        }

        var result = await _userManager.UpdateAsync(user);
        if (!result.Succeeded)
            return BadRequest(new { message = "Update failed.", errors = result.Errors.Select(e => e.Description) });

        return Ok(new { message = "User updated.", user.Id, user.Email });
    }

    // ── DELETE DeactivateUser ──────────────────────────────────────────────────

    [HttpDelete, Route("DeactivateUser/{userId}")]
    public async Task<IActionResult> DeactivateUser(string userId)
    {
        var user = await _userManager.FindByIdAsync(userId);
        if (user == null)
            return NotFound(new { message = "User not found." });

        if (user.Role == "SuperAdmin")
        {
            var superAdminCount = await _userManager.GetUsersInRoleAsync("SuperAdmin");
            if (superAdminCount.Count <= 1)
                return Conflict(new { message = "Cannot deactivate the last SuperAdmin." });
        }

        user.IsActive = false;
        await _userManager.UpdateAsync(user);
        return Ok(new { message = "User deactivated.", user.Id, user.Email });
    }

    // ── POST ReactivateUser ────────────────────────────────────────────────────

    [HttpPost, Route("ReactivateUser/{userId}")]
    public async Task<IActionResult> ReactivateUser(string userId)
    {
        var user = await _userManager.FindByIdAsync(userId);
        if (user == null)
            return NotFound(new { message = "User not found." });

        user.IsActive = true;
        user.FailedLoginCount = 0;
        user.LockedUntilUtc = null;
        await _userManager.UpdateAsync(user);

        return Ok(new { message = "User reactivated.", user.Id, user.Email });
    }

    // ── POST ResetUserPassword ─────────────────────────────────────────────────

    [HttpPost, Route("ResetUserPassword")]
    public async Task<IActionResult> ResetUserPassword([FromBody] ResetUserPasswordRequest req)
    {
        var user = await _userManager.FindByIdAsync(req.UserId);
        if (user == null)
            return NotFound(new { message = "User not found." });

        var passwordError = ValidatePasswordStrength(req.NewPassword);
        if (passwordError != null)
            return BadRequest(new { message = passwordError });

        var token = await _userManager.GeneratePasswordResetTokenAsync(user);
        var result = await _userManager.ResetPasswordAsync(user, token, req.NewPassword);

        if (!result.Succeeded)
            return BadRequest(new { message = "Password reset failed.", errors = result.Errors.Select(e => e.Description) });

        return Ok(new { message = "Password reset successfully.", user.Id, user.Email });
    }

    // ── POST ImpersonateUser ───────────────────────────────────────────────────

    [HttpPost, Route("ImpersonateUser/{userId}")]
    public async Task<IActionResult> ImpersonateUser(string userId)
    {
        var adminId = User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue(JwtRegisteredClaimNames.Sub);

        var targetUser = await _userManager.FindByIdAsync(userId);
        if (targetUser == null)
            return NotFound(new { message = "User not found." });

        if (!targetUser.IsActive)
            return BadRequest(new { message = "Cannot impersonate a deactivated user." });

        var jwtKey = _config["Jwt:Key"] ?? throw new InvalidOperationException("Jwt:Key not configured");
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, targetUser.Id),
            new Claim(JwtRegisteredClaimNames.Email, targetUser.Email ?? ""),
            new Claim(ClaimTypes.NameIdentifier, targetUser.Id),
            new Claim(ClaimTypes.Email, targetUser.Email ?? ""),
            new Claim("role", targetUser.Role),
            new Claim(ClaimTypes.Role, targetUser.Role),
            new Claim("firstName", targetUser.FirstName),
            new Claim("lastName", targetUser.LastName),
            new Claim("tenantId", targetUser.TenantId),
            new Claim("impersonated_by", adminId ?? "unknown"),
        };

        var token = new JwtSecurityToken(
            issuer: _config["Jwt:Issuer"],
            audience: _config["Jwt:Audience"],
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(15),
            signingCredentials: creds
        );

        var tokenString = new JwtSecurityTokenHandler().WriteToken(token);

        return Ok(new
        {
            message = $"Impersonation token issued for {targetUser.Email} (15 minutes).",
            Token = tokenString,
            ImpersonatedUserId = targetUser.Id,
            ImpersonatedEmail = targetUser.Email,
            ImpersonatedBy = adminId,
            ExpiresUtc = DateTime.UtcNow.AddMinutes(15)
        });
    }

    // ── Helpers ────────────────────────────────────────────────────────────────

    private static bool IsValidEmail(string email) =>
        Regex.IsMatch(email, @"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.IgnoreCase);

    private static string? ValidatePasswordStrength(string password)
    {
        if (string.IsNullOrWhiteSpace(password) || password.Length < 8)
            return "Password must be at least 8 characters.";
        if (!password.Any(char.IsUpper))
            return "Password must contain at least one uppercase letter.";
        if (!password.Any(char.IsLower))
            return "Password must contain at least one lowercase letter.";
        if (!password.Any(char.IsDigit))
            return "Password must contain at least one digit.";
        if (!password.Any(c => !char.IsLetterOrDigit(c)))
            return "Password must contain at least one special character.";
        return null;
    }
}
