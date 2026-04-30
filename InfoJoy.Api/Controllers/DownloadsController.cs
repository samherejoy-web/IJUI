using InfoJoy.Api.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using System.Security.Claims;

namespace InfoJoy.Api.Controllers;

[ApiController]
[Route("")]
[Authorize]
public class DownloadsController : ControllerBase
{
    private readonly InfoJoyContext _db;

    public DownloadsController(InfoJoyContext db)
    {
        _db = db;
    }

    public record DeleteMyDownloadRequest(string MyDownloadsId);

    private string GetUserId() =>
        User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub") ?? "";

    private string GetTenantId() =>
        User.FindFirstValue("tenantId") ?? "";

    private string GetUserEmail() =>
        User.FindFirstValue(ClaimTypes.Email) ?? User.FindFirstValue(JwtRegisteredClaimNames.Email) ?? "";

    [HttpGet, Route("MydownloadsView")]
    public async Task<IActionResult> MydownloadsView()
    {
        var tenantId = GetTenantId();
        var userId = GetUserId();
        var userEmail = GetUserEmail();

        var downloads = await _db.Downloads
            .Where(d => d.TenantId == tenantId || d.CreatedBy == userId || d.CreatedBy == userEmail)
            .OrderByDescending(d => d.CreatedOnUtc)
            .ToListAsync();

        var contacts = downloads
            .Where(d => d.DownloadType == "Contact")
            .Select(d => new
            {
                MyDownloadsId = d.MyDownloadsId,
                DownloadName = d.DownloadName,
                DownloadCount = d.DownloadCount,
                DownloadType = d.DownloadType,
                CreatedOnUtc = d.CreatedOnUtc,
                Date = d.CreatedOnUtc.ToString("MMM dd, yyyy"),
                Time = d.CreatedOnUtc.ToString("HH:mm")
            })
            .ToList();

        var companies = downloads
            .Where(d => d.DownloadType == "Company")
            .Select(d => new
            {
                MyDownloadsId = d.MyDownloadsId,
                DownloadName = d.DownloadName,
                DownloadCount = d.DownloadCount,
                DownloadType = d.DownloadType,
                CreatedOnUtc = d.CreatedOnUtc,
                Date = d.CreatedOnUtc.ToString("MMM dd, yyyy"),
                Time = d.CreatedOnUtc.ToString("HH:mm")
            })
            .ToList();

        return Ok(new { contacts, companies });
    }

    [HttpPost, Route("DeleteMyDownload")]
    public async Task<IActionResult> DeleteMyDownload([FromBody] DeleteMyDownloadRequest req)
    {
        if (!Guid.TryParse(req.MyDownloadsId, out var downloadId))
            return BadRequest(new { success = false, message = "Invalid MyDownloadsId." });

        var tenantId = GetTenantId();
        var download = await _db.Downloads.FindAsync(downloadId);

        // Tenant isolation: only delete own-tenant records
        if (download == null || download.TenantId != tenantId)
            return NotFound(new { success = false, message = "Download record not found." });

        // Also clean up the export file on disk if present
        if (!string.IsNullOrEmpty(download.FilePath) && System.IO.File.Exists(download.FilePath))
        {
            try { System.IO.File.Delete(download.FilePath); }
            catch { /* best-effort — don't fail the delete request over a missing file */ }
        }

        _db.Downloads.Remove(download);
        await _db.SaveChangesAsync();

        return Ok(new { success = true });
    }
}
