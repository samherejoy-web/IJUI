using InfoJoy.Api.Data;
using InfoJoy.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace InfoJoy.Api.Controllers;

[ApiController]
[Route("")]
[Authorize]
public class AnalyticsController : ControllerBase
{
    private readonly InfoJoyContext _db;
    private readonly IRedisService _redis;
    private readonly ILogger<AnalyticsController> _logger;

    public AnalyticsController(InfoJoyContext db, IRedisService redis, ILogger<AnalyticsController> logger)
    {
        _db = db;
        _redis = redis;
        _logger = logger;
    }

    private string TenantId => User.FindFirstValue("tenantId") ?? "";

    [HttpGet, Route("GetSearchAnalytics")]
    public async Task<IActionResult> GetSearchAnalytics([FromQuery] int days = 30)
    {
        days = Math.Clamp(days, 7, 90);
        var cacheKey = $"analytics:search:{TenantId}:{days}";
        var cached = await _redis.GetAsync<object>(cacheKey);
        if (cached != null) return Ok(cached);

        var since = DateTime.UtcNow.AddDays(-days);
        var activities = await _db.Activities.AsNoTracking()
            .Where(a => a.TenantId == TenantId && a.CreatedOnUtc >= since && a.EntityType == "Search")
            .GroupBy(a => a.CreatedOnUtc.Date)
            .Select(g => new { Date = g.Key, Count = g.Count() })
            .OrderBy(x => x.Date)
            .ToListAsync();

        var result = new { SearchTrend = activities, Days = days };
        await _redis.SetAsync(cacheKey, result, TimeSpan.FromMinutes(15));
        return Ok(result);
    }

    [HttpGet, Route("GetDownloadAnalytics")]
    public async Task<IActionResult> GetDownloadAnalytics([FromQuery] int days = 30)
    {
        days = Math.Clamp(days, 7, 90);
        var cacheKey = $"analytics:downloads:{TenantId}:{days}";
        var cached = await _redis.GetAsync<object>(cacheKey);
        if (cached != null) return Ok(cached);

        var since = DateTime.UtcNow.AddDays(-days);
        var data = await _db.Downloads.AsNoTracking()
            .Where(d => d.TenantId == TenantId && d.CreatedOnUtc >= since)
            .GroupBy(d => d.CreatedOnUtc.Date)
            .Select(g => new { Date = g.Key, Count = g.Count(), Records = g.Sum(d => d.TotalRecords) })
            .OrderBy(x => x.Date)
            .ToListAsync();

        var result = new { DownloadHeatmap = data, Days = days };
        await _redis.SetAsync(cacheKey, result, TimeSpan.FromMinutes(15));
        return Ok(result);
    }

    [HttpGet, Route("GetContactGrowth")]
    public async Task<IActionResult> GetContactGrowth([FromQuery] int days = 90)
    {
        days = Math.Clamp(days, 7, 365);
        var cacheKey = $"analytics:contact-growth:{days}";
        var cached = await _redis.GetAsync<object>(cacheKey);
        if (cached != null) return Ok(cached);

        var since = DateTime.UtcNow.AddDays(-days);
        var total = await _db.Contacts.CountAsync(c => c.IsActive);
        // Approximate trend using fixed intervals
        var result = new { TotalContacts = total, Days = days };
        await _redis.SetAsync(cacheKey, result, TimeSpan.FromHours(1));
        return Ok(result);
    }

    [HttpGet, Route("GetTopIndustries")]
    public async Task<IActionResult> GetTopIndustries([FromQuery] int limit = 10)
    {
        limit = Math.Clamp(limit, 5, 50);
        var cacheKey = $"analytics:top-industries:{limit}";
        var cached = await _redis.GetAsync<object>(cacheKey);
        if (cached != null) return Ok(cached);

        var industries = await _db.Companies.AsNoTracking()
            .Where(c => c.IsActive && !string.IsNullOrEmpty(c.IndustryType))
            .GroupBy(c => c.IndustryType)
            .Select(g => new { Industry = g.Key, Count = g.Count() })
            .OrderByDescending(x => x.Count)
            .Take(limit)
            .ToListAsync();

        var result = new { Industries = industries };
        await _redis.SetAsync(cacheKey, result, TimeSpan.FromHours(1));
        return Ok(result);
    }

    [HttpGet, Route("GetUserActivitySummary")]
    public async Task<IActionResult> GetUserActivitySummary()
    {
        var since = DateTime.UtcNow.AddDays(-30);
        var summary = await _db.Activities.AsNoTracking()
            .Where(a => a.TenantId == TenantId && a.CreatedOnUtc >= since)
            .GroupBy(a => a.UserId)
            .Select(g => new { UserId = g.Key, ActionCount = g.Count(), LastActive = g.Max(a => a.CreatedOnUtc) })
            .OrderByDescending(x => x.ActionCount)
            .ToListAsync();

        return Ok(new { Summary = summary, Period = "Last 30 days" });
    }
}
