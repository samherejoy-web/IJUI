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
public class ActivityController : ControllerBase
{
    private readonly InfoJoyContext _db;

    public ActivityController(InfoJoyContext db) => _db = db;

    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
    private string TenantId => User.FindFirstValue("tenantId") ?? "";

    public record InsertActivityRequest(string Description, string EntityId, string EntityType);

    [HttpPost, Route("InsertActivity")]
    public async Task<IActionResult> InsertActivity([FromBody] InsertActivityRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Description))
            return BadRequest(new { message = "Description is required." });

        _db.Activities.Add(new Activity
        {
            Description = req.Description.Trim(),
            EntityId = req.EntityId ?? "",
            EntityType = req.EntityType ?? "",
            UserId = UserId,
            TenantId = TenantId
        });
        await _db.SaveChangesAsync();
        return Ok(new { message = "Activity recorded." });
    }

    [HttpGet, Route("GetActivityFeed")]
    public async Task<IActionResult> GetActivityFeed([FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        pageSize = Math.Clamp(pageSize, 1, 100);
        page = Math.Max(1, page);

        var total = await _db.Activities.CountAsync(a => a.TenantId == TenantId);
        var feed = await _db.Activities.AsNoTracking()
            .Where(a => a.TenantId == TenantId)
            .OrderByDescending(a => a.CreatedOnUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(a => new {
                a.Id, a.Description, a.EntityId, a.EntityType, a.UserId, a.CreatedOnUtc
            })
            .ToListAsync();

        return Ok(new { Activities = feed, Total = total, Page = page, PageSize = pageSize });
    }
}
