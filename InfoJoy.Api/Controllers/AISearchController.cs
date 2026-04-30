using InfoJoy.Api.Data;
using InfoJoy.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using System.Text;
using System.Text.Json;

namespace InfoJoy.Api.Controllers;

/// <summary>
/// AI-powered search: semantic (ELSER) and kNN lookalike (dense_vector).
/// Falls back to SQL keyword search when Elasticsearch is unavailable.
/// </summary>
[ApiController]
[Route("")]
[Authorize]
public class AISearchController : ControllerBase
{
    private readonly InfoJoyContext _db;
    private readonly IConfiguration _config;
    private readonly IRedisService _redis;
    private readonly ILogger<AISearchController> _logger;
    private readonly IHttpClientFactory _httpClientFactory;

    public AISearchController(
        InfoJoyContext db, IConfiguration config, IRedisService redis,
        ILogger<AISearchController> logger, IHttpClientFactory httpClientFactory)
    {
        _db = db;
        _config = config;
        _redis = redis;
        _logger = logger;
        _httpClientFactory = httpClientFactory;
    }

    private string TenantId => User.FindFirstValue("tenantId") ?? "";

    // ── DTOs ─────────────────────────────────────────────────────────────────
    public record SemanticSearchRequest(
        string Query,
        string EntityType = "Contact",  // Contact | Company
        int PageSize = 25,
        int Page = 1);

    public record LookalikesRequest(
        string EntityId,
        string EntityType = "Company",   // Company | Contact
        int Limit = 10);

    // ── Semantic search ───────────────────────────────────────────────────────
    [HttpPost, Route("SemanticSearch")]
    public async Task<IActionResult> SemanticSearch([FromBody] SemanticSearchRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Query))
            return BadRequest(new { message = "Query is required." });

        var query = req.Query.Trim();
        int pageSize = Math.Clamp(req.PageSize, 1, 100);
        int page = Math.Max(1, req.Page);

        // Cache key incorporates query + pagination
        var cacheKey = $"ai:semantic:{req.EntityType}:{Uri.EscapeDataString(query)}:{page}:{pageSize}";
        var cached = await _redis.GetAsync<object>(cacheKey);
        if (cached != null) return Ok(cached);

        // Try Elasticsearch first; fall back to SQL keyword search
        var esUrl = _config["Elasticsearch:Url"];
        if (!string.IsNullOrEmpty(esUrl))
        {
            try
            {
                var esResult = await ElasticSemanticSearchAsync(esUrl, query, req.EntityType, pageSize, page);
                if (esResult != null)
                {
                    await _redis.SetAsync(cacheKey, esResult, TimeSpan.FromMinutes(5));
                    return Ok(esResult);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Elasticsearch unavailable — falling back to SQL keyword search");
            }
        }

        // SQL fallback: full-text-style keyword search
        var result = await SqlKeywordSearchAsync(query, req.EntityType, pageSize, page);
        await _redis.SetAsync(cacheKey, result, TimeSpan.FromMinutes(5));
        return Ok(result);
    }

    // ── Lookalike companies ───────────────────────────────────────────────────
    [HttpPost, Route("GetLookalikesCompanies")]
    public async Task<IActionResult> GetLookalikesCompanies([FromBody] LookalikesRequest req)
    {
        if (!Guid.TryParse(req.EntityId, out var companyId))
            return BadRequest(new { message = "Invalid EntityId." });

        int limit = Math.Clamp(req.Limit, 1, 50);
        var cacheKey = $"ai:lookalike:company:{companyId}:{limit}";
        var cached = await _redis.GetAsync<object>(cacheKey);
        if (cached != null) return Ok(cached);

        var source = await _db.Companies.AsNoTracking()
            .FirstOrDefaultAsync(c => c.CompanyId == companyId && c.IsActive);
        if (source == null) return NotFound(new { message = "Company not found." });

        // Try Elasticsearch kNN; fall back to attribute-similarity SQL query
        var esUrl = _config["Elasticsearch:Url"];
        if (!string.IsNullOrEmpty(esUrl))
        {
            try
            {
                var knnResult = await ElasticKnnLookalikeAsync(esUrl, companyId.ToString(), "companies", limit);
                if (knnResult != null)
                {
                    await _redis.SetAsync(cacheKey, knnResult, TimeSpan.FromMinutes(30));
                    return Ok(knnResult);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Elasticsearch kNN unavailable — falling back to attribute similarity");
            }
        }

        // SQL fallback: find companies with matching industry + size + country (excluding source)
        var lookalikes = await _db.Companies.AsNoTracking()
            .Where(c => c.IsActive && c.CompanyId != companyId &&
                        c.IndustryType == source.IndustryType &&
                        (c.EmployeeSize == source.EmployeeSize || c.Revenue == source.Revenue) &&
                        c.Country == source.Country)
            .OrderBy(c => c.CompanyName)
            .Take(limit)
            .Select(c => new {
                CompanyID = c.CompanyId, c.CompanyName, c.CompanyURL, c.IndustryType,
                c.SubIndustry, c.EmployeeSize, c.Revenue, c.Country, c.State, c.City,
                c.Technology, c.CompanyLinkedin, SimilarityScore = 0.75
            })
            .ToListAsync();

        var result = new { Source = new { source.CompanyId, source.CompanyName }, Lookalikes = lookalikes, Method = "AttributeSimilarity" };
        await _redis.SetAsync(cacheKey, result, TimeSpan.FromMinutes(30));
        return Ok(result);
    }

    // ── Lookalike contacts ────────────────────────────────────────────────────
    [HttpPost, Route("GetLookalikesContacts")]
    public async Task<IActionResult> GetLookalikesContacts([FromBody] LookalikesRequest req)
    {
        if (!Guid.TryParse(req.EntityId, out var contactId))
            return BadRequest(new { message = "Invalid EntityId." });

        int limit = Math.Clamp(req.Limit, 1, 50);
        var cacheKey = $"ai:lookalike:contact:{contactId}:{limit}";
        var cached = await _redis.GetAsync<object>(cacheKey);
        if (cached != null) return Ok(cached);

        var source = await _db.Contacts.AsNoTracking()
            .Include(c => c.Company)
            .FirstOrDefaultAsync(c => c.LeadProfileId == contactId && c.IsActive);
        if (source == null) return NotFound(new { message = "Contact not found." });

        // SQL fallback: same seniority + department + industry
        var lookalikes = await _db.Contacts.AsNoTracking()
            .Include(c => c.Company)
            .Where(c => c.IsActive && c.LeadProfileId != contactId &&
                        c.SeniorityLevel == source.SeniorityLevel &&
                        c.Department == source.Department &&
                        c.Company != null && source.Company != null &&
                        c.Company.IndustryType == source.Company!.IndustryType)
            .OrderBy(c => c.LastName)
            .Take(limit)
            .Select(c => new {
                LeadProfileID = c.LeadProfileId, c.FirstName, c.LastName, c.Email,
                c.Title, c.SeniorityLevel, c.Department,
                CompanyName = c.Company != null ? c.Company.CompanyName : "",
                Country     = c.Company != null ? c.Company.Country : "",
                IndustryType = c.Company != null ? c.Company.IndustryType : "",
                SimilarityScore = 0.80
            })
            .ToListAsync();

        var result = new {
            Source = new { source.LeadProfileId, source.FirstName, source.LastName },
            Lookalikes = lookalikes,
            Method = "AttributeSimilarity"
        };
        await _redis.SetAsync(cacheKey, result, TimeSpan.FromMinutes(30));
        return Ok(result);
    }

    // ── Elasticsearch helpers ─────────────────────────────────────────────────

    private async Task<object?> ElasticSemanticSearchAsync(
        string esUrl, string query, string entityType, int pageSize, int page)
    {
        var index = entityType == "Contact" ? "contacts" : "companies";
        var client = _httpClientFactory.CreateClient("elasticsearch");

        // ELSER sparse_vector semantic search
        var esQuery = new {
            from = (page - 1) * pageSize,
            size = pageSize,
            query = new {
                text_expansion = new Dictionary<string, object> {
                    ["ml.tokens"] = new { model_id = ".elser_model_2", model_text = query }
                }
            }
        };

        var json = JsonSerializer.Serialize(esQuery);
        using var response = await client.PostAsync(
            $"{esUrl}/{index}/_search",
            new StringContent(json, Encoding.UTF8, "application/json"));

        if (!response.IsSuccessStatusCode) return null;

        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);

        var hits = doc.RootElement
            .GetProperty("hits").GetProperty("hits")
            .EnumerateArray()
            .Select(h => new {
                Id = h.GetProperty("_id").GetString(),
                Score = h.GetProperty("_score").GetDouble(),
                Source = h.GetProperty("_source")
            })
            .ToList();

        var total = doc.RootElement
            .GetProperty("hits").GetProperty("total").GetProperty("value").GetInt32();

        return new { Results = hits, Total = total, Page = page, PageSize = pageSize, Method = "ELSER" };
    }

    private async Task<object?> ElasticKnnLookalikeAsync(
        string esUrl, string entityId, string index, int limit)
    {
        var client = _httpClientFactory.CreateClient("elasticsearch");

        // First: get the source document's embedding vector
        using var getResp = await client.GetAsync($"{esUrl}/{index}/_doc/{entityId}");
        if (!getResp.IsSuccessStatusCode) return null;

        var getBody = await getResp.Content.ReadAsStringAsync();
        using var getDoc = JsonDocument.Parse(getBody);

        if (!getDoc.RootElement.GetProperty("_source").TryGetProperty("embedding", out var embeddingEl))
            return null;

        var vector = embeddingEl.EnumerateArray().Select(e => e.GetDouble()).ToArray();

        // kNN search using the retrieved vector
        var knnQuery = new {
            knn = new {
                field = "embedding",
                query_vector = vector,
                k = limit + 1, // +1 to exclude the source itself
                num_candidates = 100
            },
            size = limit + 1,
            _source = new { excludes = new[] { "embedding" } }
        };

        var json = JsonSerializer.Serialize(knnQuery);
        using var knnResp = await client.PostAsync(
            $"{esUrl}/{index}/_search",
            new StringContent(json, Encoding.UTF8, "application/json"));

        if (!knnResp.IsSuccessStatusCode) return null;

        var knnBody = await knnResp.Content.ReadAsStringAsync();
        using var knnDoc = JsonDocument.Parse(knnBody);

        var hits = knnDoc.RootElement
            .GetProperty("hits").GetProperty("hits")
            .EnumerateArray()
            .Where(h => h.GetProperty("_id").GetString() != entityId)
            .Take(limit)
            .Select(h => new {
                Id = h.GetProperty("_id").GetString(),
                Score = h.GetProperty("_score").GetDouble(),
                Source = h.GetProperty("_source")
            })
            .ToList();

        return new { Lookalikes = hits, Method = "kNN" };
    }

    private async Task<object> SqlKeywordSearchAsync(string query, string entityType, int pageSize, int page)
    {
        var kw = query.ToLower();

        if (entityType == "Contact")
        {
            var q = _db.Contacts.Include(c => c.Company)
                .Where(c => c.IsActive && (
                    c.FirstName.ToLower().Contains(kw) ||
                    c.LastName.ToLower().Contains(kw) ||
                    c.Title.ToLower().Contains(kw) ||
                    c.Email.ToLower().Contains(kw) ||
                    c.Keywords.ToLower().Contains(kw) ||
                    c.Department.ToLower().Contains(kw) ||
                    (c.Company != null && (
                        c.Company.CompanyName.ToLower().Contains(kw) ||
                        c.Company.IndustryType.ToLower().Contains(kw) ||
                        c.Company.About.ToLower().Contains(kw) ||
                        c.Company.Technology.ToLower().Contains(kw)
                    ))
                ));

            var total = await q.CountAsync();
            var contacts = await q
                .OrderBy(c => c.LastName)
                .Skip((page - 1) * pageSize).Take(pageSize)
                .Select(c => new {
                    LeadProfileID = c.LeadProfileId, c.FirstName, c.LastName, c.Email,
                    c.Title, c.SeniorityLevel, c.Department,
                    CompanyName  = c.Company != null ? c.Company.CompanyName  : "",
                    IndustryType = c.Company != null ? c.Company.IndustryType : "",
                    Country      = c.Company != null ? c.Company.Country      : "",
                    Score = 1.0
                })
                .ToListAsync();

            return new { Results = contacts, Total = total, Page = page, PageSize = pageSize, Method = "SQL" };
        }
        else
        {
            var q = _db.Companies.Where(c => c.IsActive && (
                c.CompanyName.ToLower().Contains(kw) ||
                c.IndustryType.ToLower().Contains(kw) ||
                c.SubIndustry.ToLower().Contains(kw) ||
                c.About.ToLower().Contains(kw) ||
                c.Technology.ToLower().Contains(kw)
            ));

            var total = await q.CountAsync();
            var companies = await q
                .OrderBy(c => c.CompanyName)
                .Skip((page - 1) * pageSize).Take(pageSize)
                .Select(c => new {
                    CompanyID = c.CompanyId, c.CompanyName, c.CompanyURL, c.IndustryType,
                    c.SubIndustry, c.Country, c.EmployeeSize, c.Revenue, c.Technology,
                    Score = 1.0
                })
                .ToListAsync();

            return new { Results = companies, Total = total, Page = page, PageSize = pageSize, Method = "SQL" };
        }
    }
}
