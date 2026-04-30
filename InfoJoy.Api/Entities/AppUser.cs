using Microsoft.AspNetCore.Identity;

namespace InfoJoy.Api.Entities;

public class AppUser : IdentityUser
{
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string ContactNo { get; set; } = "";
    public string Title { get; set; } = "";
    public string CompanyName { get; set; } = "";
    public string City { get; set; } = "";
    public string State { get; set; } = "";
    public string Country { get; set; } = "";
    public string TenantId { get; set; } = "";
    public string Role { get; set; } = "TenantRole";
    public bool IsOwner { get; set; } = true;
    public bool IsActive { get; set; } = true;
    public DateTime CreatedOnUtc { get; set; } = DateTime.UtcNow;

    // Security tracking
    public int FailedLoginCount { get; set; } = 0;
    public DateTime? LockedUntilUtc { get; set; }
    public DateTime? LastLoginUtc { get; set; }

    // Refresh token (family-based rotation)
    public string? RefreshTokenHash { get; set; }
    public string? RefreshTokenFamily { get; set; }
    public DateTime? RefreshTokenExpiresUtc { get; set; }

    // 2FA
    public string? TwoFactorSecret { get; set; }
    public string? RecoveryCodesJson { get; set; }

    // Email verification
    public string? EmailVerificationToken { get; set; }
    public DateTime? EmailVerificationExpiresUtc { get; set; }
    public bool IsEmailVerified { get; set; } = false;

    // Password reset
    public string? PasswordResetTokenHash { get; set; }
    public DateTime? PasswordResetExpiresUtc { get; set; }

    // Profile photo stored as base64 (max ~2MB)
    [System.ComponentModel.DataAnnotations.MaxLength(3_800_000)]
    public string? ProfilePhotoBase64 { get; set; }

    // Sub-user invite
    public string? InviteToken { get; set; }
    public DateTime? InviteTokenExpiresUtc { get; set; }
}
