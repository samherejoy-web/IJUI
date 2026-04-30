using InfoJoy.Api.Data;
using InfoJoy.Api.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace InfoJoy.Api.Controllers;

[ApiController]
[Route("")]
[Authorize(Roles = "SuperAdmin")]
public class AdminPlanController : ControllerBase
{
    private readonly InfoJoyContext _db;

    public AdminPlanController(InfoJoyContext db)
    {
        _db = db;
    }

    // ── Request records ───────────────────────────────────────────────────────

    public record CreatePlanRequest(
        string PlanName,
        decimal Price,
        int DownloadLimit,
        int ViewLimit,
        int UsersLimit,
        string? FeaturesJson,
        string? StripePriceId,
        bool IsActive);

    public record UpdatePlanRequest(
        Guid Id,
        string PlanName,
        decimal Price,
        int DownloadLimit,
        int ViewLimit,
        int UsersLimit,
        string? FeaturesJson,
        string? StripePriceId,
        bool IsActive);

    // ── GET GetAllPlans ────────────────────────────────────────────────────────

    [HttpGet, Route("GetAllPlans")]
    public async Task<IActionResult> GetAllPlans(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? search = null)
    {
        pageSize = Math.Clamp(pageSize, 1, 100);
        page = Math.Max(1, page);

        var query = _db.SubscriptionPlans.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
            query = query.Where(p => p.PlanName.Contains(search));

        var total = await query.CountAsync();

        var plans = await query
            .OrderBy(p => p.Price)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        // Enrich with tenant count (avoid N+1)
        var planIds = plans.Select(p => p.Id).ToList();
        var tenantCounts = await _db.TenantSubscriptions
            .AsNoTracking()
            .Where(s => planIds.Contains(s.PlanId))
            .GroupBy(s => s.PlanId)
            .Select(g => new { PlanId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.PlanId, x => x.Count);

        var result = plans.Select(p => new
        {
            p.Id,
            p.PlanName,
            p.Price,
            p.DownloadLimit,
            p.ViewLimit,
            p.UsersLimit,
            p.FeaturesJson,
            p.StripePriceId,
            p.IsActive,
            p.CreatedOnUtc,
            TenantCount = tenantCounts.GetValueOrDefault(p.Id, 0)
        });

        return Ok(new { Plans = result, Total = total, Page = page, PageSize = pageSize });
    }

    // ── GET GetPlanById ────────────────────────────────────────────────────────

    [HttpGet, Route("GetPlanById/{id:guid}")]
    public async Task<IActionResult> GetPlanById(Guid id)
    {
        var plan = await _db.SubscriptionPlans.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == id);

        if (plan == null)
            return NotFound(new { message = "Plan not found." });

        var tenantCount = await _db.TenantSubscriptions
            .AsNoTracking()
            .CountAsync(s => s.PlanId == id);

        var activeTenantCount = await _db.TenantSubscriptions
            .AsNoTracking()
            .CountAsync(s => s.PlanId == id && s.Status == "Active");

        return Ok(new
        {
            plan.Id,
            plan.PlanName,
            plan.Price,
            plan.DownloadLimit,
            plan.ViewLimit,
            plan.UsersLimit,
            plan.FeaturesJson,
            plan.StripePriceId,
            plan.IsActive,
            plan.CreatedOnUtc,
            TenantCount = tenantCount,
            ActiveTenantCount = activeTenantCount
        });
    }

    // ── POST CreatePlan ────────────────────────────────────────────────────────

    [HttpPost, Route("CreatePlan")]
    public async Task<IActionResult> CreatePlan([FromBody] CreatePlanRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.PlanName))
            return BadRequest(new { message = "PlanName is required." });

        if (req.Price < 0)
            return BadRequest(new { message = "Price must be >= 0." });

        if (req.DownloadLimit < -1)
            return BadRequest(new { message = "DownloadLimit must be >= -1 (-1 = unlimited)." });

        // Uniqueness check
        var exists = await _db.SubscriptionPlans
            .AnyAsync(p => p.PlanName == req.PlanName.Trim());
        if (exists)
            return Conflict(new { message = $"A plan named '{req.PlanName}' already exists." });

        var plan = new SubscriptionPlan
        {
            Id = Guid.NewGuid(),
            PlanName = req.PlanName.Trim(),
            Price = req.Price,
            DownloadLimit = req.DownloadLimit,
            ViewLimit = req.ViewLimit,
            UsersLimit = req.UsersLimit,
            FeaturesJson = req.FeaturesJson ?? "[]",
            StripePriceId = req.StripePriceId ?? "",
            IsActive = req.IsActive,
            CreatedOnUtc = DateTime.UtcNow
        };

        _db.SubscriptionPlans.Add(plan);
        await _db.SaveChangesAsync();

        return Ok(new { message = "Plan created.", plan.Id, plan.PlanName });
    }

    // ── PUT UpdatePlan ─────────────────────────────────────────────────────────

    [HttpPut, Route("UpdatePlan")]
    public async Task<IActionResult> UpdatePlan([FromBody] UpdatePlanRequest req)
    {
        var plan = await _db.SubscriptionPlans.FindAsync(req.Id);
        if (plan == null)
            return NotFound(new { message = "Plan not found." });

        if (string.IsNullOrWhiteSpace(req.PlanName))
            return BadRequest(new { message = "PlanName is required." });

        if (req.Price < 0)
            return BadRequest(new { message = "Price must be >= 0." });

        if (req.DownloadLimit < -1)
            return BadRequest(new { message = "DownloadLimit must be >= -1." });

        // Uniqueness check excluding self
        var nameConflict = await _db.SubscriptionPlans
            .AnyAsync(p => p.PlanName == req.PlanName.Trim() && p.Id != req.Id);
        if (nameConflict)
            return Conflict(new { message = $"Another plan named '{req.PlanName}' already exists." });

        plan.PlanName = req.PlanName.Trim();
        plan.Price = req.Price;
        plan.DownloadLimit = req.DownloadLimit;
        plan.ViewLimit = req.ViewLimit;
        plan.UsersLimit = req.UsersLimit;
        plan.FeaturesJson = req.FeaturesJson ?? plan.FeaturesJson;
        plan.StripePriceId = req.StripePriceId ?? plan.StripePriceId;
        plan.IsActive = req.IsActive;

        await _db.SaveChangesAsync();
        return Ok(new { message = "Plan updated.", plan.Id, plan.PlanName });
    }

    // ── DELETE DeletePlan ──────────────────────────────────────────────────────

    [HttpDelete, Route("DeletePlan/{id:guid}")]
    public async Task<IActionResult> DeletePlan(Guid id)
    {
        var plan = await _db.SubscriptionPlans.FindAsync(id);
        if (plan == null)
            return NotFound(new { message = "Plan not found." });

        // Block if any active subscriptions
        var activeSubscriptions = await _db.TenantSubscriptions
            .AnyAsync(s => s.PlanId == id && s.Status == "Active");

        if (activeSubscriptions)
            return Conflict(new { message = "Cannot delete plan with active tenant subscriptions. Deactivate subscriptions first." });

        // Soft delete if any tenants ever on plan; hard delete if none
        var hasTenants = await _db.TenantSubscriptions.AnyAsync(s => s.PlanId == id);

        if (hasTenants)
        {
            plan.IsActive = false;
            await _db.SaveChangesAsync();
            return Ok(new { message = "Plan soft-deleted (deactivated). Tenants referencing this plan were preserved." });
        }
        else
        {
            _db.SubscriptionPlans.Remove(plan);
            await _db.SaveChangesAsync();
            return Ok(new { message = "Plan permanently deleted." });
        }
    }

    // ── POST SeedDefaultPlans ──────────────────────────────────────────────────

    [HttpPost, Route("SeedDefaultPlans")]
    public async Task<IActionResult> SeedDefaultPlans()
    {
        if (await _db.SubscriptionPlans.AnyAsync())
            return Ok(new { message = "Plans already exist. No seeding needed." });

        var plans = new[]
        {
            new SubscriptionPlan
            {
                PlanName = "Starter",
                Price = 49m,
                DownloadLimit = 500,
                ViewLimit = 1000,
                UsersLimit = 2,
                FeaturesJson = "[\"Contact Search\",\"Company Search\",\"CSV Export\"]",
                IsActive = true,
                StripePriceId = "",
                CreatedOnUtc = DateTime.UtcNow
            },
            new SubscriptionPlan
            {
                PlanName = "Pro",
                Price = 149m,
                DownloadLimit = 2000,
                ViewLimit = 10000,
                UsersLimit = 5,
                FeaturesJson = "[\"Contact Search\",\"Company Search\",\"CSV Export\",\"Suppression Lists\",\"Saved Searches\",\"API Access\"]",
                IsActive = true,
                StripePriceId = "",
                CreatedOnUtc = DateTime.UtcNow
            },
            new SubscriptionPlan
            {
                PlanName = "Enterprise",
                Price = 499m,
                DownloadLimit = -1,
                ViewLimit = -1,
                UsersLimit = -1,
                FeaturesJson = "[\"All Pro Features\",\"Bulk Upload\",\"AI Search\",\"Buying Committee\",\"Priority Support\",\"Custom Integrations\"]",
                IsActive = true,
                StripePriceId = "",
                CreatedOnUtc = DateTime.UtcNow
            }
        };

        _db.SubscriptionPlans.AddRange(plans);
        await _db.SaveChangesAsync();

        return Ok(new { message = $"{plans.Length} default plans seeded.", Plans = plans.Select(p => new { p.Id, p.PlanName, p.Price }) });
    }
}
