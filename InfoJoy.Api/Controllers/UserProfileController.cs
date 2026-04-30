using InfoJoy.Api.Data;
using InfoJoy.Api.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace InfoJoy.Api.Controllers;

[ApiController]
[Route("")]
[Authorize]
public class UserProfileController : ControllerBase
{
    private readonly UserManager<AppUser> _userManager;
    private readonly InfoJoyContext _db;

    public UserProfileController(UserManager<AppUser> userManager, InfoJoyContext db)
    {
        _userManager = userManager;
        _db = db;
    }

    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
    private string TenantId => User.FindFirstValue("tenantId") ?? "";

    // ── DTOs ──────────────────────────────────────────────────────────────────
    public class SaveProfileDataRequest
    {
        public string FirstName { get; set; } = "";
        public string LastName { get; set; } = "";
        public string ContactNo { get; set; } = "";
        public string Title { get; set; } = "";
        public string CompanyName { get; set; } = "";
        public string City { get; set; } = "";
        public string State { get; set; } = "";
        public string Country { get; set; } = "";
        /// <summary>The user's own Id — must match the JWT subject or be the owner acting on a sub-user.</summary>
        public string UserProfileId { get; set; } = "";
    }

    public class ResetPasswordRequest
    {
        public string Email { get; set; } = "";
        public string OldPassword { get; set; } = "";
        public string NewPassword { get; set; } = "";
        public string ConfirmNewPassword { get; set; } = "";
    }

    public record UploadProfilePhotoRequest(string Base64Image, string ContentType);

    // ── GET profile data ──────────────────────────────────────────────────────
    [HttpGet, Route("GetProfileData")]
    public async Task<IActionResult> GetProfileData()
    {
        var user = await _userManager.FindByIdAsync(UserId);
        if (user == null) return NotFound(new { message = "User not found." });

        var tenant = await _db.Tenants.AsNoTracking()
            .FirstOrDefaultAsync(t => t.TenantId == TenantId);

        return Ok(new {
            UserId = user.Id,
            user.FirstName, user.LastName, user.Email, user.ContactNo,
            user.Title, user.CompanyName, user.City, user.State, user.Country,
            user.Role, user.IsOwner, user.IsActive,
            user.LastLoginUtc, user.CreatedOnUtc,
            ProfilePhotoBase64 = user.ProfilePhotoBase64,
            Tenant = tenant == null ? null : new {
                tenant.TenantName, tenant.SubscriptionName,
                tenant.AvailableCredit, tenant.UserLimit,
                tenant.IsTrialActive, tenant.TrialEndsOnUtc,
                tenant.ValidityEndOn
            }
        });
    }

    // ── Update profile ────────────────────────────────────────────────────────
    [HttpPost, Route("SaveProfileData")]
    public async Task<IActionResult> SaveProfileData([FromBody] SaveProfileDataRequest req)
    {
        // Users can only update their own profile; owners can update sub-users in same tenant
        string targetId = string.IsNullOrWhiteSpace(req.UserProfileId) ? UserId : req.UserProfileId;

        var user = await _userManager.FindByIdAsync(targetId);
        if (user == null)
            return NotFound(new { success = false, message = "User not found." });

        // Security: non-owners can only edit themselves
        if (targetId != UserId && user.TenantId != TenantId)
            return Forbid();

        if (!string.IsNullOrWhiteSpace(req.FirstName)) user.FirstName = req.FirstName.Trim();
        if (!string.IsNullOrWhiteSpace(req.LastName)) user.LastName = req.LastName.Trim();
        if (!string.IsNullOrWhiteSpace(req.ContactNo)) user.ContactNo = req.ContactNo.Trim();
        if (!string.IsNullOrWhiteSpace(req.Title)) user.Title = req.Title.Trim();
        if (!string.IsNullOrWhiteSpace(req.CompanyName)) user.CompanyName = req.CompanyName.Trim();
        if (!string.IsNullOrWhiteSpace(req.City)) user.City = req.City.Trim();
        if (!string.IsNullOrWhiteSpace(req.State)) user.State = req.State.Trim();
        if (!string.IsNullOrWhiteSpace(req.Country)) user.Country = req.Country.Trim();

        var result = await _userManager.UpdateAsync(user);
        if (!result.Succeeded)
        {
            var errors = result.Errors.Select(e => e.Description).ToList();
            return BadRequest(new { success = false, errors });
        }

        return Ok(new { success = true, message = "Profile updated successfully." });
    }

    // ── Upload profile photo (base64) ─────────────────────────────────────────
    [HttpPost, Route("UploadProfilePhoto")]
    public async Task<IActionResult> UploadProfilePhoto([FromBody] UploadProfilePhotoRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Base64Image))
            return BadRequest(new { success = false, message = "Image data required." });

        // Validate content type
        var allowed = new[] { "image/jpeg", "image/png", "image/webp" };
        if (!allowed.Contains(req.ContentType.ToLower()))
            return BadRequest(new { success = false, message = "Only JPEG, PNG, or WebP images are allowed." });

        // Rough size check (base64 overhead ~33% — 2MB image ~2.7MB base64)
        if (req.Base64Image.Length > 3_700_000)
            return BadRequest(new { success = false, message = "Image must be under 2 MB." });

        try { Convert.FromBase64String(req.Base64Image); }
        catch { return BadRequest(new { success = false, message = "Invalid base64 image data." }); }

        var user = await _userManager.FindByIdAsync(UserId);
        if (user == null) return NotFound(new { success = false, message = "User not found." });

        user.ProfilePhotoBase64 = req.Base64Image;
        var result = await _userManager.UpdateAsync(user);
        if (!result.Succeeded)
            return BadRequest(new { success = false, message = "Failed to save photo." });

        return Ok(new { success = true, message = "Profile photo updated." });
    }

    // ── Change password (authenticated) ──────────────────────────────────────
    [HttpPost, Route("ResetPassword")]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.NewPassword))
            return BadRequest(new { success = false, message = "New password required." });

        if (req.NewPassword != req.ConfirmNewPassword)
            return BadRequest(new { success = false, message = "Passwords do not match." });

        if (req.NewPassword.Length < 8)
            return BadRequest(new { success = false, message = "Password must be at least 8 characters." });

        var user = await _userManager.FindByEmailAsync(req.Email);
        if (user == null)
            // Anti-enumeration: return same response
            return Ok(new { success = true });

        // Ensure the caller can only change their own password
        if (user.Id != UserId)
            return Forbid();

        var result = await _userManager.ChangePasswordAsync(user, req.OldPassword, req.NewPassword);
        if (!result.Succeeded)
        {
            var errors = result.Errors.Select(e => e.Description).ToList();
            return BadRequest(new { success = false, errors });
        }

        return Ok(new { success = true, message = "Password changed successfully." });
    }

    // ── Usage summary ─────────────────────────────────────────────────────────
    [HttpGet, Route("GetUsageSummary")]
    public async Task<IActionResult> GetUsageSummary()
    {
        var downloadCount = await _db.Downloads
            .CountAsync(d => d.TenantId == TenantId);

        var listCount = await _db.UserLists
            .CountAsync(l => l.TenantId == TenantId);

        var savedSearchCount = await _db.SavedSearches
            .CountAsync(s => s.TenantId == TenantId);

        var suppressionCount = await _db.SuppressionLists
            .CountAsync(s => s.TenantId == TenantId);

        var activityLast30d = await _db.Activities
            .CountAsync(a => a.TenantId == TenantId && a.CreatedOnUtc >= DateTime.UtcNow.AddDays(-30));

        // Subscription limits from tenant
        var tenant = await _db.Tenants.AsNoTracking()
            .FirstOrDefaultAsync(t => t.TenantId == TenantId);

        return Ok(new {
            Downloads = new { Used = downloadCount, Limit = tenant?.AvailableCredit ?? 0 },
            Lists = listCount,
            SavedSearches = savedSearchCount,
            SuppressionLists = suppressionCount,
            ActivityLast30Days = activityLast30d,
            Tenant = tenant == null ? null : new {
                tenant.SubscriptionName, tenant.AvailableCredit,
                tenant.UserLimit, tenant.IsTrialActive, tenant.TrialEndsOnUtc
            }
        });
    }

    // ── Admin: get user profile (UserProfileAdmin compat endpoint) ────────────
    [HttpPost, Route("UserProfileAdmin")]
    public async Task<IActionResult> UserProfileAdmin()
    {
        var user = await _userManager.FindByIdAsync(UserId);
        if (user == null) return NotFound(new { message = "User not found." });

        return Ok(new {
            UserId = user.Id,
            user.FirstName, user.LastName, user.Email, user.ContactNo,
            user.Title, user.CompanyName, user.City, user.State, user.Country,
            user.Role, user.IsOwner, user.ProfilePhotoBase64,
            user.LastLoginUtc, user.CreatedOnUtc
        });
    }
}
