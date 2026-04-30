using InfoJoy.Api.Entities;
using InfoJoy.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using System.Security.Cryptography;
using InfoJoy.Api.Data;

namespace InfoJoy.Api.Controllers;

[ApiController]
[Route("")]
[Authorize]
public class SubUserController : ControllerBase
{
    private readonly UserManager<AppUser> _userManager;
    private readonly RoleManager<IdentityRole> _roleMgr;
    private readonly IEmailService _email;
    private readonly IConfiguration _config;

    public SubUserController(UserManager<AppUser> userManager, RoleManager<IdentityRole> roleMgr,
        IEmailService email, IConfiguration config)
    {
        _userManager = userManager;
        _roleMgr = roleMgr;
        _email = email;
        _config = config;
    }

    private string TenantId => User.FindFirstValue("tenantId") ?? "";
    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
    private async Task<bool> IsOwnerAsync()
    {
        if (User.FindFirstValue("isOwner") == "true") return true;
        var user = await _userManager.FindByIdAsync(UserId);
        return user?.IsOwner == true;
    }

    public record InviteSubUserRequest(string Email, string Role, string? FirstName, string? LastName);
    public record UpdateSubUserRequest(string UserId, string? Role, bool? IsActive);

    [HttpGet, Route("GetSubUsers")]
    public IActionResult GetSubUsers()
    {
        var users = _userManager.Users
            .Where(u => u.TenantId == TenantId && u.Id != UserId)
            .AsNoTracking()
            .Select(u => new {
                u.Id, u.FirstName, u.LastName, u.Email, u.Role, u.IsActive,
                u.IsOwner, u.LastLoginUtc, u.Title
            })
            .ToList();
        return Ok(new { Users = users, Count = users.Count });
    }

    [HttpPost, Route("InviteSubUser")]
    public async Task<IActionResult> InviteSubUser([FromBody] InviteSubUserRequest req)
    {
        if (!await IsOwnerAsync()) return Forbid();

        var existing = await _userManager.FindByEmailAsync(req.Email);
        if (existing != null)
            return Conflict(new { message = "A user with this email already exists." });

        var tempPassword = $"InfoJoy@{RandomNumberGenerator.GetInt32(10000, 99999)}!";
        var inviteToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48))
            .Replace("+", "-").Replace("/", "_").Replace("=", "");

        var inviter = await _userManager.FindByIdAsync(UserId);
        var user = new AppUser
        {
            UserName = req.Email,
            Email = req.Email,
            FirstName = req.FirstName ?? "",
            LastName = req.LastName ?? "",
            TenantId = TenantId,
            Role = req.Role,
            IsOwner = false,
            IsActive = false,
            CompanyName = inviter?.CompanyName ?? "",
            Country = inviter?.Country ?? "",
            EmailVerificationToken = Convert.ToBase64String(
                System.Security.Cryptography.SHA256.HashData(
                    System.Text.Encoding.UTF8.GetBytes(inviteToken))),
            EmailVerificationExpiresUtc = DateTime.UtcNow.AddHours(48),
            IsEmailVerified = false
        };

        var result = await _userManager.CreateAsync(user, tempPassword);
        if (!result.Succeeded)
            return BadRequest(new { message = string.Join("; ", result.Errors.Select(e => e.Description)) });

        if (!await _roleMgr.RoleExistsAsync(req.Role))
            await _roleMgr.CreateAsync(new IdentityRole(req.Role));
        await _userManager.AddToRoleAsync(user, req.Role);

        var frontendUrl = _config["FrontendUrl"] ?? "http://localhost:3001";
        var inviteLink = $"{frontendUrl}/verify-email?token={Uri.EscapeDataString(inviteToken)}&invite=1";
        await _email.SendInviteAsync(req.Email, inviter?.FirstName ?? "Your admin",
            inviter?.CompanyName ?? "InfoJoy", inviteLink);

        return Ok(new { message = $"Invitation sent to {req.Email}." });
    }

    [HttpPut, Route("UpdateSubUser")]
    public async Task<IActionResult> UpdateSubUser([FromBody] UpdateSubUserRequest req)
    {
        if (!await IsOwnerAsync()) return Forbid();

        var user = await _userManager.FindByIdAsync(req.UserId);
        if (user == null || user.TenantId != TenantId)
            return NotFound(new { message = "User not found." });

        if (req.IsActive.HasValue) user.IsActive = req.IsActive.Value;
        if (!string.IsNullOrEmpty(req.Role)) user.Role = req.Role;

        await _userManager.UpdateAsync(user);
        return Ok(new { message = "User updated." });
    }

    [HttpDelete, Route("RemoveSubUser")]
    public async Task<IActionResult> RemoveSubUser([FromQuery] string userId)
    {
        if (!await IsOwnerAsync()) return Forbid();

        var user = await _userManager.FindByIdAsync(userId);
        if (user == null || user.TenantId != TenantId || user.IsOwner)
            return NotFound(new { message = "User not found or cannot be removed." });

        user.IsActive = false;
        await _userManager.UpdateAsync(user);
        return Ok(new { message = "User deactivated." });
    }

    [HttpPost, Route("ResendInvite")]
    public async Task<IActionResult> ResendInvite([FromBody] ResendInviteRequest req)
    {
        if (!await IsOwnerAsync()) return Forbid();
        var user = await _userManager.FindByIdAsync(req.UserId);
        if (user == null || user.TenantId != TenantId)
            return NotFound();

        if (user.IsActive)
            return BadRequest(new { message = "User has already accepted the invitation." });

        var inviteToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48))
            .Replace("+", "-").Replace("/", "_").Replace("=", "");
        user.EmailVerificationToken = Convert.ToBase64String(
            SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(inviteToken)));
        user.EmailVerificationExpiresUtc = DateTime.UtcNow.AddHours(48);
        await _userManager.UpdateAsync(user);

        var inviter = await _userManager.FindByIdAsync(UserId);
        var frontendUrl = _config["FrontendUrl"] ?? "http://localhost:3001";
        var inviteLink = $"{frontendUrl}/verify-email?token={Uri.EscapeDataString(inviteToken)}&invite=1";
        await _email.SendInviteAsync(user.Email!, inviter?.FirstName ?? "Admin",
            inviter?.CompanyName ?? "InfoJoy", inviteLink);

        return Ok(new { message = "Invite resent." });
    }

    public record ResendInviteRequest(string UserId);
}
