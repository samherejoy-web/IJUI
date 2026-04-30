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
public class AdminClientController : ControllerBase
{
    private readonly InfoJoyContext _db;
    private readonly UserManager<AppUser> _userManager;

    public AdminClientController(InfoJoyContext db, UserManager<AppUser> userManager)
    {
        _db = db;
        _userManager = userManager;
    }

    private bool IsSuperAdmin => User.FindFirstValue("role") == "SuperAdmin" ||
        User.IsInRole("SuperAdmin");

    public record CreateTenantRequest(string TenantName, string OwnerEmail, string OwnerFirstName, string OwnerLastName, Guid? PlanId);
    public record UpdateTenantRequest(string TenantId, string? TenantName, bool? IsActive, Guid? PlanId, int? UserLimit, int? AvailableCredit);
    public record AssignPlanRequest(string TenantId, Guid PlanId);

    [HttpGet, Route("GetClients")]
    public async Task<IActionResult> GetClients(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? search = null,
        [FromQuery] string? status = null)
    {
        if (!IsSuperAdmin) return Forbid();

        pageSize = Math.Clamp(pageSize, 1, 100);
        page = Math.Max(1, page);

        var query = _db.Tenants.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
            query = query.Where(t => t.TenantName.Contains(search));

        if (status == "active")
            query = query.Where(t => t.IsActive);
        else if (status == "inactive")
            query = query.Where(t => !t.IsActive);

        var total = await query.CountAsync();
        var tenants = await query
            .OrderByDescending(t => t.CreatedOnUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        // Enrich with user count
        var tenantIds = tenants.Select(t => t.TenantId).ToList();
        var userCounts = await _userManager.Users.AsNoTracking()
            .Where(u => tenantIds.Contains(u.TenantId))
            .GroupBy(u => u.TenantId)
            .Select(g => new { TenantId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.TenantId, x => x.Count);

        var result = tenants.Select(t => new {
            t.TenantId, t.TenantName, t.SubscriptionName, t.SubscriptionStatus,
            t.IsActive, t.AvailableCredit, t.UserLimit,
            t.ValidityStartFrom, t.ValidityEndOn, t.CreatedOnUtc,
            t.IsTrialActive, t.TrialEndsOnUtc, t.PlanId,
            UserCount = userCounts.GetValueOrDefault(t.TenantId, 0)
        });

        return Ok(new { Clients = result, Total = total, Page = page, PageSize = pageSize });
    }

    [HttpGet, Route("GetClientProfile/{tenantId}")]
    public async Task<IActionResult> GetClientProfile(string tenantId)
    {
        if (!IsSuperAdmin) return Forbid();

        var tenant = await _db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.TenantId == tenantId);
        if (tenant == null) return NotFound(new { message = "Tenant not found." });

        var users = await _userManager.Users.AsNoTracking()
            .Where(u => u.TenantId == tenantId)
            .Select(u => new { u.Id, u.FirstName, u.LastName, u.Email, u.Role, u.IsActive, u.IsOwner, u.LastLoginUtc })
            .ToListAsync();

        var payments = await _db.PaymentHistories.AsNoTracking()
            .Where(p => p.TenantId == tenantId)
            .OrderByDescending(p => p.CreatedOnUtc)
            .Take(10)
            .ToListAsync();

        var subscription = await _db.TenantSubscriptions.AsNoTracking()
            .Include(s => s.Plan)
            .FirstOrDefaultAsync(s => s.TenantId == tenantId);

        var downloadCount = await _db.Downloads.CountAsync(d => d.TenantId == tenantId);

        return Ok(new {
            Tenant = tenant,
            Users = users,
            Payments = payments,
            Subscription = subscription,
            Stats = new { DownloadCount = downloadCount, UserCount = users.Count }
        });
    }

    [HttpPost, Route("CreateTenant")]
    public async Task<IActionResult> CreateTenant([FromBody] CreateTenantRequest req)
    {
        if (!IsSuperAdmin) return Forbid();
        if (string.IsNullOrWhiteSpace(req.TenantName)) return BadRequest(new { message = "Tenant name required." });

        var tenantId = $"tenant-{Guid.NewGuid():N}";
        var tenant = new Tenant
        {
            TenantId = tenantId,
            TenantName = req.TenantName,
            IsActive = true,
            CreatedOnUtc = DateTime.UtcNow,
            PlanId = req.PlanId
        };
        _db.Tenants.Add(tenant);
        await _db.SaveChangesAsync();

        return Ok(new { tenant.TenantId, tenant.TenantName });
    }

    [HttpPut, Route("UpdateTenant")]
    public async Task<IActionResult> UpdateTenant([FromBody] UpdateTenantRequest req)
    {
        if (!IsSuperAdmin) return Forbid();

        var tenant = await _db.Tenants.FindAsync(req.TenantId);
        if (tenant == null) return NotFound(new { message = "Tenant not found." });

        if (!string.IsNullOrWhiteSpace(req.TenantName)) tenant.TenantName = req.TenantName;
        if (req.IsActive.HasValue) tenant.IsActive = req.IsActive.Value;
        if (req.PlanId.HasValue) tenant.PlanId = req.PlanId;
        if (req.UserLimit.HasValue) tenant.UserLimit = req.UserLimit.Value;
        if (req.AvailableCredit.HasValue) tenant.AvailableCredit = req.AvailableCredit.Value;

        await _db.SaveChangesAsync();
        return Ok(new { message = "Tenant updated.", tenant.TenantId });
    }

    [HttpDelete, Route("DeleteTenant")]
    public async Task<IActionResult> DeleteTenant([FromQuery] string tenantId)
    {
        if (!IsSuperAdmin) return Forbid();

        var tenant = await _db.Tenants.FindAsync(tenantId);
        if (tenant == null) return NotFound(new { message = "Tenant not found." });

        tenant.IsActive = false; // soft delete
        await _db.SaveChangesAsync();
        return Ok(new { message = "Tenant deactivated." });
    }

    [HttpPost, Route("AssignPlan")]
    public async Task<IActionResult> AssignPlan([FromBody] AssignPlanRequest req)
    {
        if (!IsSuperAdmin) return Forbid();

        var tenant = await _db.Tenants.FindAsync(req.TenantId);
        if (tenant == null) return NotFound(new { message = "Tenant not found." });

        var plan = await _db.SubscriptionPlans.FindAsync(req.PlanId);
        if (plan == null) return NotFound(new { message = "Plan not found." });

        tenant.PlanId = req.PlanId;
        tenant.SubscriptionName = plan.PlanName;
        tenant.AvailableCredit = plan.DownloadLimit == -1 ? 999999 : plan.DownloadLimit;
        tenant.UserLimit = plan.UsersLimit;

        // Upsert TenantSubscription
        var sub = await _db.TenantSubscriptions.FirstOrDefaultAsync(s => s.TenantId == req.TenantId);
        if (sub == null)
        {
            sub = new TenantSubscription { TenantId = req.TenantId };
            _db.TenantSubscriptions.Add(sub);
        }
        sub.PlanId = req.PlanId;
        sub.Status = "Active";
        sub.ValidFrom = DateTime.UtcNow;
        sub.ValidTo = DateTime.UtcNow.AddYears(1);

        await _db.SaveChangesAsync();
        return Ok(new { message = $"Plan {plan.PlanName} assigned to tenant." });
    }

    [HttpGet, Route("GetClientUsageStats/{tenantId}")]
    public async Task<IActionResult> GetClientUsageStats(string tenantId)
    {
        if (!IsSuperAdmin) return Forbid();

        var downloads = await _db.Downloads.CountAsync(d => d.TenantId == tenantId);
        var users = await _userManager.Users.CountAsync(u => u.TenantId == tenantId);
        var activities = await _db.Activities.CountAsync(a => a.TenantId == tenantId);
        var lists = await _db.UserLists.CountAsync(l => l.TenantId == tenantId);

        return Ok(new { TenantId = tenantId, Downloads = downloads, Users = users, Activities = activities, Lists = lists });
    }
}
