using InfoJoy.Api.Data;
using InfoJoy.Api.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using System.Text;

namespace InfoJoy.Api.Controllers;

[ApiController]
[Route("")]
[Authorize]
public class SuppressionController : ControllerBase
{
    private readonly InfoJoyContext _db;

    public SuppressionController(InfoJoyContext db) => _db = db;

    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
    private string TenantId => User.FindFirstValue("tenantId") ?? "";

    public record CreateListRequest(string ListName, string ListType);
    public record AddRecordsRequest(Guid ListId, string[] Values);
    public record DeleteListRequest(Guid ListId);
    public record DeleteRecordRequest(Guid RecordId);

    [HttpGet, Route("GetSuppressionLists")]
    public async Task<IActionResult> GetSuppressionLists([FromQuery] string? type)
    {
        var query = _db.SuppressionLists.AsNoTracking()
            .Where(l => l.TenantId == TenantId);

        if (!string.IsNullOrWhiteSpace(type))
            query = query.Where(l => l.ListType == type);

        var lists = await query
            .OrderByDescending(l => l.CreatedOnUtc)
            .Select(l => new {
                l.Id, l.ListName, l.ListType,
                RecordCount = l.Records.Count,
                l.CreatedOnUtc
            })
            .ToListAsync();

        return Ok(new { Lists = lists, Count = lists.Count });
    }

    [HttpPost, Route("CreateSuppressionList")]
    public async Task<IActionResult> CreateSuppressionList([FromBody] CreateListRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.ListName))
            return BadRequest(new { message = "List name is required." });

        if (req.ListType != "Email" && req.ListType != "Domain")
            return BadRequest(new { message = "ListType must be Email or Domain." });

        var list = new SuppressionList
        {
            ListName = req.ListName.Trim(),
            ListType = req.ListType,
            TenantId = TenantId,
            CreatedBy = UserId
        };
        _db.SuppressionLists.Add(list);
        await _db.SaveChangesAsync();

        return Ok(new { list.Id, list.ListName, list.ListType });
    }

    [HttpPost, Route("AddSuppressionRecords")]
    public async Task<IActionResult> AddSuppressionRecords([FromBody] AddRecordsRequest req)
    {
        var list = await _db.SuppressionLists.FindAsync(req.ListId);
        if (list == null || list.TenantId != TenantId)
            return NotFound(new { message = "Suppression list not found." });

        if (req.Values == null || req.Values.Length == 0)
            return BadRequest(new { message = "Values array is required." });

        // Get existing values to avoid duplicates
        var existing = new HashSet<string>(await _db.SuppressionRecords.AsNoTracking()
            .Where(r => r.ListId == req.ListId)
            .Select(r => r.Value.ToLower())
            .ToListAsync(), StringComparer.Ordinal);

        var added = 0;
        foreach (var val in req.Values.Where(v => !string.IsNullOrWhiteSpace(v)))
        {
            var normalized = val.Trim().ToLower();
            if (existing.Contains(normalized)) continue;
            existing.Add(normalized);
            _db.SuppressionRecords.Add(new SuppressionRecord { ListId = req.ListId, Value = normalized });
            added++;
        }

        await _db.SaveChangesAsync();
        return Ok(new { Added = added, Skipped = req.Values.Length - added });
    }

    [HttpPost, Route("UploadSuppressionCSV")]
    public async Task<IActionResult> UploadSuppressionCSV([FromQuery] Guid listId, IFormFile? file)
    {
        var list = await _db.SuppressionLists.FindAsync(listId);
        if (list == null || list.TenantId != TenantId)
            return NotFound(new { message = "Suppression list not found." });

        if (file == null || file.Length == 0)
            return BadRequest(new { message = "File is required." });

        if (file.Length > 10 * 1024 * 1024)
            return BadRequest(new { message = "File exceeds 10MB limit." });

        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (ext != ".csv" && ext != ".txt")
            return BadRequest(new { message = "Only .csv and .txt files are supported." });

        using var reader = new System.IO.StreamReader(file.OpenReadStream());
        var content = await reader.ReadToEndAsync();
        var lines = content.Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries);

        var existing = new HashSet<string>(await _db.SuppressionRecords.AsNoTracking()
            .Where(r => r.ListId == listId)
            .Select(r => r.Value.ToLower())
            .ToListAsync(), StringComparer.Ordinal);

        var added = 0;
        foreach (var line in lines)
        {
            // Take first column if CSV
            var value = line.Split(',')[0].Trim().Trim('"').ToLower();
            if (string.IsNullOrWhiteSpace(value) || value == "email" || value == "domain") continue;
            if (existing.Contains(value)) continue;
            existing.Add(value);
            _db.SuppressionRecords.Add(new SuppressionRecord { ListId = listId, Value = value });
            added++;
        }

        await _db.SaveChangesAsync();
        return Ok(new { Added = added, Total = lines.Length });
    }

    [HttpDelete, Route("DeleteSuppressionList")]
    public async Task<IActionResult> DeleteSuppressionList([FromQuery] Guid listId)
    {
        var list = await _db.SuppressionLists.FindAsync(listId);
        if (list == null || list.TenantId != TenantId)
            return NotFound(new { message = "Suppression list not found." });

        _db.SuppressionLists.Remove(list);
        await _db.SaveChangesAsync();

        return Ok(new { message = "Suppression list deleted." });
    }

    [HttpDelete, Route("DeleteSuppressionRecord")]
    public async Task<IActionResult> DeleteSuppressionRecord([FromQuery] Guid recordId)
    {
        var record = await _db.SuppressionRecords
            .Include(r => r.List)
            .FirstOrDefaultAsync(r => r.Id == recordId);

        if (record == null || record.List.TenantId != TenantId)
            return NotFound(new { message = "Record not found." });

        _db.SuppressionRecords.Remove(record);
        await _db.SaveChangesAsync();

        return Ok(new { message = "Record deleted." });
    }

    [HttpGet, Route("GetSuppressionRecords")]
    public async Task<IActionResult> GetSuppressionRecords([FromQuery] Guid listId, [FromQuery] int page = 1, [FromQuery] int pageSize = 50, [FromQuery] string? search = null)
    {
        var list = await _db.SuppressionLists.AsNoTracking().FirstOrDefaultAsync(l => l.Id == listId && l.TenantId == TenantId);
        if (list == null)
            return NotFound(new { message = "List not found." });

        pageSize = Math.Clamp(pageSize, 1, 200);
        page = Math.Max(1, page);

        var query = _db.SuppressionRecords.AsNoTracking().Where(r => r.ListId == listId);
        if (!string.IsNullOrWhiteSpace(search))
            query = query.Where(r => r.Value.Contains(search.ToLower()));

        var total = await query.CountAsync();
        var records = await query
            .OrderBy(r => r.Value)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(r => new { r.Id, r.Value, r.CreatedOnUtc })
            .ToListAsync();

        return Ok(new { Records = records, Total = total, Page = page, PageSize = pageSize });
    }

    [HttpGet, Route("DownloadSuppressionList")]
    public async Task<IActionResult> DownloadSuppressionList([FromQuery] Guid listId)
    {
        var list = await _db.SuppressionLists.AsNoTracking().FirstOrDefaultAsync(l => l.Id == listId && l.TenantId == TenantId);
        if (list == null)
            return NotFound(new { message = "List not found." });

        var records = await _db.SuppressionRecords.AsNoTracking()
            .Where(r => r.ListId == listId)
            .OrderBy(r => r.Value)
            .Select(r => r.Value)
            .ToListAsync();

        var csv = new StringBuilder();
        csv.AppendLine(list.ListType == "Email" ? "Email" : "Domain");
        foreach (var rec in records) csv.AppendLine(rec);

        var bytes = Encoding.UTF8.GetBytes(csv.ToString());
        return File(bytes, "text/csv", $"{list.ListName}.csv");
    }
}
