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
public class SearchController : ControllerBase
{
    private readonly InfoJoyContext _db;

    public SearchController(InfoJoyContext db)
    {
        _db = db;
    }

    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
    private string TenantId => User.FindFirstValue("tenantId") ?? "";

    // ── Static reference data ───────────────────────────────────────────────
    private static readonly string[] SeniorityLevels = ["C-Suite", "VP", "Director", "Manager", "Individual Contributor"];
    private static readonly string[] EmployeeSizeRanges = ["1-10", "11-50", "51-200", "201-500", "501-1000", "1001-5000", "5001-10000", "10000+"];
    private static readonly string[] RevenueRanges = ["$1M-$10M", "$10M-$50M", "$50M-$100M", "$100M-$500M", "$500M-$1B", "$1B+"];

    // ── Request DTOs ────────────────────────────────────────────────────────
    public class ContactSearchRequest
    {
        public string Firstname { get; set; } = "";
        public string Lastname { get; set; } = "";
        public List<string> Title { get; set; } = [];
        public List<string> SeniorityLevel { get; set; } = [];
        public List<string> CompanyName { get; set; } = [];
        public string CompanyUrl { get; set; } = "";
        public List<string> EmployeeSize { get; set; } = [];
        public List<string> EmployeeDepartment { get; set; } = [];
        public string PerCompanyContact { get; set; } = "5";
        public string UserId { get; set; } = "";
        public List<string> IndustryType { get; set; } = [];
        public List<string> SubIndustry { get; set; } = [];
        public string Keyword { get; set; } = "";
        public List<string> Keywords { get; set; } = [];
        public List<string> City { get; set; } = [];
        public List<string> State { get; set; } = [];
        public List<string> Country { get; set; } = [];
        public List<string> Revenue { get; set; } = [];
        public List<string> Technology { get; set; } = [];
        public bool HasLinkedIn { get; set; } = false;
        public bool HasDirectPhone { get; set; } = false;
        public bool CompanyUrlToggle { get; set; } = false;
        public List<string> ZipCode { get; set; } = [];
        public string ExcludeString { get; set; } = "";
        public List<string> SicCode { get; set; } = [];
        public int PageNumber { get; set; } = 1;
        public int RowsPerPage { get; set; } = 25;
    }

    // ── Endpoints ───────────────────────────────────────────────────────────

    [HttpPost, Route("BindSearchFilters")]
    public async Task<IActionResult> BindSearchFilters()
    {
        var countries = await _db.Contacts
            .Include(c => c.Company)
            .Where(c => c.Company != null && c.Company.Country != "")
            .Select(c => c.Company!.Country)
            .Distinct()
            .OrderBy(x => x)
            .ToListAsync();

        var industries = await _db.Companies
            .Where(c => c.IndustryType != "")
            .Select(c => c.IndustryType)
            .Distinct()
            .OrderBy(x => x)
            .ToListAsync();

        var departments = await _db.Contacts
            .Where(c => c.Department != "")
            .Select(c => c.Department)
            .Distinct()
            .OrderBy(x => x)
            .ToListAsync();

        return Ok(new
        {
            SeniorityLevelList = SeniorityLevels,
            EmployeesSizeRange = EmployeeSizeRanges,
            RevenueRange = RevenueRanges,
            CountryList = countries,
            IndustryList = industries,
            DepartmentList = departments,
            headers = Array.Empty<object>(),
            SearchCount = 0,
            PaginationStr = "",
            DownloadCountLimit = "500",
            IsChecked = false,
            IsMinus = false,
            UncheckedIds = Array.Empty<string>()
        });
    }

    [HttpPost, Route("GetContactSearch")]
    public async Task<IActionResult> GetContactSearch([FromBody] ContactSearchRequest req)
    {
        var query = _db.Contacts
            .Include(c => c.Company)
            .Where(c => c.IsActive)
            .AsQueryable();

        // ── Text filters ──
        if (!string.IsNullOrWhiteSpace(req.Firstname))
            query = query.Where(c => c.FirstName.ToLower().StartsWith(req.Firstname.ToLower()));

        if (!string.IsNullOrWhiteSpace(req.Lastname))
            query = query.Where(c => c.LastName.ToLower().StartsWith(req.Lastname.ToLower()));

        if (req.Title.Count > 0)
            query = query.Where(c => req.Title.Any(t => c.Title.ToLower().Contains(t.ToLower())));

        if (req.SeniorityLevel.Count > 0)
            query = query.Where(c => req.SeniorityLevel.Contains(c.SeniorityLevel));

        if (req.EmployeeDepartment.Count > 0)
            query = query.Where(c => req.EmployeeDepartment.Contains(c.Department));

        if (req.HasLinkedIn)
            query = query.Where(c => c.EmployeeLinkedIn != "");

        if (req.HasDirectPhone)
            query = query.Where(c => c.DirectPhone != "");

        // ── Keyword search (OR across multiple fields) ──
        if (!string.IsNullOrWhiteSpace(req.Keyword))
        {
            var kw = req.Keyword.ToLower();
            query = query.Where(c =>
                c.FirstName.ToLower().Contains(kw) ||
                c.LastName.ToLower().Contains(kw) ||
                c.Title.ToLower().Contains(kw) ||
                c.Email.ToLower().Contains(kw) ||
                c.Keywords.ToLower().Contains(kw));
        }

        // ── Company-level filters ──
        if (req.CompanyName.Count > 0)
            query = query.Where(c => c.Company != null && req.CompanyName.Any(n => c.Company.CompanyName.ToLower().Contains(n.ToLower())));

        if (!string.IsNullOrWhiteSpace(req.CompanyUrl))
            query = query.Where(c => c.Company != null && c.Company.CompanyURL.ToLower().Contains(req.CompanyUrl.ToLower()));

        if (req.EmployeeSize.Count > 0)
            query = query.Where(c => c.Company != null && req.EmployeeSize.Contains(c.Company.EmployeeSize));

        if (req.IndustryType.Count > 0)
            query = query.Where(c => c.Company != null && req.IndustryType.Contains(c.Company.IndustryType));

        if (req.SubIndustry.Count > 0)
            query = query.Where(c => c.Company != null && req.SubIndustry.Contains(c.Company.SubIndustry));

        if (req.City.Count > 0)
            query = query.Where(c => c.Company != null && req.City.Contains(c.Company.City));

        if (req.State.Count > 0)
            query = query.Where(c => c.Company != null && req.State.Contains(c.Company.State));

        if (req.Country.Count > 0)
            query = query.Where(c => c.Company != null && req.Country.Contains(c.Company.Country));

        if (req.Revenue.Count > 0)
            query = query.Where(c => c.Company != null && req.Revenue.Contains(c.Company.Revenue));

        if (req.Technology.Count > 0)
            query = query.Where(c => c.Company != null && req.Technology.Any(t => c.Company.Technology.ToLower().Contains(t.ToLower())));

        if (req.ZipCode.Count > 0)
            query = query.Where(c => c.Company != null && req.ZipCode.Contains(c.Company.ZipCode));

        if (req.SicCode.Count > 0)
            query = query.Where(c => c.Company != null && req.SicCode.Contains(c.Company.SIC_code));

        var totalCount = await query.CountAsync();

        var pageSize = req.RowsPerPage > 0 ? req.RowsPerPage : 25;
        var page = req.PageNumber > 0 ? req.PageNumber : 1;

        var contacts = await query
            .OrderBy(c => c.LastName)
            .ThenBy(c => c.FirstName)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(c => new
            {
                LeadProfileID = c.LeadProfileId,
                CompanyID = c.CompanyId,
                c.Title,
                c.FirstName,
                c.LastName,
                c.Email,
                c.EmployeeLinkedIn,
                c.DirectPhone,
                c.Department,
                c.SeniorityLevel,
                CompanyName = c.Company != null ? c.Company.CompanyName : "",
                Country = c.Company != null ? c.Company.Country : "",
                CompanyURL = c.Company != null ? c.Company.CompanyURL : "",
                City = c.Company != null ? c.Company.City : "",
                State = c.Company != null ? c.Company.State : "",
                EmployeeSize = c.Company != null ? c.Company.EmployeeSize : "",
                IndustryType = c.Company != null ? c.Company.IndustryType : "",
                SubIndustry = c.Company != null ? c.Company.SubIndustry : "",
                Revenue = c.Company != null ? c.Company.Revenue : "",
                Technology = c.Company != null ? c.Company.Technology : "",
                CompanyLinkedin = c.Company != null ? c.Company.CompanyLinkedin : "",
                SIC_code = c.Company != null ? c.Company.SIC_code : "",
                c.Keywords,
                SearchCount = totalCount,
                IsChecked = false
            })
            .ToListAsync();

        return Ok(new
        {
            SeniorityLevelList = SeniorityLevels,
            EmployeesSizeRange = EmployeeSizeRanges,
            RevenueRange = RevenueRanges,
            headers = contacts,
            SearchCount = totalCount,
            PaginationStr = $"Page {page} of {(int)Math.Ceiling((double)totalCount / pageSize)}",
            DownloadCountLimit = "500",
            IsChecked = false,
            IsMinus = false,
            UncheckedIds = Array.Empty<string>()
        });
    }

    // ── Sorted contact search ───────────────────────────────────────────────
    public class ContactSearchSortedRequest : ContactSearchRequest
    {
        public string SortColumn { get; set; } = "LastName";
        public string SortDir { get; set; } = "asc"; // asc | desc
    }

    [HttpPost, Route("GetContactSearchSorted")]
    public async Task<IActionResult> GetContactSearchSorted([FromBody] ContactSearchSortedRequest req)
    {
        var query = _db.Contacts
            .Include(c => c.Company)
            .Where(c => c.IsActive)
            .AsQueryable();

        // Apply same filters as GetContactSearch
        if (!string.IsNullOrWhiteSpace(req.Firstname))
            query = query.Where(c => c.FirstName.ToLower().StartsWith(req.Firstname.ToLower()));
        if (!string.IsNullOrWhiteSpace(req.Lastname))
            query = query.Where(c => c.LastName.ToLower().StartsWith(req.Lastname.ToLower()));
        if (req.Title.Count > 0)
            query = query.Where(c => req.Title.Any(t => c.Title.ToLower().Contains(t.ToLower())));
        if (req.SeniorityLevel.Count > 0)
            query = query.Where(c => req.SeniorityLevel.Contains(c.SeniorityLevel));
        if (req.EmployeeDepartment.Count > 0)
            query = query.Where(c => req.EmployeeDepartment.Contains(c.Department));
        if (req.HasLinkedIn)
            query = query.Where(c => c.EmployeeLinkedIn != "");
        if (req.HasDirectPhone)
            query = query.Where(c => c.DirectPhone != "");
        if (!string.IsNullOrWhiteSpace(req.Keyword))
        {
            var kw = req.Keyword.ToLower();
            query = query.Where(c =>
                c.FirstName.ToLower().Contains(kw) || c.LastName.ToLower().Contains(kw) ||
                c.Title.ToLower().Contains(kw) || c.Email.ToLower().Contains(kw) ||
                c.Keywords.ToLower().Contains(kw));
        }
        if (req.CompanyName.Count > 0)
            query = query.Where(c => c.Company != null && req.CompanyName.Any(n => c.Company.CompanyName.ToLower().Contains(n.ToLower())));
        if (!string.IsNullOrWhiteSpace(req.CompanyUrl))
            query = query.Where(c => c.Company != null && c.Company.CompanyURL.ToLower().Contains(req.CompanyUrl.ToLower()));
        if (req.EmployeeSize.Count > 0)
            query = query.Where(c => c.Company != null && req.EmployeeSize.Contains(c.Company.EmployeeSize));
        if (req.IndustryType.Count > 0)
            query = query.Where(c => c.Company != null && req.IndustryType.Contains(c.Company.IndustryType));
        if (req.SubIndustry.Count > 0)
            query = query.Where(c => c.Company != null && req.SubIndustry.Contains(c.Company.SubIndustry));
        if (req.City.Count > 0)
            query = query.Where(c => c.Company != null && req.City.Contains(c.Company.City));
        if (req.State.Count > 0)
            query = query.Where(c => c.Company != null && req.State.Contains(c.Company.State));
        if (req.Country.Count > 0)
            query = query.Where(c => c.Company != null && req.Country.Contains(c.Company.Country));
        if (req.Revenue.Count > 0)
            query = query.Where(c => c.Company != null && req.Revenue.Contains(c.Company.Revenue));
        if (req.Technology.Count > 0)
            query = query.Where(c => c.Company != null && req.Technology.Any(t => c.Company.Technology.ToLower().Contains(t.ToLower())));
        if (req.ZipCode.Count > 0)
            query = query.Where(c => c.Company != null && req.ZipCode.Contains(c.Company.ZipCode));
        if (req.SicCode.Count > 0)
            query = query.Where(c => c.Company != null && req.SicCode.Contains(c.Company.SIC_code));

        var totalCount = await query.CountAsync();
        var pageSize = req.RowsPerPage > 0 ? req.RowsPerPage : 25;
        var page = req.PageNumber > 0 ? req.PageNumber : 1;
        bool desc = req.SortDir.Equals("desc", StringComparison.OrdinalIgnoreCase);

        IOrderedQueryable<Entities.Contact> ordered = req.SortColumn.ToLower() switch
        {
            "firstname"    => desc ? query.OrderByDescending(c => c.FirstName)    : query.OrderBy(c => c.FirstName),
            "email"        => desc ? query.OrderByDescending(c => c.Email)        : query.OrderBy(c => c.Email),
            "title"        => desc ? query.OrderByDescending(c => c.Title)        : query.OrderBy(c => c.Title),
            "seniority"    => desc ? query.OrderByDescending(c => c.SeniorityLevel) : query.OrderBy(c => c.SeniorityLevel),
            "department"   => desc ? query.OrderByDescending(c => c.Department)   : query.OrderBy(c => c.Department),
            "companyname"  => desc ? query.OrderByDescending(c => c.Company!.CompanyName) : query.OrderBy(c => c.Company!.CompanyName),
            "country"      => desc ? query.OrderByDescending(c => c.Company!.Country)     : query.OrderBy(c => c.Company!.Country),
            _              => desc ? query.OrderByDescending(c => c.LastName)     : query.OrderBy(c => c.LastName),
        };

        var contacts = await ordered
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(c => new
            {
                LeadProfileID = c.LeadProfileId,
                CompanyID = c.CompanyId,
                c.Title, c.FirstName, c.LastName, c.Email,
                c.EmployeeLinkedIn, c.DirectPhone, c.Department, c.SeniorityLevel,
                CompanyName  = c.Company != null ? c.Company.CompanyName  : "",
                Country      = c.Company != null ? c.Company.Country      : "",
                CompanyURL   = c.Company != null ? c.Company.CompanyURL   : "",
                City         = c.Company != null ? c.Company.City         : "",
                State        = c.Company != null ? c.Company.State        : "",
                EmployeeSize = c.Company != null ? c.Company.EmployeeSize : "",
                IndustryType = c.Company != null ? c.Company.IndustryType : "",
                SubIndustry  = c.Company != null ? c.Company.SubIndustry  : "",
                Revenue      = c.Company != null ? c.Company.Revenue      : "",
                Technology   = c.Company != null ? c.Company.Technology   : "",
                CompanyLinkedin = c.Company != null ? c.Company.CompanyLinkedin : "",
                SIC_code     = c.Company != null ? c.Company.SIC_code     : "",
                c.Keywords,
                SearchCount = totalCount,
                IsChecked = false
            })
            .ToListAsync();

        return Ok(new
        {
            headers = contacts,
            SearchCount = totalCount,
            PaginationStr = $"Page {page} of {(int)Math.Ceiling((double)totalCount / pageSize)}",
            SortColumn = req.SortColumn,
            SortDir = req.SortDir
        });
    }

    // ── Bulk add contacts to a list ─────────────────────────────────────────
    public record BulkAddToListRequest(string ListId, List<string> LeadProfileIds);

    [HttpPost, Route("BulkAddToList")]
    public async Task<IActionResult> BulkAddToList([FromBody] BulkAddToListRequest req)
    {
        if (!Guid.TryParse(req.ListId, out var listId))
            return BadRequest(new { message = "Invalid ListId." });

        var list = await _db.UserLists.FindAsync(listId);
        if (list == null || list.TenantId != TenantId)
            return NotFound(new { message = "List not found." });

        if (req.LeadProfileIds == null || req.LeadProfileIds.Count == 0)
            return BadRequest(new { message = "LeadProfileIds required." });

        // ── Credit check ────────────────────────────────────────────────────
        var tenant = await _db.Tenants.FirstOrDefaultAsync(t => t.TenantId == TenantId);
        if (tenant == null)
            return BadRequest(new { message = "Tenant not found." });

        if (tenant.AvailableCredit <= 0)
            return StatusCode(402, new { message = "Insufficient credits. Please upgrade your plan." });

        // Fetch existing items to avoid duplicates
        var existingIds = new HashSet<Guid>(await _db.UserListItems
            .Where(i => i.ListId == listId)
            .Select(i => i.LeadProfileId)
            .ToListAsync());

        var added = 0;
        foreach (var idStr in req.LeadProfileIds)
        {
            if (!Guid.TryParse(idStr, out var leadId)) continue;
            if (existingIds.Contains(leadId)) continue;
            // Check credit per new contact added (not unlimited tenants)
            if (tenant.AvailableCredit != 999999 && tenant.AvailableCredit - added <= 0)
                break; // Stop when credits exhausted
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
            // Deduct credits (1 per new contact, skip for unlimited plans)
            if (tenant.AvailableCredit != 999999)
                tenant.AvailableCredit = Math.Max(0, tenant.AvailableCredit - added);
            await _db.SaveChangesAsync();
        }

        var skipped = req.LeadProfileIds.Count - added;
        return Ok(new { Added = added, Skipped = skipped, RemainingCredits = tenant.AvailableCredit });
    }

    // ── Record search activity ──────────────────────────────────────────────
    public record InsertSearchActivityRequest(string SearchType, string ParamsJson, int ResultCount);

    [HttpPost, Route("InsertSearchActivity")]
    public async Task<IActionResult> InsertSearchActivity([FromBody] InsertSearchActivityRequest req)
    {
        _db.Activities.Add(new Activity
        {
            Description = $"{req.SearchType} search — {req.ResultCount} results",
            EntityType = "Search",
            EntityId = "", // ephemeral — no target entity
            UserId = UserId,
            TenantId = TenantId,
            CreatedOnUtc = DateTime.UtcNow
        });
        await _db.SaveChangesAsync();
        return Ok(new { message = "Activity recorded." });
    }
}
