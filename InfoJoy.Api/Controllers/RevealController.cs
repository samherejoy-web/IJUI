using InfoJoy.Api.Data;
using InfoJoy.Api.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace InfoJoy.Api.Controllers;

/// <summary>
/// Credit-based contact reveal system.
/// Email reveal  = 1 credit.
/// Phone reveal  = 2 credits (also reveals email if present).
/// Already-revealed = 0 credits (returns cached data).
/// Unlimited plan (AvailableCredit == 999999) = always reveal, no deduction.
/// </summary>
[ApiController]
[Route("")]
[Authorize]
public class RevealController : ControllerBase
{
    private readonly InfoJoyContext _db;

    public RevealController(InfoJoyContext db) => _db = db;

    private string UserId   => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
    private string TenantId => User.FindFirstValue("tenantId") ?? "";

    // ── DTOs ─────────────────────────────────────────────────────────────────
    public record RevealRequest(string LeadProfileId);
    public record BulkRevealRequest(List<string> LeadProfileIds, string RevealType);

    // ── POST RevealEmail ──────────────────────────────────────────────────────
    [HttpPost, Route("RevealEmail")]
    public async Task<IActionResult> RevealEmail([FromBody] RevealRequest req)
    {
        if (!Guid.TryParse(req.LeadProfileId, out var leadId))
            return BadRequest(new { message = "Invalid LeadProfileId." });

        var contact = await _db.Contacts.AsNoTracking()
            .FirstOrDefaultAsync(c => c.LeadProfileId == leadId && c.IsActive);
        if (contact == null)
            return NotFound(new { message = "Contact not found." });

        // Check if already revealed for this tenant
        var existing = await _db.ContactReveals
            .FirstOrDefaultAsync(r => r.TenantId == TenantId && r.LeadProfileId == leadId);

        if (existing?.EmailRevealed == true)
        {
            return Ok(new {
                Email          = contact.Email,
                CreditsUsed    = 0,
                RemainingCredits = await GetRemainingCredits(),
                AlreadyRevealed = true
            });
        }

        // Credit check
        var tenant = await _db.Tenants.FirstOrDefaultAsync(t => t.TenantId == TenantId);
        if (tenant == null) return BadRequest(new { message = "Tenant not found." });

        if (tenant.AvailableCredit != 999999 && tenant.AvailableCredit < 1)
            return StatusCode(402, new { message = "Insufficient credits. Need 1 credit to reveal email." });

        // Deduct and record
        if (tenant.AvailableCredit != 999999)
            tenant.AvailableCredit = Math.Max(0, tenant.AvailableCredit - 1);

        if (existing != null)
        {
            existing.EmailRevealed = true;
            existing.CreditsUsed  += 1;
            existing.RevealedOnUtc = DateTime.UtcNow;
        }
        else
        {
            _db.ContactReveals.Add(new ContactReveal {
                TenantId       = TenantId,
                UserId         = UserId,
                LeadProfileId  = leadId,
                EmailRevealed  = true,
                PhoneRevealed  = false,
                CreditsUsed    = 1,
                RevealedOnUtc  = DateTime.UtcNow
            });
        }

        await _db.SaveChangesAsync();

        return Ok(new {
            Email            = contact.Email,
            CreditsUsed      = 1,
            RemainingCredits = tenant.AvailableCredit,
            AlreadyRevealed  = false
        });
    }

    // ── POST RevealPhone ──────────────────────────────────────────────────────
    [HttpPost, Route("RevealPhone")]
    public async Task<IActionResult> RevealPhone([FromBody] RevealRequest req)
    {
        if (!Guid.TryParse(req.LeadProfileId, out var leadId))
            return BadRequest(new { message = "Invalid LeadProfileId." });

        var contact = await _db.Contacts.AsNoTracking()
            .FirstOrDefaultAsync(c => c.LeadProfileId == leadId && c.IsActive);
        if (contact == null)
            return NotFound(new { message = "Contact not found." });

        var existing = await _db.ContactReveals
            .FirstOrDefaultAsync(r => r.TenantId == TenantId && r.LeadProfileId == leadId);

        // Already revealed phone → return cached, 0 credits
        if (existing?.PhoneRevealed == true)
        {
            return Ok(new {
                Phone            = contact.DirectPhone,
                Email            = !string.IsNullOrWhiteSpace(contact.Email) ? contact.Email : (string?)null,
                CreditsUsed      = 0,
                RemainingCredits = await GetRemainingCredits(),
                AlreadyRevealed  = true
            });
        }

        var tenant = await _db.Tenants.FirstOrDefaultAsync(t => t.TenantId == TenantId);
        if (tenant == null) return BadRequest(new { message = "Tenant not found." });

        if (tenant.AvailableCredit != 999999 && tenant.AvailableCredit < 2)
            return StatusCode(402, new { message = "Insufficient credits. Need 2 credits to reveal phone." });

        int creditsToDeduct = tenant.AvailableCredit == 999999 ? 0 : 2;
        if (creditsToDeduct > 0)
            tenant.AvailableCredit = Math.Max(0, tenant.AvailableCredit - creditsToDeduct);

        if (existing != null)
        {
            existing.PhoneRevealed = true;
            existing.EmailRevealed = true; // phone reveal also reveals email
            existing.CreditsUsed  += creditsToDeduct;
            existing.RevealedOnUtc = DateTime.UtcNow;
        }
        else
        {
            _db.ContactReveals.Add(new ContactReveal {
                TenantId       = TenantId,
                UserId         = UserId,
                LeadProfileId  = leadId,
                EmailRevealed  = true,
                PhoneRevealed  = true,
                CreditsUsed    = creditsToDeduct,
                RevealedOnUtc  = DateTime.UtcNow
            });
        }

        await _db.SaveChangesAsync();

        return Ok(new {
            Phone            = contact.DirectPhone,
            Email            = !string.IsNullOrWhiteSpace(contact.Email) ? contact.Email : (string?)null,
            CreditsUsed      = creditsToDeduct,
            RemainingCredits = tenant.AvailableCredit,
            AlreadyRevealed  = false
        });
    }

    // ── POST RevealBulk ───────────────────────────────────────────────────────
    [HttpPost, Route("RevealBulk")]
    public async Task<IActionResult> RevealBulk([FromBody] BulkRevealRequest req)
    {
        if (req.RevealType != "Email" && req.RevealType != "Phone")
            return BadRequest(new { message = "RevealType must be Email or Phone." });

        if (req.LeadProfileIds == null || req.LeadProfileIds.Count == 0)
            return BadRequest(new { message = "LeadProfileIds required." });

        var leadGuids = req.LeadProfileIds
            .Select(id => Guid.TryParse(id, out var g) ? g : (Guid?)null)
            .Where(g => g.HasValue).Select(g => g!.Value).ToList();

        var contacts = await _db.Contacts.AsNoTracking()
            .Where(c => leadGuids.Contains(c.LeadProfileId) && c.IsActive)
            .ToDictionaryAsync(c => c.LeadProfileId);

        var existingReveals = await _db.ContactReveals
            .Where(r => r.TenantId == TenantId && leadGuids.Contains(r.LeadProfileId))
            .ToDictionaryAsync(r => r.LeadProfileId);

        var tenant = await _db.Tenants.FirstOrDefaultAsync(t => t.TenantId == TenantId);
        if (tenant == null) return BadRequest(new { message = "Tenant not found." });

        bool isPhone       = req.RevealType == "Phone";
        int  creditPerItem = isPhone ? 2 : 1;
        var  results       = new List<object>();
        int  totalUsed     = 0;

        foreach (var leadId in leadGuids)
        {
            if (!contacts.TryGetValue(leadId, out var contact)) continue;

            bool alreadyRevealed = isPhone
                ? existingReveals.TryGetValue(leadId, out var er) && er.PhoneRevealed
                : existingReveals.TryGetValue(leadId, out var er2) && er2.EmailRevealed;

            if (alreadyRevealed)
            {
                results.Add(new {
                    LeadProfileId   = leadId,
                    Email           = contact.Email,
                    Phone           = isPhone ? contact.DirectPhone : (string?)null,
                    AlreadyRevealed = true,
                    CreditsUsed     = 0
                });
                continue;
            }

            // Check remaining credits before each new reveal
            if (tenant.AvailableCredit != 999999 && tenant.AvailableCredit < creditPerItem)
            {
                results.Add(new {
                    LeadProfileId   = leadId,
                    Email           = (string?)null,
                    Phone           = (string?)null,
                    AlreadyRevealed = false,
                    CreditsUsed     = 0,
                    Error           = "Insufficient credits"
                });
                continue;
            }

            int deducted = tenant.AvailableCredit == 999999 ? 0 : creditPerItem;
            if (deducted > 0)
                tenant.AvailableCredit -= deducted;
            totalUsed += deducted;

            if (existingReveals.TryGetValue(leadId, out var rev))
            {
                if (isPhone) { rev.PhoneRevealed = true; rev.EmailRevealed = true; }
                else rev.EmailRevealed = true;
                rev.CreditsUsed  += deducted;
                rev.RevealedOnUtc = DateTime.UtcNow;
            }
            else
            {
                var newReveal = new ContactReveal {
                    TenantId      = TenantId, UserId = UserId,
                    LeadProfileId = leadId,
                    EmailRevealed = true,
                    PhoneRevealed = isPhone,
                    CreditsUsed   = deducted,
                    RevealedOnUtc = DateTime.UtcNow
                };
                _db.ContactReveals.Add(newReveal);
                existingReveals[leadId] = newReveal;
            }

            results.Add(new {
                LeadProfileId   = leadId,
                Email           = contact.Email,
                Phone           = isPhone ? contact.DirectPhone : (string?)null,
                AlreadyRevealed = false,
                CreditsUsed     = deducted
            });
        }

        await _db.SaveChangesAsync();

        return Ok(new {
            Results           = results,
            TotalCreditsUsed  = totalUsed,
            RemainingCredits  = tenant.AvailableCredit
        });
    }

    // ── GET GetRevealedContacts ───────────────────────────────────────────────
    [HttpGet, Route("GetRevealedContacts")]
    public async Task<IActionResult> GetRevealedContacts(
        [FromQuery] int page = 1, [FromQuery] int pageSize = 25,
        [FromQuery] string? search = null)
    {
        pageSize = Math.Clamp(pageSize, 1, 100);
        page     = Math.Max(1, page);

        var query = _db.ContactReveals
            .AsNoTracking()
            .Where(r => r.TenantId == TenantId)
            .Join(_db.Contacts.Include(c => c.Company).Where(c => c.IsActive),
                  r => r.LeadProfileId, c => c.LeadProfileId,
                  (r, c) => new { r, c });

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.ToLower();
            query = query.Where(x =>
                x.c.FirstName.ToLower().Contains(s) ||
                x.c.LastName.ToLower().Contains(s)  ||
                x.c.Email.ToLower().Contains(s));
        }

        var total = await query.CountAsync();
        var items = await query
            .OrderByDescending(x => x.r.RevealedOnUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new {
                LeadProfileId   = x.c.LeadProfileId,
                x.c.FirstName,   x.c.LastName, x.c.Email, x.c.Title,
                x.c.DirectPhone, x.c.EmployeeLinkedIn, x.c.Department, x.c.SeniorityLevel,
                CompanyName     = x.c.Company != null ? x.c.Company.CompanyName : "",
                Country         = x.c.Company != null ? x.c.Company.Country     : "",
                x.r.EmailRevealed, x.r.PhoneRevealed,
                x.r.CreditsUsed,   x.r.RevealedOnUtc
            })
            .ToListAsync();

        return Ok(new { Items = items, Total = total, Page = page, PageSize = pageSize });
    }

    // ── GET GetRevealStatus (batch check for current page) ───────────────────
    /// <summary>Returns reveal status for a list of LeadProfileIds — used by search page
    /// to show already-revealed contacts without re-fetching.</summary>
    [HttpPost, Route("GetRevealStatus")]
    public async Task<IActionResult> GetRevealStatus([FromBody] List<string> leadProfileIds)
    {
        var guids = leadProfileIds
            .Select(id => Guid.TryParse(id, out var g) ? g : (Guid?)null)
            .Where(g => g.HasValue).Select(g => g!.Value).ToList();

        var reveals = await _db.ContactReveals.AsNoTracking()
            .Where(r => r.TenantId == TenantId && guids.Contains(r.LeadProfileId))
            .Join(_db.Contacts.AsNoTracking().Where(c => c.IsActive),
                  r => r.LeadProfileId, c => c.LeadProfileId,
                  (r, c) => new {
                      LeadProfileId  = r.LeadProfileId.ToString(),
                      r.EmailRevealed, r.PhoneRevealed,
                      Email          = r.EmailRevealed ? c.Email       : null,
                      Phone          = r.PhoneRevealed ? c.DirectPhone : null
                  })
            .ToListAsync();

        return Ok(reveals);
    }

    // ── Helper ────────────────────────────────────────────────────────────────
    private async Task<int> GetRemainingCredits()
    {
        var tenant = await _db.Tenants.AsNoTracking()
            .FirstOrDefaultAsync(t => t.TenantId == TenantId);
        return tenant?.AvailableCredit ?? 0;
    }
}
