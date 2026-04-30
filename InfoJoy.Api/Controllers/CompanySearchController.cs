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
public class CompanySearchController : ControllerBase
{
    private readonly InfoJoyContext _db;

    public CompanySearchController(InfoJoyContext db)
    {
        _db = db;
    }

    private string TenantId => User.FindFirstValue("tenantId") ?? "";

    private static readonly string[] EmployeeSizeRanges = ["1-10", "11-50", "51-200", "201-500", "501-1000", "1001-5000", "5001-10000", "10000+"];
    private static readonly string[] RevenueRanges = ["$1M-$10M", "$10M-$50M", "$50M-$100M", "$100M-$500M", "$500M-$1B", "$1B+"];

    public class AccountSearchRequest
    {
        public List<string> CompanyName { get; set; } = [];
        public string CompanyUrl { get; set; } = "";
        public List<string> IndustryType { get; set; } = [];
        public List<string> SubIndustry { get; set; } = [];
        public List<string> EmployeeSize { get; set; } = [];
        public List<string> Revenue { get; set; } = [];
        public List<string> Country { get; set; } = [];
        public List<string> State { get; set; } = [];
        public List<string> City { get; set; } = [];
        public List<string> Technology { get; set; } = [];
        public List<string> SicCode { get; set; } = [];
        public string Keyword { get; set; } = "";
        public List<string> ZipCode { get; set; } = [];
        public int PageNumber { get; set; } = 1;
        public int RowsPerPage { get; set; } = 25;
    }

    [HttpPost, Route("SearchView_Account")]
    public async Task<IActionResult> SearchView_Account()
    {
        var industries = await _db.Companies
            .Where(c => c.IndustryType != "")
            .Select(c => c.IndustryType)
            .Distinct()
            .OrderBy(x => x)
            .ToListAsync();

        var countries = await _db.Companies
            .Where(c => c.Country != "")
            .Select(c => c.Country)
            .Distinct()
            .OrderBy(x => x)
            .ToListAsync();

        var subIndustries = await _db.Companies
            .Where(c => c.SubIndustry != "")
            .Select(c => c.SubIndustry)
            .Distinct()
            .OrderBy(x => x)
            .ToListAsync();

        var states = await _db.Companies
            .Where(c => c.State != "")
            .Select(c => c.State)
            .Distinct()
            .OrderBy(x => x)
            .ToListAsync();

        return Ok(new
        {
            headers = Array.Empty<object>(),
            SearchCount = 0,
            IndustryList = industries,
            CountryList = countries,
            EmployeesSizeRange = EmployeeSizeRanges,
            RevenueRange = RevenueRanges,
            SubIndustryList = subIndustries,
            TechnologyList = Array.Empty<string>(),
            StateList = states
        });
    }

    [HttpPost, Route("GetAccountsSearch")]
    public async Task<IActionResult> GetAccountsSearch([FromBody] AccountSearchRequest req)
    {
        var query = _db.Companies
            .Where(c => c.IsActive)
            .AsQueryable();

        if (req.CompanyName.Count > 0)
            query = query.Where(c => req.CompanyName.Any(n => c.CompanyName.ToLower().Contains(n.ToLower())));

        if (!string.IsNullOrWhiteSpace(req.CompanyUrl))
            query = query.Where(c => c.CompanyURL.ToLower().Contains(req.CompanyUrl.ToLower()));

        if (req.IndustryType.Count > 0)
            query = query.Where(c => req.IndustryType.Contains(c.IndustryType));

        if (req.SubIndustry.Count > 0)
            query = query.Where(c => req.SubIndustry.Contains(c.SubIndustry));

        if (req.EmployeeSize.Count > 0)
            query = query.Where(c => req.EmployeeSize.Contains(c.EmployeeSize));

        if (req.Revenue.Count > 0)
            query = query.Where(c => req.Revenue.Contains(c.Revenue));

        if (req.Country.Count > 0)
            query = query.Where(c => req.Country.Contains(c.Country));

        if (req.State.Count > 0)
            query = query.Where(c => req.State.Contains(c.State));

        if (req.City.Count > 0)
            query = query.Where(c => req.City.Contains(c.City));

        if (req.Technology.Count > 0)
            query = query.Where(c => req.Technology.Any(t => c.Technology.ToLower().Contains(t.ToLower())));

        if (req.SicCode.Count > 0)
            query = query.Where(c => req.SicCode.Contains(c.SIC_code));

        if (req.ZipCode.Count > 0)
            query = query.Where(c => req.ZipCode.Contains(c.ZipCode));

        if (!string.IsNullOrWhiteSpace(req.Keyword))
        {
            var kw = req.Keyword.ToLower();
            query = query.Where(c =>
                c.CompanyName.ToLower().Contains(kw) ||
                c.City.ToLower().Contains(kw) ||
                c.IndustryType.ToLower().Contains(kw) ||
                c.SubIndustry.ToLower().Contains(kw) ||
                c.About.ToLower().Contains(kw));
        }

        var totalCount = await query.CountAsync();

        var pageSize = req.RowsPerPage > 0 ? req.RowsPerPage : 25;
        var page = req.PageNumber > 0 ? req.PageNumber : 1;

        var companies = await query
            .OrderBy(c => c.CompanyName)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(c => new
            {
                CompanyID = c.CompanyId,
                c.CompanyName,
                c.CompanyURL,
                c.City,
                c.State,
                c.Country,
                c.Phone,
                c.EmployeeSize,
                c.Revenue,
                c.IndustryType,
                c.SubIndustry,
                c.Technology,
                c.CompanyLinkedin,
                c.CompanyFacebook,
                Companytwitter = c.CompanyTwitter,
                SIC_code = c.SIC_code,
                c.About,
                c.ZipCode,
                c.Address,
                SearchCount = totalCount,
                IsChecked = false
            })
            .ToListAsync();

        return Ok(new
        {
            headers = companies,
            SearchCount = totalCount,
            IndustryList = Array.Empty<string>(),
            CountryList = Array.Empty<string>(),
            EmployeesSizeRange = Array.Empty<string>(),
            RevenueRange = Array.Empty<string>()
        });
    }

    // ── Sorted company search ───────────────────────────────────────────────
    public class AccountSearchSortedRequest : AccountSearchRequest
    {
        public string SortColumn { get; set; } = "CompanyName";
        public string SortDir { get; set; } = "asc";
    }

    [HttpPost, Route("GetAccountsSearchSorted")]
    public async Task<IActionResult> GetAccountsSearchSorted([FromBody] AccountSearchSortedRequest req)
    {
        var query = _db.Companies.Where(c => c.IsActive).AsQueryable();

        if (req.CompanyName.Count > 0)
            query = query.Where(c => req.CompanyName.Any(n => c.CompanyName.ToLower().Contains(n.ToLower())));
        if (!string.IsNullOrWhiteSpace(req.CompanyUrl))
            query = query.Where(c => c.CompanyURL.ToLower().Contains(req.CompanyUrl.ToLower()));
        if (req.IndustryType.Count > 0)
            query = query.Where(c => req.IndustryType.Contains(c.IndustryType));
        if (req.SubIndustry.Count > 0)
            query = query.Where(c => req.SubIndustry.Contains(c.SubIndustry));
        if (req.EmployeeSize.Count > 0)
            query = query.Where(c => req.EmployeeSize.Contains(c.EmployeeSize));
        if (req.Revenue.Count > 0)
            query = query.Where(c => req.Revenue.Contains(c.Revenue));
        if (req.Country.Count > 0)
            query = query.Where(c => req.Country.Contains(c.Country));
        if (req.State.Count > 0)
            query = query.Where(c => req.State.Contains(c.State));
        if (req.City.Count > 0)
            query = query.Where(c => req.City.Contains(c.City));
        if (req.Technology.Count > 0)
            query = query.Where(c => req.Technology.Any(t => c.Technology.ToLower().Contains(t.ToLower())));
        if (req.SicCode.Count > 0)
            query = query.Where(c => req.SicCode.Contains(c.SIC_code));
        if (req.ZipCode.Count > 0)
            query = query.Where(c => req.ZipCode.Contains(c.ZipCode));
        if (!string.IsNullOrWhiteSpace(req.Keyword))
        {
            var kw = req.Keyword.ToLower();
            query = query.Where(c =>
                c.CompanyName.ToLower().Contains(kw) || c.City.ToLower().Contains(kw) ||
                c.IndustryType.ToLower().Contains(kw) || c.SubIndustry.ToLower().Contains(kw) ||
                c.About.ToLower().Contains(kw));
        }

        var totalCount = await query.CountAsync();
        var pageSize = req.RowsPerPage > 0 ? req.RowsPerPage : 25;
        var page = req.PageNumber > 0 ? req.PageNumber : 1;
        bool desc = req.SortDir.Equals("desc", StringComparison.OrdinalIgnoreCase);

        IOrderedQueryable<Entities.Company> ordered = req.SortColumn.ToLower() switch
        {
            "country"      => desc ? query.OrderByDescending(c => c.Country)      : query.OrderBy(c => c.Country),
            "state"        => desc ? query.OrderByDescending(c => c.State)        : query.OrderBy(c => c.State),
            "city"         => desc ? query.OrderByDescending(c => c.City)         : query.OrderBy(c => c.City),
            "industrytype" => desc ? query.OrderByDescending(c => c.IndustryType) : query.OrderBy(c => c.IndustryType),
            "employeesize" => desc ? query.OrderByDescending(c => c.EmployeeSize) : query.OrderBy(c => c.EmployeeSize),
            "revenue"      => desc ? query.OrderByDescending(c => c.Revenue)      : query.OrderBy(c => c.Revenue),
            _              => desc ? query.OrderByDescending(c => c.CompanyName)  : query.OrderBy(c => c.CompanyName),
        };

        var companies = await ordered
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(c => new
            {
                CompanyID = c.CompanyId, c.CompanyName, c.CompanyURL, c.City, c.State,
                c.Country, c.Phone, c.EmployeeSize, c.Revenue, c.IndustryType, c.SubIndustry,
                c.Technology, c.CompanyLinkedin, c.CompanyFacebook,
                Companytwitter = c.CompanyTwitter, SIC_code = c.SIC_code,
                c.About, c.ZipCode, c.Address,
                SearchCount = totalCount, IsChecked = false
            })
            .ToListAsync();

        return Ok(new
        {
            headers = companies,
            SearchCount = totalCount,
            PaginationStr = $"Page {page} of {(int)Math.Ceiling((double)totalCount / pageSize)}",
            SortColumn = req.SortColumn,
            SortDir = req.SortDir
        });
    }

    // ── Bulk add companies to a list ────────────────────────────────────────
    public record BulkAddCompaniesToListRequest(string ListId, List<string> CompanyIds);

    [HttpPost, Route("BulkAddCompaniesToList")]
    public async Task<IActionResult> BulkAddCompaniesToList([FromBody] BulkAddCompaniesToListRequest req)
    {
        if (!Guid.TryParse(req.ListId, out var listId))
            return BadRequest(new { message = "Invalid ListId." });

        var list = await _db.UserLists.FindAsync(listId);
        if (list == null || list.TenantId != TenantId || list.IsLeadList)
            return NotFound(new { message = "Company list not found." });

        if (req.CompanyIds == null || req.CompanyIds.Count == 0)
            return BadRequest(new { message = "CompanyIds required." });

        // ── Credit check ────────────────────────────────────────────────────
        var tenant = await _db.Tenants.FirstOrDefaultAsync(t => t.TenantId == TenantId);
        if (tenant == null)
            return BadRequest(new { message = "Tenant not found." });

        if (tenant.AvailableCredit <= 0)
            return StatusCode(402, new { message = "Insufficient credits. Please upgrade your plan." });

        // UserListItems stores LeadProfileId — for company lists we store CompanyId as the entity id
        var existingIds = new HashSet<Guid>(await _db.UserListItems
            .Where(i => i.ListId == listId)
            .Select(i => i.LeadProfileId)
            .ToListAsync());

        var added = 0;
        foreach (var idStr in req.CompanyIds)
        {
            if (!Guid.TryParse(idStr, out var companyId)) continue;
            if (existingIds.Contains(companyId)) continue;
            if (tenant.AvailableCredit != 999999 && tenant.AvailableCredit - added <= 0)
                break;
            existingIds.Add(companyId);
            _db.UserListItems.Add(new UserListItem
            {
                ItemId = Guid.NewGuid(),
                ListId = listId,
                LeadProfileId = companyId, // reuse field for company id
                AddedOnUtc = DateTime.UtcNow
            });
            added++;
        }

        if (added > 0)
        {
            list.RecordCount = existingIds.Count;
            if (tenant.AvailableCredit != 999999)
                tenant.AvailableCredit = Math.Max(0, tenant.AvailableCredit - added);
            await _db.SaveChangesAsync();
        }

        return Ok(new { Added = added, Skipped = req.CompanyIds.Count - added, RemainingCredits = tenant.AvailableCredit });
    }
}
