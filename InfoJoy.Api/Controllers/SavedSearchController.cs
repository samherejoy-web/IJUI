using InfoJoy.Api.Data;
using InfoJoy.Api.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using System.Text.Json;

namespace InfoJoy.Api.Controllers;

[ApiController]
[Route("")]
[Authorize]
public class SavedSearchController : ControllerBase
{
    private readonly InfoJoyContext _db;

    public SavedSearchController(InfoJoyContext db) => _db = db;

    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
    private string TenantId => User.FindFirstValue("tenantId") ?? "";

    public record SaveSearchRequest(string Name, string SearchType, string ParamsJson);
    public record RenameSearchRequest(Guid SearchId, string NewName);
    public record DeleteSearchRequest(Guid SearchId);

    [HttpGet, Route("GetSavedSearches")]
    public async Task<IActionResult> GetSavedSearches([FromQuery] string? type)
    {
        var query = _db.SavedSearches.AsNoTracking()
            .Where(s => s.UserId == UserId);

        if (!string.IsNullOrWhiteSpace(type))
            query = query.Where(s => s.SearchType == type);

        var searches = await query
            .OrderByDescending(s => s.UpdatedOnUtc)
            .Select(s => new {
                s.Id, s.Name, s.SearchType, s.ParamsJson, s.CreatedOnUtc, s.UpdatedOnUtc
            })
            .ToListAsync();

        return Ok(new { Searches = searches, Count = searches.Count });
    }

    [HttpPost, Route("SaveSearch")]
    public async Task<IActionResult> SaveSearch([FromBody] SaveSearchRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Name))
            return BadRequest(new { message = "Search name is required." });

        if (req.SearchType != "Contact" && req.SearchType != "Company")
            return BadRequest(new { message = "SearchType must be Contact or Company." });

        // Validate ParamsJson is valid JSON
        try { JsonDocument.Parse(req.ParamsJson); }
        catch { return BadRequest(new { message = "ParamsJson must be valid JSON." }); }

        var search = new SavedSearch
        {
            Name = req.Name.Trim(),
            SearchType = req.SearchType,
            ParamsJson = req.ParamsJson,
            UserId = UserId,
            TenantId = TenantId
        };
        _db.SavedSearches.Add(search);
        await _db.SaveChangesAsync();

        return Ok(new { search.Id, search.Name, search.SearchType, search.CreatedOnUtc });
    }

    [HttpPut, Route("RenameSearch")]
    public async Task<IActionResult> RenameSearch([FromBody] RenameSearchRequest req)
    {
        var search = await _db.SavedSearches.FindAsync(req.SearchId);
        if (search == null || search.UserId != UserId)
            return NotFound(new { message = "Saved search not found." });

        if (string.IsNullOrWhiteSpace(req.NewName))
            return BadRequest(new { message = "Name cannot be empty." });

        search.Name = req.NewName.Trim();
        search.UpdatedOnUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        return Ok(new { search.Id, search.Name });
    }

    [HttpDelete, Route("DeleteSavedSearch")]
    public async Task<IActionResult> DeleteSavedSearch([FromQuery] Guid searchId)
    {
        var search = await _db.SavedSearches.FindAsync(searchId);
        if (search == null || search.UserId != UserId)
            return NotFound(new { message = "Saved search not found." });

        _db.SavedSearches.Remove(search);
        await _db.SaveChangesAsync();

        return Ok(new { message = "Saved search deleted." });
    }
}
