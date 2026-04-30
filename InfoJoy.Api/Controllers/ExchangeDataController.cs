using InfoJoy.Api.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace InfoJoy.Api.Controllers;

[ApiController]
[Route("")]
[Authorize]
public class ExchangeDataController : ControllerBase
{
    private readonly InfoJoyContext _db;

    public ExchangeDataController(InfoJoyContext db)
    {
        _db = db;
    }

    private string GetTenantId() =>
        User.FindFirstValue("tenantId") ?? "";

    [HttpGet, Route("GetAllExchangeFileStatus")]
    public async Task<IActionResult> GetAllExchangeFileStatus()
    {
        var tenantId = GetTenantId();

        var records = await _db.ExchangeData
            .Where(e => e.TenantId == tenantId)
            .OrderByDescending(e => e.UploadOnUtc)
            .ToListAsync();

        var result = records.Select(e => new
        {
            ExchangeDataId = e.ExchangeDataId,
            ExchangeDataName = e.ExchangeDataName,
            RecordCount = e.RecordCount,
            ValidCount = e.ValidCount,
            InvalidCount = e.InvalidCount,
            DuplicateCount = e.DuplicateCount,
            CreditScore = e.CreditScore,
            IsFileGenerated = e.IsFileGenerated,
            IsCreditGiven = e.IsCreditGiven,
            AzureStorageLink = e.AzureStorageLink,
            UploadOnUtc = e.UploadOnUtc,
            StatusLabel = e.IsFileGenerated && e.IsCreditGiven
                ? "Completed"
                : e.IsFileGenerated
                    ? "File Ready"
                    : "Processing"
        });

        return Ok(result);
    }
}
