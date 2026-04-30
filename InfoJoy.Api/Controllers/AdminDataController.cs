using InfoJoy.Api.Data;
using InfoJoy.Api.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Text.RegularExpressions;

namespace InfoJoy.Api.Controllers;

/// <summary>
/// SuperAdmin-only CRUD for the raw Contacts and Companies datasets.
/// Supports soft-delete, hard-delete (with cascade), bulk toggle, and stats.
/// </summary>
[ApiController]
[Route("")]
[Authorize(Roles = "SuperAdmin")]
public class AdminDataController : ControllerBase
{
    private readonly InfoJoyContext _db;

    public AdminDataController(InfoJoyContext db) => _db = db;

    private static readonly Regex EmailRegex =
        new(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    // ════════════════════════════════════════════════════════════════════════
    // STATS
    // ════════════════════════════════════════════════════════════════════════

    [HttpGet, Route("AdminDataStats")]
    public async Task<IActionResult> AdminDataStats()
    {
        var now     = DateTime.UtcNow;
        var week    = now.AddDays(-7);
        var month   = now.AddDays(-30);

        var contactTotal   = await _db.Contacts.CountAsync();
        var contactActive  = await _db.Contacts.CountAsync(c => c.IsActive);
        var contactWeek    = await _db.Contacts.CountAsync(c => c.CreatedOnUtc >= week);
        var contactMonth   = await _db.Contacts.CountAsync(c => c.CreatedOnUtc >= month);

        var companyTotal   = await _db.Companies.CountAsync();
        var companyActive  = await _db.Companies.CountAsync(c => c.IsActive);
        var companyWeek    = await _db.Companies.CountAsync(c => c.CreatedOnUtc >= week);
        var companyMonth   = await _db.Companies.CountAsync(c => c.CreatedOnUtc >= month);

        return Ok(new {
            Contacts = new {
                Total = contactTotal, Active = contactActive,
                Inactive = contactTotal - contactActive,
                AddedLast7Days = contactWeek, AddedLast30Days = contactMonth
            },
            Companies = new {
                Total = companyTotal, Active = companyActive,
                Inactive = companyTotal - companyActive,
                AddedLast7Days = companyWeek, AddedLast30Days = companyMonth
            }
        });
    }

    // ════════════════════════════════════════════════════════════════════════
    // CONTACTS
    // ════════════════════════════════════════════════════════════════════════

    [HttpGet, Route("AdminGetContacts")]
    public async Task<IActionResult> AdminGetContacts(
        [FromQuery] int    page     = 1,
        [FromQuery] int    pageSize = 25,
        [FromQuery] string? search  = null,
        [FromQuery] bool?  isActive = null)
    {
        pageSize = Math.Clamp(pageSize, 1, 100);
        page     = Math.Max(1, page);

        var query = _db.Contacts.Include(c => c.Company).AsNoTracking().AsQueryable();

        if (isActive.HasValue)
            query = query.Where(c => c.IsActive == isActive.Value);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.ToLower();
            query = query.Where(c =>
                c.FirstName.ToLower().Contains(s) ||
                c.LastName.ToLower().Contains(s)  ||
                c.Email.ToLower().Contains(s)      ||
                c.Title.ToLower().Contains(s)      ||
                (c.Company != null && c.Company.CompanyName.ToLower().Contains(s)));
        }

        var total = await query.CountAsync();
        var items = await query
            .OrderByDescending(c => c.CreatedOnUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(c => new {
                c.LeadProfileId, c.FirstName, c.LastName, c.Email,
                c.Title, c.SeniorityLevel, c.Department,
                c.DirectPhone, c.EmployeeLinkedIn, c.IsActive, c.CreatedOnUtc,
                CompanyId   = c.CompanyId,
                CompanyName = c.Company != null ? c.Company.CompanyName : "",
                Country     = c.Company != null ? c.Company.Country     : ""
            })
            .ToListAsync();

        return Ok(new { Items = items, Total = total, Page = page, PageSize = pageSize });
    }

    [HttpGet, Route("AdminGetContactById/{id:guid}")]
    public async Task<IActionResult> AdminGetContactById(Guid id)
    {
        var c = await _db.Contacts.Include(c => c.Company).AsNoTracking()
            .FirstOrDefaultAsync(c => c.LeadProfileId == id);
        if (c == null) return NotFound(new { message = "Contact not found." });
        return Ok(c);
    }

    public class UpsertContactRequest
    {
        public Guid?   LeadProfileId   { get; set; }
        public string  FirstName       { get; set; } = "";
        public string  LastName        { get; set; } = "";
        public string  Email           { get; set; } = "";
        public string  Title           { get; set; } = "";
        public string  SeniorityLevel  { get; set; } = "";
        public string  Department      { get; set; } = "";
        public string  DirectPhone     { get; set; } = "";
        public string  Extension       { get; set; } = "";
        public string  EmployeeLinkedIn { get; set; } = "";
        public string  Keywords        { get; set; } = "";
        public bool    IsActive        { get; set; } = true;
        // Company linking — provide either CompanyId or new company data
        public Guid?   CompanyId       { get; set; }
        public string? CompanyName     { get; set; }
        public string? CompanyURL      { get; set; }
        public string? Country         { get; set; }
        public string? City            { get; set; }
        public string? State           { get; set; }
    }

    [HttpPost, Route("AdminCreateContact")]
    public async Task<IActionResult> AdminCreateContact([FromBody] UpsertContactRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.FirstName) && string.IsNullOrWhiteSpace(req.LastName))
            return BadRequest(new { message = "At least one of FirstName or LastName is required." });

        if (!string.IsNullOrWhiteSpace(req.Email) && !EmailRegex.IsMatch(req.Email))
            return BadRequest(new { message = "Email format is invalid." });

        // Duplicate email check
        if (!string.IsNullOrWhiteSpace(req.Email))
        {
            var dup = await _db.Contacts.AnyAsync(c => c.Email.ToLower() == req.Email.ToLower());
            if (dup) return Conflict(new { message = "A contact with this email already exists." });
        }

        var companyId = await ResolveOrCreateCompany(req);

        var contact = new Contact {
            FirstName       = req.FirstName.Trim(),
            LastName        = req.LastName.Trim(),
            Email           = req.Email.Trim().ToLower(),
            Title           = req.Title.Trim(),
            SeniorityLevel  = req.SeniorityLevel.Trim(),
            Department      = req.Department.Trim(),
            DirectPhone     = req.DirectPhone.Trim(),
            Extension       = req.Extension.Trim(),
            EmployeeLinkedIn = req.EmployeeLinkedIn.Trim(),
            Keywords        = req.Keywords.Trim(),
            IsActive        = req.IsActive,
            CompanyId       = companyId,
            CreatedOnUtc    = DateTime.UtcNow
        };

        _db.Contacts.Add(contact);
        await _db.SaveChangesAsync();
        return Ok(new { contact.LeadProfileId, message = "Contact created." });
    }

    [HttpPut, Route("AdminUpdateContact")]
    public async Task<IActionResult> AdminUpdateContact([FromBody] UpsertContactRequest req)
    {
        if (!req.LeadProfileId.HasValue)
            return BadRequest(new { message = "LeadProfileId required for update." });

        var contact = await _db.Contacts.FindAsync(req.LeadProfileId.Value);
        if (contact == null) return NotFound(new { message = "Contact not found." });

        if (!string.IsNullOrWhiteSpace(req.Email) && !EmailRegex.IsMatch(req.Email))
            return BadRequest(new { message = "Email format is invalid." });

        // Email uniqueness (exclude self)
        if (!string.IsNullOrWhiteSpace(req.Email))
        {
            var dup = await _db.Contacts.AnyAsync(c =>
                c.Email.ToLower() == req.Email.ToLower() &&
                c.LeadProfileId   != req.LeadProfileId.Value);
            if (dup) return Conflict(new { message = "Another contact with this email already exists." });
        }

        if (!string.IsNullOrWhiteSpace(req.FirstName))      contact.FirstName        = req.FirstName.Trim();
        if (!string.IsNullOrWhiteSpace(req.LastName))       contact.LastName         = req.LastName.Trim();
        if (!string.IsNullOrWhiteSpace(req.Email))          contact.Email            = req.Email.Trim().ToLower();
        if (!string.IsNullOrWhiteSpace(req.Title))          contact.Title            = req.Title.Trim();
        if (!string.IsNullOrWhiteSpace(req.SeniorityLevel)) contact.SeniorityLevel   = req.SeniorityLevel.Trim();
        if (!string.IsNullOrWhiteSpace(req.Department))     contact.Department       = req.Department.Trim();
        if (!string.IsNullOrWhiteSpace(req.DirectPhone))    contact.DirectPhone      = req.DirectPhone.Trim();
        if (!string.IsNullOrWhiteSpace(req.Extension))      contact.Extension        = req.Extension.Trim();
        if (!string.IsNullOrWhiteSpace(req.EmployeeLinkedIn)) contact.EmployeeLinkedIn = req.EmployeeLinkedIn.Trim();
        if (!string.IsNullOrWhiteSpace(req.Keywords))       contact.Keywords         = req.Keywords.Trim();
        contact.IsActive = req.IsActive;

        if (req.CompanyId.HasValue)
            contact.CompanyId = req.CompanyId.Value;

        await _db.SaveChangesAsync();
        return Ok(new { message = "Contact updated." });
    }

    [HttpDelete, Route("AdminDeleteContact/{id:guid}")]
    public async Task<IActionResult> AdminDeleteContact(Guid id, [FromQuery] bool hard = false)
    {
        var contact = await _db.Contacts.FindAsync(id);
        if (contact == null) return NotFound(new { message = "Contact not found." });

        if (hard)
        {
            // Remove from lists first (cascade would handle it but being explicit)
            var listItems = _db.UserListItems.Where(i => i.LeadProfileId == id);
            _db.UserListItems.RemoveRange(listItems);
            _db.Contacts.Remove(contact);
        }
        else
        {
            contact.IsActive = false;
        }

        await _db.SaveChangesAsync();
        return Ok(new { message = hard ? "Contact permanently deleted." : "Contact deactivated." });
    }

    public record BulkToggleRequest(List<string> Ids, bool IsActive);

    [HttpPost, Route("AdminBulkToggleContacts")]
    public async Task<IActionResult> AdminBulkToggleContacts([FromBody] BulkToggleRequest req)
    {
        var guids = req.Ids
            .Select(id => Guid.TryParse(id, out var g) ? g : (Guid?)null)
            .Where(g => g.HasValue).Select(g => g!.Value).ToList();

        var contacts = await _db.Contacts.Where(c => guids.Contains(c.LeadProfileId)).ToListAsync();
        foreach (var c in contacts) c.IsActive = req.IsActive;
        await _db.SaveChangesAsync();

        return Ok(new { Updated = contacts.Count, IsActive = req.IsActive });
    }

    // ════════════════════════════════════════════════════════════════════════
    // COMPANIES
    // ════════════════════════════════════════════════════════════════════════

    [HttpGet, Route("AdminGetCompanies")]
    public async Task<IActionResult> AdminGetCompanies(
        [FromQuery] int    page     = 1,
        [FromQuery] int    pageSize = 25,
        [FromQuery] string? search  = null,
        [FromQuery] bool?  isActive = null)
    {
        pageSize = Math.Clamp(pageSize, 1, 100);
        page     = Math.Max(1, page);

        var query = _db.Companies.AsNoTracking().AsQueryable();

        if (isActive.HasValue)
            query = query.Where(c => c.IsActive == isActive.Value);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.ToLower();
            query = query.Where(c =>
                c.CompanyName.ToLower().Contains(s)   ||
                c.IndustryType.ToLower().Contains(s)  ||
                c.Country.ToLower().Contains(s)        ||
                c.CompanyURL.ToLower().Contains(s));
        }

        var total = await query.CountAsync();
        var items = await query
            .OrderByDescending(c => c.CreatedOnUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(c => new {
                c.CompanyId, c.CompanyName, c.CompanyURL, c.IndustryType,
                c.SubIndustry, c.Country, c.City, c.State, c.EmployeeSize,
                c.Revenue, c.IsActive, c.CreatedOnUtc,
                ContactCount = c.Contacts.Count(x => x.IsActive)
            })
            .ToListAsync();

        return Ok(new { Items = items, Total = total, Page = page, PageSize = pageSize });
    }

    [HttpGet, Route("AdminGetCompanyById/{id:guid}")]
    public async Task<IActionResult> AdminGetCompanyById(Guid id)
    {
        var c = await _db.Companies.Include(c => c.Contacts).AsNoTracking()
            .FirstOrDefaultAsync(c => c.CompanyId == id);
        if (c == null) return NotFound(new { message = "Company not found." });
        return Ok(new {
            c.CompanyId, c.CompanyName, c.CompanyURL, c.Address, c.City, c.State,
            c.Country, c.ZipCode, c.Phone, c.EmployeeSize, c.Revenue,
            c.IndustryType, c.SubIndustry, c.Technology, c.About,
            c.CompanyLinkedin, c.SIC_code, c.IsActive, c.CreatedOnUtc,
            ContactCount = c.Contacts.Count
        });
    }

    public class UpsertCompanyRequest
    {
        public Guid?   CompanyId      { get; set; }
        public string  CompanyName    { get; set; } = "";
        public string  CompanyURL     { get; set; } = "";
        public string  Address        { get; set; } = "";
        public string  City           { get; set; } = "";
        public string  State          { get; set; } = "";
        public string  Country        { get; set; } = "";
        public string  ZipCode        { get; set; } = "";
        public string  Phone          { get; set; } = "";
        public string  EmployeeSize   { get; set; } = "";
        public string  Revenue        { get; set; } = "";
        public string  IndustryType   { get; set; } = "";
        public string  SubIndustry    { get; set; } = "";
        public string  Technology     { get; set; } = "";
        public string  About          { get; set; } = "";
        public string  CompanyLinkedin { get; set; } = "";
        public string  SIC_code       { get; set; } = "";
        public bool    IsActive       { get; set; } = true;
    }

    [HttpPost, Route("AdminCreateCompany")]
    public async Task<IActionResult> AdminCreateCompany([FromBody] UpsertCompanyRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.CompanyName))
            return BadRequest(new { message = "CompanyName is required." });

        var dup = await _db.Companies.AnyAsync(c =>
            c.CompanyName.ToLower() == req.CompanyName.ToLower());
        if (dup) return Conflict(new { message = "A company with this name already exists." });

        var company = MapCompany(new Company(), req);
        _db.Companies.Add(company);
        await _db.SaveChangesAsync();
        return Ok(new { company.CompanyId, message = "Company created." });
    }

    [HttpPut, Route("AdminUpdateCompany")]
    public async Task<IActionResult> AdminUpdateCompany([FromBody] UpsertCompanyRequest req)
    {
        if (!req.CompanyId.HasValue)
            return BadRequest(new { message = "CompanyId required for update." });

        var company = await _db.Companies.FindAsync(req.CompanyId.Value);
        if (company == null) return NotFound(new { message = "Company not found." });

        if (!string.IsNullOrWhiteSpace(req.CompanyName) &&
            req.CompanyName.ToLower() != company.CompanyName.ToLower())
        {
            var dup = await _db.Companies.AnyAsync(c =>
                c.CompanyName.ToLower() == req.CompanyName.ToLower() &&
                c.CompanyId             != req.CompanyId.Value);
            if (dup) return Conflict(new { message = "Another company with this name already exists." });
        }

        MapCompany(company, req);
        await _db.SaveChangesAsync();
        return Ok(new { message = "Company updated." });
    }

    [HttpDelete, Route("AdminDeleteCompany/{id:guid}")]
    public async Task<IActionResult> AdminDeleteCompany(Guid id,
        [FromQuery] bool hard = false, [FromQuery] bool cascade = false)
    {
        var company = await _db.Companies.Include(c => c.Contacts).FirstOrDefaultAsync(c => c.CompanyId == id);
        if (company == null) return NotFound(new { message = "Company not found." });

        if (hard)
        {
            if (cascade)
            {
                // Hard delete contacts too
                _db.Contacts.RemoveRange(company.Contacts);
            }
            else if (company.Contacts.Any())
            {
                return Conflict(new {
                    message = $"Company has {company.Contacts.Count} contacts. Use ?cascade=true to delete all or deactivate instead."
                });
            }
            _db.Companies.Remove(company);
        }
        else
        {
            company.IsActive = false;
            foreach (var c in company.Contacts) c.IsActive = false;
        }

        await _db.SaveChangesAsync();
        return Ok(new { message = hard ? "Company permanently deleted." : "Company and its contacts deactivated." });
    }

    [HttpPost, Route("AdminBulkToggleCompanies")]
    public async Task<IActionResult> AdminBulkToggleCompanies([FromBody] BulkToggleRequest req)
    {
        var guids = req.Ids
            .Select(id => Guid.TryParse(id, out var g) ? g : (Guid?)null)
            .Where(g => g.HasValue).Select(g => g!.Value).ToList();

        var companies = await _db.Companies.Where(c => guids.Contains(c.CompanyId)).ToListAsync();
        foreach (var c in companies) c.IsActive = req.IsActive;
        await _db.SaveChangesAsync();

        return Ok(new { Updated = companies.Count, IsActive = req.IsActive });
    }

    // ── Private helpers ───────────────────────────────────────────────────────

    private async Task<Guid> ResolveOrCreateCompany(UpsertContactRequest req)
    {
        if (req.CompanyId.HasValue) return req.CompanyId.Value;

        if (!string.IsNullOrWhiteSpace(req.CompanyURL))
        {
            var byUrl = await _db.Companies.FirstOrDefaultAsync(c =>
                c.CompanyURL.ToLower() == req.CompanyURL!.ToLower());
            if (byUrl != null) return byUrl.CompanyId;
        }

        if (!string.IsNullOrWhiteSpace(req.CompanyName))
        {
            var byName = await _db.Companies.FirstOrDefaultAsync(c =>
                c.CompanyName.ToLower() == req.CompanyName!.ToLower());
            if (byName != null) return byName.CompanyId;

            var newCo = new Company {
                CompanyName = req.CompanyName!.Trim(),
                CompanyURL  = req.CompanyURL?.Trim() ?? "",
                Country     = req.Country?.Trim()    ?? "",
                City        = req.City?.Trim()        ?? "",
                State       = req.State?.Trim()       ?? ""
            };
            _db.Companies.Add(newCo);
            await _db.SaveChangesAsync();
            return newCo.CompanyId;
        }

        // Default: link to first company or create placeholder
        var first = await _db.Companies.OrderBy(c => c.CreatedOnUtc).FirstOrDefaultAsync();
        return first?.CompanyId ?? Guid.Empty;
    }

    private static Company MapCompany(Company target, UpsertCompanyRequest req)
    {
        if (!string.IsNullOrWhiteSpace(req.CompanyName))    target.CompanyName     = req.CompanyName.Trim();
        if (!string.IsNullOrWhiteSpace(req.CompanyURL))     target.CompanyURL      = req.CompanyURL.Trim();
        if (!string.IsNullOrWhiteSpace(req.Address))        target.Address         = req.Address.Trim();
        if (!string.IsNullOrWhiteSpace(req.City))           target.City            = req.City.Trim();
        if (!string.IsNullOrWhiteSpace(req.State))          target.State           = req.State.Trim();
        if (!string.IsNullOrWhiteSpace(req.Country))        target.Country         = req.Country.Trim();
        if (!string.IsNullOrWhiteSpace(req.ZipCode))        target.ZipCode         = req.ZipCode.Trim();
        if (!string.IsNullOrWhiteSpace(req.Phone))          target.Phone           = req.Phone.Trim();
        if (!string.IsNullOrWhiteSpace(req.EmployeeSize))   target.EmployeeSize    = req.EmployeeSize.Trim();
        if (!string.IsNullOrWhiteSpace(req.Revenue))        target.Revenue         = req.Revenue.Trim();
        if (!string.IsNullOrWhiteSpace(req.IndustryType))   target.IndustryType    = req.IndustryType.Trim();
        if (!string.IsNullOrWhiteSpace(req.SubIndustry))    target.SubIndustry     = req.SubIndustry.Trim();
        if (!string.IsNullOrWhiteSpace(req.Technology))     target.Technology      = req.Technology.Trim();
        if (!string.IsNullOrWhiteSpace(req.About))          target.About           = req.About.Trim();
        if (!string.IsNullOrWhiteSpace(req.CompanyLinkedin)) target.CompanyLinkedin = req.CompanyLinkedin.Trim();
        if (!string.IsNullOrWhiteSpace(req.SIC_code))       target.SIC_code        = req.SIC_code.Trim();
        target.IsActive = req.IsActive;
        return target;
    }
}
