using InfoJoy.Api.Data;
using InfoJoy.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace InfoJoy.Api.Controllers;

/// <summary>
/// Buying committee and decision-maker identification.
/// Maps contacts at a company into seniority tiers and scores influence.
/// </summary>
[ApiController]
[Route("")]
[Authorize]
public class BuyingCommitteeController : ControllerBase
{
    private readonly InfoJoyContext _db;
    private readonly IRedisService _redis;

    public BuyingCommitteeController(InfoJoyContext db, IRedisService redis)
    {
        _db = db;
        _redis = redis;
    }

    // Seniority score — higher = more decision-making authority
    private static readonly Dictionary<string, int> SeniorityScore = new(StringComparer.OrdinalIgnoreCase)
    {
        ["C-Suite"]              = 100,
        ["VP"]                   = 80,
        ["Director"]             = 60,
        ["Manager"]              = 40,
        ["Individual Contributor"]= 20
    };

    // Departments typically involved in B2B purchase decisions
    private static readonly HashSet<string> BuyerDepartments = new(StringComparer.OrdinalIgnoreCase)
    {
        "Engineering", "Product", "Operations", "Finance", "Sales", "Business Development"
    };

    // ── DTOs ─────────────────────────────────────────────────────────────────
    public record BuyingCommitteeRequest(
        string CompanyId,
        int Limit = 10,
        string[]? Departments = null);

    public record DecisionMakersRequest(
        string CompanyId,
        string[] SeniorityLevels,
        string[]? Departments = null,
        int Limit = 10);

    // ── Get full buying committee for a company ───────────────────────────────
    [HttpPost, Route("GetBuyingCommittee")]
    public async Task<IActionResult> GetBuyingCommittee([FromBody] BuyingCommitteeRequest req)
    {
        if (!Guid.TryParse(req.CompanyId, out var companyId))
            return BadRequest(new { message = "Invalid CompanyId." });

        int limit = Math.Clamp(req.Limit, 1, 50);
        var cacheKey = $"bc:committee:{companyId}:{limit}";
        var cached = await _redis.GetAsync<object>(cacheKey);
        if (cached != null) return Ok(cached);

        var company = await _db.Companies.AsNoTracking()
            .FirstOrDefaultAsync(c => c.CompanyId == companyId && c.IsActive);
        if (company == null)
            return NotFound(new { message = "Company not found." });

        var contactQuery = _db.Contacts.AsNoTracking()
            .Where(c => c.IsActive && c.CompanyId == companyId);

        // If departments filter provided, apply it
        if (req.Departments?.Length > 0)
            contactQuery = contactQuery.Where(c => req.Departments.Contains(c.Department));

        var contacts = await contactQuery
            .Select(c => new {
                c.LeadProfileId, c.FirstName, c.LastName, c.Email,
                c.Title, c.SeniorityLevel, c.Department,
                c.DirectPhone, c.EmployeeLinkedIn
            })
            .ToListAsync();

        // Score and rank
        var scored = contacts
            .Select(c => new {
                LeadProfileID = c.LeadProfileId,
                c.FirstName, c.LastName, c.Email, c.Title,
                c.SeniorityLevel, c.Department, c.DirectPhone, c.EmployeeLinkedIn,
                InfluenceScore = ComputeInfluenceScore(c.SeniorityLevel, c.Department),
                Role = ClassifyRole(c.SeniorityLevel, c.Department)
            })
            .OrderByDescending(c => c.InfluenceScore)
            .Take(limit)
            .ToList();

        // Group into tiers
        var tiers = new {
            Champions    = scored.Where(c => c.InfluenceScore >= 80).ToList(),
            Influencers  = scored.Where(c => c.InfluenceScore is >= 50 and < 80).ToList(),
            Gatekeepers  = scored.Where(c => c.InfluenceScore is >= 30 and < 50).ToList(),
            EndUsers     = scored.Where(c => c.InfluenceScore < 30).ToList()
        };

        var result = new {
            Company = new {
                company.CompanyId, company.CompanyName, company.CompanyURL,
                company.IndustryType, company.EmployeeSize
            },
            TotalContactsFound = contacts.Count,
            Committee = tiers,
            TopContacts = scored
        };

        await _redis.SetAsync(cacheKey, result, TimeSpan.FromMinutes(30));
        return Ok(result);
    }

    // ── Get decision makers only ──────────────────────────────────────────────
    [HttpPost, Route("GetDecisionMakers")]
    public async Task<IActionResult> GetDecisionMakers([FromBody] DecisionMakersRequest req)
    {
        if (!Guid.TryParse(req.CompanyId, out var companyId))
            return BadRequest(new { message = "Invalid CompanyId." });

        if (req.SeniorityLevels == null || req.SeniorityLevels.Length == 0)
            return BadRequest(new { message = "At least one SeniorityLevel is required." });

        int limit = Math.Clamp(req.Limit, 1, 50);
        var cacheKey = $"bc:dm:{companyId}:{string.Join(",", req.SeniorityLevels)}:{limit}";
        var cached = await _redis.GetAsync<object>(cacheKey);
        if (cached != null) return Ok(cached);

        var query = _db.Contacts.AsNoTracking()
            .Where(c => c.IsActive && c.CompanyId == companyId &&
                        req.SeniorityLevels.Contains(c.SeniorityLevel));

        if (req.Departments?.Length > 0)
            query = query.Where(c => req.Departments.Contains(c.Department));

        var contacts = await query
            .OrderByDescending(c => c.SeniorityLevel) // C-Suite first lexically
            .Take(limit)
            .Select(c => new {
                LeadProfileID = c.LeadProfileId,
                c.FirstName, c.LastName, c.Email, c.Title,
                c.SeniorityLevel, c.Department, c.DirectPhone, c.EmployeeLinkedIn,
                InfluenceScore = ComputeInfluenceScore(c.SeniorityLevel, c.Department),
                Role = ClassifyRole(c.SeniorityLevel, c.Department)
            })
            .ToListAsync();

        var result = new { DecisionMakers = contacts.OrderByDescending(c => c.InfluenceScore), Total = contacts.Count };
        await _redis.SetAsync(cacheKey, result, TimeSpan.FromMinutes(30));
        return Ok(result);
    }

    // ── Get buying committee across multiple companies (account-based) ────────
    [HttpPost, Route("GetAccountBasedCommittee")]
    public async Task<IActionResult> GetAccountBasedCommittee(
        [FromBody] string[] companyIds,
        [FromQuery] int limitPerCompany = 3)
    {
        if (companyIds == null || companyIds.Length == 0)
            return BadRequest(new { message = "At least one CompanyId required." });

        if (companyIds.Length > 20)
            return BadRequest(new { message = "Maximum 20 companies per request." });

        limitPerCompany = Math.Clamp(limitPerCompany, 1, 10);

        var validIds = companyIds
            .Where(id => Guid.TryParse(id, out _))
            .Select(Guid.Parse)
            .ToList();

        var results = new List<object>();

        foreach (var companyId in validIds)
        {
            var company = await _db.Companies.AsNoTracking()
                .FirstOrDefaultAsync(c => c.CompanyId == companyId && c.IsActive);
            if (company == null) continue;

            var contacts = await _db.Contacts.AsNoTracking()
                .Where(c => c.IsActive && c.CompanyId == companyId)
                .Select(c => new {
                    LeadProfileID = c.LeadProfileId,
                    c.FirstName, c.LastName, c.Email, c.Title,
                    c.SeniorityLevel, c.Department, c.DirectPhone, c.EmployeeLinkedIn
                })
                .ToListAsync();

            var topContacts = contacts
                .Select(c => new {
                    c.LeadProfileID, c.FirstName, c.LastName, c.Email, c.Title,
                    c.SeniorityLevel, c.Department, c.DirectPhone, c.EmployeeLinkedIn,
                    InfluenceScore = ComputeInfluenceScore(c.SeniorityLevel, c.Department),
                    Role = ClassifyRole(c.SeniorityLevel, c.Department)
                })
                .OrderByDescending(c => c.InfluenceScore)
                .Take(limitPerCompany)
                .ToList();

            results.Add(new {
                Company = new { company.CompanyId, company.CompanyName, company.IndustryType },
                KeyContacts = topContacts
            });
        }

        return Ok(new { Accounts = results, Total = results.Count });
    }

    // ── Scoring helpers ───────────────────────────────────────────────────────

    private static int ComputeInfluenceScore(string seniority, string department)
    {
        var baseScore = SeniorityScore.TryGetValue(seniority, out var s) ? s : 20;
        // Buyer departments get a +10 multiplier
        var deptBonus = BuyerDepartments.Contains(department) ? 10 : 0;
        return Math.Min(100, baseScore + deptBonus);
    }

    private static string ClassifyRole(string seniority, string department) =>
        seniority switch
        {
            "C-Suite"   => "Economic Buyer",
            "VP"        => BuyerDepartments.Contains(department) ? "Champion" : "Influencer",
            "Director"  => BuyerDepartments.Contains(department) ? "Influencer" : "Gatekeeper",
            "Manager"   => "Gatekeeper",
            _           => "End User"
        };
}
