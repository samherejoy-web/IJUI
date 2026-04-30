using InfoJoy.Api.Data;
using InfoJoy.Api.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace InfoJoy.Api.Controllers;

[ApiController]
[Route("")]
[Authorize]
public class MyListController : ControllerBase
{
    private readonly InfoJoyContext _db;

    public MyListController(InfoJoyContext db)
    {
        _db = db;
    }

    public record DeleteListRequest(string ListId);
    public record DownloadContactListRequest(string ListId);
    public record AddToListRequest(string ListId, string LeadProfileId);
    public record BulkAddContactsRequest(string ListId, List<string> LeadProfileIds);
    public record RemoveFromListRequest(string ListId, string LeadProfileId);

    public class CreateListRequest
    {
        public string ListName { get; set; } = "";
        public bool IsLeadList { get; set; } = true;
    }

    private string GetTenantId() =>
        User.FindFirstValue("tenantId") ?? "";

    private string GetUserEmail() =>
        User.FindFirstValue(ClaimTypes.Email) ?? User.FindFirstValue("email") ?? "";

    [HttpGet, Route("ListView")]
    public async Task<IActionResult> ListView()
    {
        var tenantId = GetTenantId();

        var lists = await _db.UserLists
            .Include(l => l.Items)
            .Where(l => l.TenantId == tenantId)
            .OrderByDescending(l => l.CreatedOnUtc)
            .ToListAsync();

        var contacts = lists
            .Where(l => l.IsLeadList)
            .Select(l => new
            {
                ListId = l.ListId,
                ListName = l.ListName,
                ListCount = l.Items.Count,
                CreatedBy = l.CreatedBy,
                IsLeadList = l.IsLeadList,
                CreatedOnUtc = l.CreatedOnUtc
            })
            .ToList();

        var companies = lists
            .Where(l => !l.IsLeadList)
            .Select(l => new
            {
                ListId = l.ListId,
                ListName = l.ListName,
                ListCount = l.Items.Count,
                CreatedBy = l.CreatedBy,
                IsLeadList = l.IsLeadList,
                CreatedOnUtc = l.CreatedOnUtc
            })
            .ToList();

        return Ok(new { contacts, companies });
    }

    [HttpPost, Route("DeleteList")]
    public async Task<IActionResult> DeleteList([FromBody] DeleteListRequest req)
    {
        if (!Guid.TryParse(req.ListId, out var listId))
            return BadRequest(new { success = false, message = "Invalid ListId." });

        var list = await _db.UserLists.FindAsync(listId);
        if (list == null)
            return NotFound(new { success = false, message = "List not found." });

        _db.UserLists.Remove(list);
        await _db.SaveChangesAsync();

        return Ok(new { success = true });
    }

    [HttpPost, Route("DownloadContactList")]
    public async Task<IActionResult> DownloadContactList([FromBody] DownloadContactListRequest req)
    {
        if (!Guid.TryParse(req.ListId, out var listId))
            return BadRequest(new { success = false, message = "Invalid ListId." });

        var tenantId = GetTenantId();

        // ── Credit check ────────────────────────────────────────────────────
        var tenant = await _db.Tenants.FirstOrDefaultAsync(t => t.TenantId == tenantId);
        if (tenant == null)
            return BadRequest(new { success = false, message = "Tenant not found." });

        var list = await _db.UserLists.AsNoTracking()
            .FirstOrDefaultAsync(l => l.ListId == listId && l.TenantId == tenantId);
        if (list == null)
            return NotFound(new { success = false, message = "List not found." });

        var itemCount = await _db.UserListItems.CountAsync(i => i.ListId == listId);
        if (tenant.AvailableCredit != 999999 && tenant.AvailableCredit < itemCount)
            return StatusCode(402, new { success = false, message = $"Insufficient credits. Need {itemCount}, have {tenant.AvailableCredit}. Please upgrade your plan." });

        var items = await _db.UserListItems
            .Where(i => i.ListId == listId)
            .Join(
                _db.Contacts.Include(c => c.Company).Where(c => c.IsActive),
                item => item.LeadProfileId,
                contact => contact.LeadProfileId,
                (item, contact) => new
                {
                    LeadProfileID = contact.LeadProfileId,
                    CompanyID = contact.CompanyId,
                    contact.Title,
                    contact.FirstName,
                    contact.LastName,
                    contact.Email,
                    contact.EmployeeLinkedIn,
                    contact.DirectPhone,
                    contact.Department,
                    contact.SeniorityLevel,
                    CompanyName = contact.Company != null ? contact.Company.CompanyName : "",
                    Country = contact.Company != null ? contact.Company.Country : "",
                    CompanyURL = contact.Company != null ? contact.Company.CompanyURL : "",
                    City = contact.Company != null ? contact.Company.City : "",
                    State = contact.Company != null ? contact.Company.State : "",
                    EmployeeSize = contact.Company != null ? contact.Company.EmployeeSize : "",
                    IndustryType = contact.Company != null ? contact.Company.IndustryType : "",
                    SubIndustry = contact.Company != null ? contact.Company.SubIndustry : "",
                    Revenue = contact.Company != null ? contact.Company.Revenue : "",
                    Technology = contact.Company != null ? contact.Company.Technology : "",
                    CompanyLinkedin = contact.Company != null ? contact.Company.CompanyLinkedin : "",
                    SIC_code = contact.Company != null ? contact.Company.SIC_code : "",
                    contact.Keywords,
                    AddedOnUtc = item.AddedOnUtc
                }
            )
            .ToListAsync();

        // Deduct credits equal to records downloaded (skip unlimited plans)
        if (tenant.AvailableCredit != 999999 && items.Count > 0)
        {
            tenant.AvailableCredit = Math.Max(0, tenant.AvailableCredit - items.Count);
            await _db.SaveChangesAsync();
        }

        return Ok(new { contacts = items, total = items.Count, remainingCredits = tenant.AvailableCredit });
    }

    [HttpPost, Route("AddToList")]
    public async Task<IActionResult> AddToList([FromBody] AddToListRequest req)
    {
        if (!Guid.TryParse(req.ListId, out var listId))
            return BadRequest(new { success = false, message = "Invalid ListId." });

        if (!Guid.TryParse(req.LeadProfileId, out var leadProfileId))
            return BadRequest(new { success = false, message = "Invalid LeadProfileId." });

        // Prevent duplicates
        var exists = await _db.UserListItems
            .AnyAsync(i => i.ListId == listId && i.LeadProfileId == leadProfileId);

        if (exists)
            return Ok(new { success = true, message = "Contact already in list." });

        var item = new UserListItem
        {
            ItemId = Guid.NewGuid(),
            ListId = listId,
            LeadProfileId = leadProfileId,
            AddedOnUtc = DateTime.UtcNow
        };

        _db.UserListItems.Add(item);

        // Update RecordCount on parent list
        var list = await _db.UserLists.FindAsync(listId);
        if (list != null)
            list.RecordCount = await _db.UserListItems.CountAsync(i => i.ListId == listId) + 1;

        await _db.SaveChangesAsync();

        return Ok(new { success = true });
    }

    [HttpPost, Route("CreateList")]
    public async Task<IActionResult> CreateList([FromBody] CreateListRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.ListName))
            return BadRequest(new { success = false, message = "List name is required." });

        var tenantId = GetTenantId();
        var createdBy = GetUserEmail();

        var list = new UserList
        {
            ListId = Guid.NewGuid(),
            ListName = req.ListName.Trim(),
            IsLeadList = req.IsLeadList,
            TenantId = tenantId,
            CreatedBy = createdBy,
            RecordCount = 0,
            CreatedOnUtc = DateTime.UtcNow
        };

        _db.UserLists.Add(list);
        await _db.SaveChangesAsync();

        return Ok(new { ListId = list.ListId, ListName = list.ListName });
    }

    // ── Get paginated contacts in a list ─────────────────────────────────────
    [HttpGet, Route("GetListContacts/{listId}")]
    public async Task<IActionResult> GetListContacts(Guid listId,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 25,
        [FromQuery] string? search = null)
    {
        var tenantId = GetTenantId();
        var list = await _db.UserLists.AsNoTracking()
            .FirstOrDefaultAsync(l => l.ListId == listId && l.TenantId == tenantId && l.IsLeadList);
        if (list == null)
            return NotFound(new { success = false, message = "List not found." });

        pageSize = Math.Clamp(pageSize, 1, 100);
        page = Math.Max(1, page);

        var query = _db.UserListItems
            .Where(i => i.ListId == listId)
            .Join(_db.Contacts.Include(c => c.Company).Where(c => c.IsActive),
                item => item.LeadProfileId, contact => contact.LeadProfileId,
                (item, contact) => new { item, contact });

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.ToLower();
            query = query.Where(x =>
                x.contact.FirstName.ToLower().Contains(s) ||
                x.contact.LastName.ToLower().Contains(s) ||
                x.contact.Email.ToLower().Contains(s) ||
                x.contact.Title.ToLower().Contains(s));
        }

        var total = await query.CountAsync();
        var items = await query
            .OrderByDescending(x => x.item.AddedOnUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new {
                LeadProfileID = x.contact.LeadProfileId,
                x.contact.FirstName, x.contact.LastName, x.contact.Email,
                x.contact.Title, x.contact.SeniorityLevel, x.contact.Department,
                x.contact.DirectPhone, x.contact.EmployeeLinkedIn,
                CompanyName  = x.contact.Company != null ? x.contact.Company.CompanyName  : "",
                CompanyURL   = x.contact.Company != null ? x.contact.Company.CompanyURL   : "",
                Country      = x.contact.Company != null ? x.contact.Company.Country      : "",
                City         = x.contact.Company != null ? x.contact.Company.City         : "",
                State        = x.contact.Company != null ? x.contact.Company.State        : "",
                IndustryType = x.contact.Company != null ? x.contact.Company.IndustryType : "",
                x.item.AddedOnUtc
            })
            .ToListAsync();

        return Ok(new { ListName = list.ListName, Contacts = items, Total = total, Page = page, PageSize = pageSize });
    }

    // ── Get paginated companies in a list ─────────────────────────────────────
    [HttpGet, Route("GetListCompanies/{listId}")]
    public async Task<IActionResult> GetListCompanies(Guid listId,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 25,
        [FromQuery] string? search = null)
    {
        var tenantId = GetTenantId();
        var list = await _db.UserLists.AsNoTracking()
            .FirstOrDefaultAsync(l => l.ListId == listId && l.TenantId == tenantId && !l.IsLeadList);
        if (list == null)
            return NotFound(new { success = false, message = "Company list not found." });

        pageSize = Math.Clamp(pageSize, 1, 100);
        page = Math.Max(1, page);

        // Companies are stored using LeadProfileId column as CompanyId
        var query = _db.UserListItems
            .Where(i => i.ListId == listId)
            .Join(_db.Companies.Where(c => c.IsActive),
                item => item.LeadProfileId, company => company.CompanyId,
                (item, company) => new { item, company });

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.ToLower();
            query = query.Where(x =>
                x.company.CompanyName.ToLower().Contains(s) ||
                x.company.IndustryType.ToLower().Contains(s) ||
                x.company.City.ToLower().Contains(s));
        }

        var total = await query.CountAsync();
        var items = await query
            .OrderByDescending(x => x.item.AddedOnUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new {
                CompanyID = x.company.CompanyId,
                x.company.CompanyName, x.company.CompanyURL, x.company.IndustryType,
                x.company.SubIndustry, x.company.Country, x.company.State, x.company.City,
                x.company.EmployeeSize, x.company.Revenue, x.company.Technology,
                x.company.CompanyLinkedin, x.company.Phone,
                x.item.AddedOnUtc
            })
            .ToListAsync();

        return Ok(new { ListName = list.ListName, Companies = items, Total = total, Page = page, PageSize = pageSize });
    }

    // ── Bulk add contacts to a list ───────────────────────────────────────────
    [HttpPost, Route("AddBulkContacts")]
    public async Task<IActionResult> AddBulkContacts([FromBody] BulkAddContactsRequest req)
    {
        if (!Guid.TryParse(req.ListId, out var listId))
            return BadRequest(new { success = false, message = "Invalid ListId." });

        var tenantId = GetTenantId();
        var list = await _db.UserLists.FindAsync(listId);
        if (list == null || list.TenantId != tenantId || !list.IsLeadList)
            return NotFound(new { success = false, message = "Contact list not found." });

        if (req.LeadProfileIds == null || req.LeadProfileIds.Count == 0)
            return BadRequest(new { success = false, message = "LeadProfileIds required." });

        var existingIds = new HashSet<Guid>(await _db.UserListItems
            .Where(i => i.ListId == listId)
            .Select(i => i.LeadProfileId)
            .ToListAsync());

        var added = 0;
        var skipped = 0;
        foreach (var idStr in req.LeadProfileIds)
        {
            if (!Guid.TryParse(idStr, out var leadId)) { skipped++; continue; }
            if (existingIds.Contains(leadId)) { skipped++; continue; }
            existingIds.Add(leadId);
            _db.UserListItems.Add(new UserListItem
            {
                ItemId = Guid.NewGuid(),
                ListId = listId,
                LeadProfileId = leadId,
                AddedOnUtc = DateTime.UtcNow
            });
            added++;
        }

        if (added > 0)
        {
            list.RecordCount = existingIds.Count;
            await _db.SaveChangesAsync();
        }

        return Ok(new { success = true, Added = added, Skipped = skipped });
    }

    // ── Remove a single record from a list ────────────────────────────────────
    [HttpDelete, Route("RemoveFromList")]
    public async Task<IActionResult> RemoveFromList([FromQuery] string listId, [FromQuery] string leadProfileId)
    {
        if (!Guid.TryParse(listId, out var lid) || !Guid.TryParse(leadProfileId, out var lpid))
            return BadRequest(new { success = false, message = "Invalid id(s)." });

        var tenantId = GetTenantId();
        var list = await _db.UserLists.FindAsync(lid);
        if (list == null || list.TenantId != tenantId)
            return NotFound(new { success = false, message = "List not found." });

        var item = await _db.UserListItems
            .FirstOrDefaultAsync(i => i.ListId == lid && i.LeadProfileId == lpid);
        if (item == null)
            return NotFound(new { success = false, message = "Record not in list." });

        _db.UserListItems.Remove(item);
        list.RecordCount = Math.Max(0, list.RecordCount - 1);
        await _db.SaveChangesAsync();

        return Ok(new { success = true });
    }

    // ── Download companies list as JSON ───────────────────────────────────────
    [HttpPost, Route("DownloadAccountList")]
    public async Task<IActionResult> DownloadAccountList([FromBody] DownloadContactListRequest req)
    {
        if (!Guid.TryParse(req.ListId, out var listId))
            return BadRequest(new { success = false, message = "Invalid ListId." });

        var tenantId = GetTenantId();

        // ── Credit check ────────────────────────────────────────────────────
        var tenant = await _db.Tenants.FirstOrDefaultAsync(t => t.TenantId == tenantId);
        if (tenant == null)
            return BadRequest(new { success = false, message = "Tenant not found." });

        var list = await _db.UserLists.AsNoTracking()
            .FirstOrDefaultAsync(l => l.ListId == listId && l.TenantId == tenantId);
        if (list == null)
            return NotFound(new { success = false, message = "List not found." });

        var itemCount = await _db.UserListItems.CountAsync(i => i.ListId == listId);
        if (tenant.AvailableCredit != 999999 && tenant.AvailableCredit < itemCount)
            return StatusCode(402, new { success = false, message = $"Insufficient credits. Need {itemCount}, have {tenant.AvailableCredit}. Please upgrade your plan." });

        var items = await _db.UserListItems
            .Where(i => i.ListId == listId)
            .Join(_db.Companies.Where(c => c.IsActive),
                item => item.LeadProfileId, company => company.CompanyId,
                (item, company) => new {
                    CompanyID = company.CompanyId, company.CompanyName, company.CompanyURL,
                    company.IndustryType, company.SubIndustry, company.Country, company.State,
                    company.City, company.EmployeeSize, company.Revenue, company.Technology,
                    company.CompanyLinkedin, company.Phone, company.SIC_code, company.About,
                    AddedOnUtc = item.AddedOnUtc
                })
            .ToListAsync();

        // Deduct credits equal to records downloaded (skip unlimited plans)
        if (tenant.AvailableCredit != 999999 && items.Count > 0)
        {
            tenant.AvailableCredit = Math.Max(0, tenant.AvailableCredit - items.Count);
            await _db.SaveChangesAsync();
        }

        return Ok(new { companies = items, total = items.Count, remainingCredits = tenant.AvailableCredit });
    }
}
