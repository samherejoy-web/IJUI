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
public class SequencingController : ControllerBase
{
    private readonly InfoJoyContext _db;

    public SequencingController(InfoJoyContext db) => _db = db;

    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

    public record UpdateSequenceRequest(string EntityType, string ColumnsJson);

    [HttpGet, Route("GetColumnSequence")]
    public async Task<IActionResult> GetColumnSequence([FromQuery] string entityType = "Contact")
    {
        var seq = await _db.UserSequences.AsNoTracking()
            .FirstOrDefaultAsync(s => s.UserId == UserId && s.EntityType == entityType);

        if (seq == null)
            return Ok(new { EntityType = entityType, ColumnsJson = "[]", IsDefault = true });

        return Ok(new { seq.EntityType, seq.ColumnsJson, IsDefault = false, seq.UpdatedOnUtc });
    }

    [HttpPut, Route("UpdateColumnSequence")]
    public async Task<IActionResult> UpdateColumnSequence([FromBody] UpdateSequenceRequest req)
    {
        if (req.EntityType != "Contact" && req.EntityType != "Company")
            return BadRequest(new { message = "EntityType must be Contact or Company." });

        try { JsonDocument.Parse(req.ColumnsJson); }
        catch { return BadRequest(new { message = "ColumnsJson must be valid JSON." }); }

        var seq = await _db.UserSequences
            .FirstOrDefaultAsync(s => s.UserId == UserId && s.EntityType == req.EntityType);

        if (seq == null)
        {
            seq = new UserSequence { UserId = UserId, EntityType = req.EntityType };
            _db.UserSequences.Add(seq);
        }

        seq.ColumnsJson = req.ColumnsJson;
        seq.UpdatedOnUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        return Ok(new { seq.EntityType, seq.ColumnsJson, seq.UpdatedOnUtc });
    }
}
