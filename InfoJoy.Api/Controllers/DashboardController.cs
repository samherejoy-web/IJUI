using InfoJoy.Api.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace InfoJoy.Api.Controllers;

[ApiController]
[Route("")]
[Authorize]
public class DashboardController : ControllerBase
{
    private readonly InfoJoyContext _db;

    public DashboardController(InfoJoyContext db)
    {
        _db = db;
    }

    public record TenantDashboardRequest(string TenantID);
    public record UserDashboardRequest(string UserID);

    [HttpPost, Route("TenantDashboardView")]
    public async Task<IActionResult> TenantDashboardView([FromBody] TenantDashboardRequest req)
    {
        var thirtyDaysAgo = DateTime.UtcNow.AddDays(-30);

        var totalAccounts = await _db.Companies.CountAsync(c => c.IsActive);
        var totalContacts = await _db.Contacts.CountAsync(c => c.IsActive);
        var recentAccounts = await _db.Companies.CountAsync(c => c.IsActive && c.CreatedOnUtc >= thirtyDaysAgo);
        var recentContacts = await _db.Contacts.CountAsync(c => c.IsActive && c.CreatedOnUtc >= thirtyDaysAgo);

        return Ok(new
        {
            TotalCountAccounts = totalAccounts,
            TotalCountContacts = totalContacts,
            RecentCountAccounts = recentAccounts,
            RecentCountContacts = recentContacts
        });
    }

    [HttpPost, Route("UserDashboardView")]
    public async Task<IActionResult> UserDashboardView([FromBody] UserDashboardRequest req)
    {
        var now = DateTime.UtcNow;
        var startOfMonth = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);

        // Match by userId, email, or tenantId to accommodate different CreatedBy formats
        var userEmail = User.FindFirstValue(ClaimTypes.Email) ?? "";
        var tenantId = User.FindFirstValue("tenantId") ?? "";
        var userDownloads = _db.Downloads
            .Where(d => d.CreatedBy == req.UserID || d.CreatedBy == userEmail || d.TenantId == tenantId);

        var monthlyContacts = await userDownloads
            .Where(d => d.DownloadType == "Contact" && d.CreatedOnUtc >= startOfMonth)
            .SumAsync(d => (int?)d.DownloadCount) ?? 0;

        var monthlyAccounts = await userDownloads
            .Where(d => d.DownloadType == "Company" && d.CreatedOnUtc >= startOfMonth)
            .SumAsync(d => (int?)d.DownloadCount) ?? 0;

        var totalContacts = await userDownloads
            .Where(d => d.DownloadType == "Contact")
            .SumAsync(d => (int?)d.DownloadCount) ?? 0;

        var totalAccounts = await userDownloads
            .Where(d => d.DownloadType == "Company")
            .SumAsync(d => (int?)d.DownloadCount) ?? 0;

        return Ok(new
        {
            MonthlyContactsDownload = monthlyContacts,
            MonthlyAccountsDownload = monthlyAccounts,
            TotalContactsDownload = totalContacts,
            TotalAccountsDownload = totalAccounts
        });
    }
}
