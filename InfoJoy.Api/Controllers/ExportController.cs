using InfoJoy.Api.Data;
using InfoJoy.Api.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using System.Text;
using System.Text.Json;

namespace InfoJoy.Api.Controllers;

[ApiController]
[Route("")]
[Authorize]
public class ExportController : ControllerBase
{
    private readonly InfoJoyContext _db;
    private readonly IWebHostEnvironment _env;
    private readonly ILogger<ExportController> _logger;
    private readonly IServiceScopeFactory _scopeFactory;

    public ExportController(InfoJoyContext db, IWebHostEnvironment env, ILogger<ExportController> logger, IServiceScopeFactory scopeFactory)
    {
        _db = db;
        _env = env;
        _logger = logger;
        _scopeFactory = scopeFactory;
    }

    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
    private string TenantId => User.FindFirstValue("tenantId") ?? "";

    public record ExportRequest(string FilterParamsJson);

    [HttpPost, Route("ExportContacts")]
    public async Task<IActionResult> ExportContacts([FromBody] ExportRequest req)
    {
        var download = new Download
        {
            DownloadName = $"Contacts_Export_{DateTime.UtcNow:yyyyMMddHHmmss}.csv",
            DownloadType = "Contact",
            ExportStatus = "Queued",
            FilterParamsJson = req.FilterParamsJson ?? "{}",
            CreatedBy = UserId,
            TenantId = TenantId,
            ExpiresOnUtc = DateTime.UtcNow.AddHours(24)
        };
        _db.Downloads.Add(download);
        await _db.SaveChangesAsync();

        // Queue background processing — capture scope factory, NOT HttpContext
        _ = Task.Run(() => ProcessExportAsync(download.MyDownloadsId, "Contact", _scopeFactory, _env, _logger));

        return Ok(new { JobId = download.MyDownloadsId, Status = "Queued" });
    }

    [HttpPost, Route("ExportCompanies")]
    public async Task<IActionResult> ExportCompanies([FromBody] ExportRequest req)
    {
        var download = new Download
        {
            DownloadName = $"Companies_Export_{DateTime.UtcNow:yyyyMMddHHmmss}.csv",
            DownloadType = "Company",
            ExportStatus = "Queued",
            FilterParamsJson = req.FilterParamsJson ?? "{}",
            CreatedBy = UserId,
            TenantId = TenantId,
            ExpiresOnUtc = DateTime.UtcNow.AddHours(24)
        };
        _db.Downloads.Add(download);
        await _db.SaveChangesAsync();

        _ = Task.Run(() => ProcessExportAsync(download.MyDownloadsId, "Company", _scopeFactory, _env, _logger));

        return Ok(new { JobId = download.MyDownloadsId, Status = "Queued" });
    }

    [HttpGet, Route("GetExportStatus/{jobId}")]
    public async Task<IActionResult> GetExportStatus(Guid jobId)
    {
        var download = await _db.Downloads.AsNoTracking()
            .FirstOrDefaultAsync(d => d.MyDownloadsId == jobId && d.CreatedBy == UserId);

        if (download == null)
            return NotFound(new { message = "Export job not found." });

        return Ok(new {
            JobId = download.MyDownloadsId,
            Status = download.ExportStatus,
            TotalRecords = download.TotalRecords,
            DownloadName = download.DownloadName,
            ExpiresOnUtc = download.ExpiresOnUtc,
            CreatedOnUtc = download.CreatedOnUtc
        });
    }

    [HttpGet, Route("DownloadExport/{jobId}")]
    public async Task<IActionResult> DownloadExport(Guid jobId)
    {
        var download = await _db.Downloads.AsNoTracking()
            .FirstOrDefaultAsync(d => d.MyDownloadsId == jobId && d.CreatedBy == UserId);

        if (download == null)
            return NotFound(new { message = "Export not found." });

        if (download.ExportStatus != "Ready")
            return BadRequest(new { message = $"Export is not ready. Current status: {download.ExportStatus}" });

        if (download.ExpiresOnUtc < DateTime.UtcNow)
            return BadRequest(new { message = "Export has expired." });

        var filePath = download.FilePath;
        if (string.IsNullOrEmpty(filePath) || !System.IO.File.Exists(filePath))
            return NotFound(new { message = "Export file not found." });

        var bytes = await System.IO.File.ReadAllBytesAsync(filePath);
        return File(bytes, "text/csv", download.DownloadName);
    }

    [HttpGet, Route("GetDownloadHistory")]
    public async Task<IActionResult> GetDownloadHistory([FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        pageSize = Math.Clamp(pageSize, 1, 100);
        page = Math.Max(1, page);

        var total = await _db.Downloads.CountAsync(d => d.TenantId == TenantId);
        var downloads = await _db.Downloads.AsNoTracking()
            .Where(d => d.TenantId == TenantId)
            .OrderByDescending(d => d.CreatedOnUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(d => new {
                JobId = d.MyDownloadsId,
                d.DownloadName,
                d.DownloadType,
                d.ExportStatus,
                d.TotalRecords,
                d.CreatedOnUtc,
                d.ExpiresOnUtc
            })
            .ToListAsync();

        return Ok(new { Downloads = downloads, Total = total, Page = page, PageSize = pageSize });
    }

    // ── Background export processor (static — no HttpContext dependency) ─────
    private static async Task ProcessExportAsync(
        Guid downloadId, string entityType,
        IServiceScopeFactory scopeFactory,
        IWebHostEnvironment env,
        ILogger logger)
    {
        // Create a fresh DI scope — the HTTP request scope is already gone
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<InfoJoyContext>();

        var download = await db.Downloads.FindAsync(downloadId);
        if (download == null)
        {
            logger.LogWarning("Export {DownloadId}: record not found in DB — aborting", downloadId);
            return;
        }

        try
        {
            download.ExportStatus = "Processing";
            await db.SaveChangesAsync();

            var exportDir = Path.Combine(env.ContentRootPath, "exports");
            Directory.CreateDirectory(exportDir);
            var filePath = Path.Combine(exportDir, $"{downloadId}.csv");

            var csv = new StringBuilder();

            if (entityType == "Contact")
            {
                var contacts = await db.Contacts
                    .Include(c => c.Company)
                    .AsNoTracking()
                    .Where(c => c.IsActive)
                    .OrderBy(c => c.LastName).ThenBy(c => c.FirstName)
                    .Take(50_000)
                    .ToListAsync();

                csv.AppendLine("FirstName,LastName,Email,Title,SeniorityLevel,Department," +
                               "CompanyName,CompanyURL,City,State,Country,DirectPhone,EmployeeLinkedIn");
                foreach (var c in contacts)
                {
                    csv.AppendLine(string.Join(",", [
                        EscapeCsv(c.FirstName), EscapeCsv(c.LastName), EscapeCsv(c.Email),
                        EscapeCsv(c.Title), EscapeCsv(c.SeniorityLevel), EscapeCsv(c.Department),
                        EscapeCsv(c.Company?.CompanyName), EscapeCsv(c.Company?.CompanyURL),
                        EscapeCsv(c.Company?.City), EscapeCsv(c.Company?.State),
                        EscapeCsv(c.Company?.Country), EscapeCsv(c.DirectPhone),
                        EscapeCsv(c.EmployeeLinkedIn)
                    ]));
                }
                download.TotalRecords = contacts.Count;
            }
            else // Company
            {
                var companies = await db.Companies.AsNoTracking()
                    .Where(c => c.IsActive)
                    .OrderBy(c => c.CompanyName)
                    .Take(50_000)
                    .ToListAsync();

                csv.AppendLine("CompanyName,IndustryType,SubIndustry,Country,State,City," +
                               "EmployeeSize,Revenue,Technology,CompanyURL,Phone,SIC_code");
                foreach (var c in companies)
                {
                    csv.AppendLine(string.Join(",", [
                        EscapeCsv(c.CompanyName), EscapeCsv(c.IndustryType), EscapeCsv(c.SubIndustry),
                        EscapeCsv(c.Country), EscapeCsv(c.State), EscapeCsv(c.City),
                        EscapeCsv(c.EmployeeSize), EscapeCsv(c.Revenue), EscapeCsv(c.Technology),
                        EscapeCsv(c.CompanyURL), EscapeCsv(c.Phone), EscapeCsv(c.SIC_code)
                    ]));
                }
                download.TotalRecords = companies.Count;
            }

            await System.IO.File.WriteAllTextAsync(filePath, csv.ToString(), Encoding.UTF8);
            download.FilePath = filePath;
            download.ExportStatus = "Ready";
            logger.LogInformation("Export {DownloadId} complete — {Count} rows", downloadId, download.TotalRecords);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Export {DownloadId} failed", downloadId);
            download.ExportStatus = "Failed";
        }

        try { await db.SaveChangesAsync(); }
        catch (Exception ex) { logger.LogError(ex, "Export {DownloadId}: failed to persist final status", downloadId); }
    }

    private static string EscapeCsv(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        if (value.Contains(',') || value.Contains('"') || value.Contains('\n'))
            return $"\"{value.Replace("\"", "\"\"")}\"";
        return value;
    }
}
