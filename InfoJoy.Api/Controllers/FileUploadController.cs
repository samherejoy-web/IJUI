using InfoJoy.Api.Data;
using InfoJoy.Api.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Diagnostics;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace InfoJoy.Api.Controllers;

[ApiController]
[Route("")]
[Authorize]
public class FileUploadController : ControllerBase
{
    private readonly InfoJoyContext _db;

    // ── Canonical field dictionaries ──────────────────────────────────────────

    private static readonly Dictionary<string, bool> ContactFields = new()
    {
        { "FirstName",        false }, { "LastName",          false },
        { "Email",            false }, { "Title",             false },
        { "SeniorityLevel",   false }, { "Department",        false },
        { "DirectPhone",      false }, { "EmployeeLinkedIn",  false },
        { "Keywords",         false }, { "CompanyName",       false },
        { "CompanyURL",       false }, { "Country",           false },
        { "State",            false }, { "City",              false },
        { "ZipCode",          false }, { "IndustryType",      false },
        { "SubIndustry",      false }, { "EmployeeSize",      false },
        { "Revenue",          false }, { "Technology",        false },
        { "SIC_code",         false }
    };

    private static readonly Dictionary<string, bool> CompanyFields = new()
    {
        { "CompanyName",      true  }, { "CompanyURL",        false },
        { "Address",          false }, { "City",              false },
        { "State",            false }, { "Country",           false },
        { "ZipCode",          false }, { "Phone",             false },
        { "EmployeeSize",     false }, { "Revenue",           false },
        { "IndustryType",     false }, { "SubIndustry",       false },
        { "Technology",       false }, { "About",             false },
        { "CompanyLinkedin",  false }, { "SIC_code",          false }
    };

    // Common header aliases → canonical field name
    private static readonly Dictionary<string, string> HeaderAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        { "first name",        "FirstName"       }, { "firstname",         "FirstName"       },
        { "last name",         "LastName"        }, { "lastname",          "LastName"        },
        { "phone",             "DirectPhone"     }, { "mobile",            "DirectPhone"     },
        { "direct phone",      "DirectPhone"     }, { "telephone",         "DirectPhone"     },
        { "linkedin",          "EmployeeLinkedIn"}, { "employee linkedin", "EmployeeLinkedIn"},
        { "linkedin url",      "EmployeeLinkedIn"}, { "profile url",       "EmployeeLinkedIn"},
        { "website",           "CompanyURL"      }, { "company website",   "CompanyURL"      },
        { "company url",       "CompanyURL"      }, { "url",               "CompanyURL"      },
        { "industry",          "IndustryType"    }, { "industry type",     "IndustryType"    },
        { "employees",         "EmployeeSize"    }, { "employee count",    "EmployeeSize"    },
        { "headcount",         "EmployeeSize"    }, { "number of employees","EmployeeSize"   },
        { "revenue",           "Revenue"         }, { "annual revenue",    "Revenue"         },
        { "sic",               "SIC_code"        }, { "sic code",          "SIC_code"        },
        { "zip",               "ZipCode"         }, { "postal",            "ZipCode"         },
        { "postal code",       "ZipCode"         }, { "postcode",          "ZipCode"         },
        { "about",             "About"           }, { "description",       "About"           },
        { "company description","About"          }, { "overview",          "About"           },
        { "technology",        "Technology"      }, { "technologies",      "Technology"      },
        { "tech stack",        "Technology"      }, { "tech",              "Technology"      },
        { "company linkedin",  "CompanyLinkedin" }, { "company name",      "CompanyName"     },
        { "companyname",       "CompanyName"     }, { "seniority",         "SeniorityLevel"  },
        { "seniority level",   "SeniorityLevel"  }, { "level",             "SeniorityLevel"  },
        { "dept",              "Department"      }, { "keyword",           "Keywords"        },
        { "tags",              "Keywords"        }, { "address",           "Address"         },
        { "street",            "Address"         }, { "street address",    "Address"         }
    };

    private static readonly string[] ValidSeniorityLevels =
        { "C-Suite", "VP", "Director", "Manager", "Individual Contributor" };

    private static readonly string[] ValidEmployeeSizeBuckets =
        { "1-10", "11-50", "51-200", "201-500", "501-1000", "1001-5000", "5001-10000", "10000+" };

    private static readonly Regex EmailRegex =
        new(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex HtmlTagRegex =
        new(@"<[^>]*>", RegexOptions.Compiled);

    // ── Constructor ───────────────────────────────────────────────────────────

    public FileUploadController(InfoJoyContext db) => _db = db;

    // ── Helpers ───────────────────────────────────────────────────────────────

    private string GetUserId() =>
        User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub") ?? "";

    private string GetTenantId() =>
        User.FindFirstValue("tenantId") ?? "";

    private static string FormatFileSize(long bytes)
    {
        if (bytes >= 1_073_741_824) return $"{bytes / 1_073_741_824.0:F1} GB";
        if (bytes >= 1_048_576)    return $"{bytes / 1_048_576.0:F1} MB";
        if (bytes >= 1024)         return $"{bytes / 1024.0:F0} KB";
        return $"{bytes} B";
    }

    // ── CSV / Excel parsing ───────────────────────────────────────────────────

    /// <summary>Parses a CSV/TSV stream into rows of string arrays. Auto-detects delimiter.</summary>
    private static List<string[]> ParseCsv(Stream stream)
    {
        var rows = new List<string[]>();
        using var sr = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
        string? headerLine = null;
        char delimiter = ',';

        var allLines = new List<string>();
        while (!sr.EndOfStream)
        {
            var line = sr.ReadLine();
            if (line is not null) allLines.Add(line);
        }

        if (allLines.Count == 0) return rows;

        // Auto-detect delimiter from header
        headerLine = allLines[0];
        int commas    = headerLine.Count(c => c == ',');
        int semicolons = headerLine.Count(c => c == ';');
        int tabs      = headerLine.Count(c => c == '\t');
        if (semicolons > commas && semicolons >= tabs) delimiter = ';';
        else if (tabs > commas && tabs > semicolons)    delimiter = '\t';

        foreach (var line in allLines)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            rows.Add(SplitCsvLine(line, delimiter));
        }

        return rows;
    }

    private static string[] SplitCsvLine(string line, char delimiter)
    {
        var fields = new List<string>();
        bool inQuotes = false;
        var sb = new StringBuilder();
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"')
            {
                if (inQuotes && i + 1 < line.Length && line[i + 1] == '"')
                { sb.Append('"'); i++; }
                else inQuotes = !inQuotes;
            }
            else if (c == delimiter && !inQuotes)
            { fields.Add(sb.ToString()); sb.Clear(); }
            else
            { sb.Append(c); }
        }
        fields.Add(sb.ToString());
        return fields.ToArray();
    }

    private static bool IsXlsx(IFormFile file) =>
        Path.GetExtension(file.FileName).Equals(".xlsx", StringComparison.OrdinalIgnoreCase) ||
        Path.GetExtension(file.FileName).Equals(".xls", StringComparison.OrdinalIgnoreCase);

    private static (bool ok, string error, List<string[]> rows) ReadFile(IFormFile file)
    {
        if (IsXlsx(file))
            return (false, "Excel (.xlsx/.xls) is not directly supported. Please export your spreadsheet as CSV (File → Save As → CSV UTF-8) and re-upload.", new());

        // CSV / TSV
        using var stream = file.OpenReadStream();
        var rows = ParseCsv(stream);
        return (true, "", rows);
    }

    // ── Field mapping / auto-map ──────────────────────────────────────────────

    private static (string? CanonicalField, double Confidence) MapHeader(
        string header, Dictionary<string, bool> fields)
    {
        var trimmed = header.Trim();

        // Exact match (case-insensitive)
        var exactMatch = fields.Keys.FirstOrDefault(k =>
            string.Equals(k, trimmed, StringComparison.OrdinalIgnoreCase));
        if (exactMatch is not null) return (exactMatch, 1.0);

        // Alias match
        if (HeaderAliases.TryGetValue(trimmed, out var aliased) && fields.ContainsKey(aliased))
            return (aliased, 0.8);

        return (null, 0.0);
    }

    private static Dictionary<string, bool> GetFieldDict(string uploadType) =>
        uploadType.Equals("Company", StringComparison.OrdinalIgnoreCase)
            ? CompanyFields : ContactFields;

    // ── Normalisation helpers ─────────────────────────────────────────────────

    private static string TitleCase(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return s;
        return string.Join(" ", s.Trim().Split(' ')
            .Select(w => w.Length == 0 ? w :
                char.ToUpper(w[0]) + w[1..].ToLower()));
    }

    private static string NormalizeUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return url.Trim();
        var u = url.Trim();
        if (!u.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !u.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            u = "https://" + u;
        return u.TrimEnd('/');
    }

    private static string StripHtml(string s) =>
        string.IsNullOrEmpty(s) ? s : HtmlTagRegex.Replace(s, "").Trim();

    private static string NormalizeSeniority(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        foreach (var level in ValidSeniorityLevels)
            if (raw.Contains(level, StringComparison.OrdinalIgnoreCase)) return level;
        // Common shorthands
        var u = raw.Trim().ToUpperInvariant();
        if (u is "C" or "CEO" or "CFO" or "CTO" or "COO" or "CMO" or "CXO") return "C-Suite";
        if (u.StartsWith("VP") || u.Contains("VICE PRESIDENT")) return "VP";
        if (u.Contains("DIR")) return "Director";
        if (u.Contains("MGR") || u.Contains("MANAGER")) return "Manager";
        if (u is "IC" or "INDIVIDUAL" or "CONTRIBUTOR" or "STAFF") return "Individual Contributor";
        return "";
    }

    private static string NormalizeEmployeeSize(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        var trimmed = raw.Trim();
        // Already a valid bucket?
        if (ValidEmployeeSizeBuckets.Contains(trimmed)) return trimmed;

        // Try to parse numeric value
        var digits = Regex.Replace(trimmed, @"[^\d]", "");
        if (!int.TryParse(digits.Length > 9 ? digits[..9] : digits, out int n)) return "";
        return n switch
        {
            <= 10       => "1-10",
            <= 50       => "11-50",
            <= 200      => "51-200",
            <= 500      => "201-500",
            <= 1000     => "501-1000",
            <= 5000     => "1001-5000",
            <= 10000    => "5001-10000",
            _           => "10000+"
        };
    }

    private static string NormalizePhone(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        var digits = Regex.Replace(raw.Trim(), @"[^\d]", "");
        return digits.Length is >= 7 and <= 15 ? digits : "";
    }

    // ── Row dictionary builder ────────────────────────────────────────────────

    private static Dictionary<string, string> BuildRowDict(
        string[] headers, string[] values, Dictionary<string, string> mapping)
    {
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < headers.Length; i++)
        {
            var col = headers[i].Trim();
            if (!mapping.TryGetValue(col, out var canonical) || canonical == "skip") continue;
            var val = i < values.Length ? values[i].Trim() : "";
            if (!string.IsNullOrEmpty(val))
                dict[canonical] = val;
        }
        return dict;
    }

    private static string F(Dictionary<string, string> d, string key) =>
        d.TryGetValue(key, out var v) ? v : "";

    // ══════════════════════════════════════════════════════════════════════════
    // STEP 1 — Preview
    // ══════════════════════════════════════════════════════════════════════════

    [HttpPost, Route("PreviewUpload")]
    [RequestSizeLimit(104_857_600)]
    public async Task<IActionResult> PreviewUpload(
        [FromForm] IFormFile file,
        [FromForm] string uploadType = "Contact")
    {
        if (file == null || file.Length == 0)
            return BadRequest(new { success = false, message = "No file provided." });

        var (ok, error, rows) = ReadFile(file);
        if (!ok) return BadRequest(new { success = false, message = error });
        if (rows.Count == 0) return BadRequest(new { success = false, message = "File is empty." });

        var headers   = rows[0];
        var dataRows  = rows.Skip(1).Where(r => r.Any(c => !string.IsNullOrWhiteSpace(c))).ToList();
        var sampleRows = dataRows.Take(5).Select(r => r.ToArray()).ToArray();

        await Task.CompletedTask; // keep async signature

        return Ok(new
        {
            Headers    = headers,
            SampleRows = sampleRows,
            RowCount   = dataRows.Count,
            UploadType = uploadType
        });
    }

    // ══════════════════════════════════════════════════════════════════════════
    // STEP 4 — Auto-map
    // ══════════════════════════════════════════════════════════════════════════

    [HttpPost, Route("AutoMapFields")]
    public async Task<IActionResult> AutoMapFields([FromBody] AutoMapRequest req)
    {
        var fields = GetFieldDict(req.UploadType ?? "Contact");
        var mappings = req.Headers.Select(h => new
        {
            CsvHeader      = h,
            CanonicalField = MapHeader(h, fields).CanonicalField,
            Confidence     = MapHeader(h, fields).Confidence
        }).ToList();

        await Task.CompletedTask;
        return Ok(new { Mappings = mappings });
    }

    // ══════════════════════════════════════════════════════════════════════════
    // STEP 3 — Full processing pipeline
    // ══════════════════════════════════════════════════════════════════════════

    [HttpPost, Route("ProcessUpload")]
    [RequestSizeLimit(104_857_600)]
    public async Task<IActionResult> ProcessUpload(
        [FromForm] IFormFile file,
        [FromForm] string uploadType = "Contact",
        [FromForm] string? fieldMappingJson = null)
    {
        var sw = Stopwatch.StartNew();

        if (file == null || file.Length == 0)
            return BadRequest(new { success = false, message = "No file provided." });

        // Parse field mapping
        Dictionary<string, string> fieldMapping;
        try
        {
            fieldMapping = string.IsNullOrWhiteSpace(fieldMappingJson)
                ? new Dictionary<string, string>()
                : JsonSerializer.Deserialize<Dictionary<string, string>>(fieldMappingJson,
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                  ?? new();
        }
        catch
        {
            return BadRequest(new { success = false, message = "Invalid fieldMappingJson." });
        }

        // Create FileUpload record
        var userId   = GetUserId();
        var tenantId = GetTenantId();

        var upload = new FileUpload
        {
            FileUploadId  = Guid.NewGuid(),
            FileName      = file.FileName,
            FileSize      = file.Length,
            Status        = "Processing",
            UploadType    = uploadType,
            CreatedBy     = userId,
            TenantId      = tenantId,
            CreatedOnUtc  = DateTime.UtcNow
        };
        _db.FileUploads.Add(upload);
        await _db.SaveChangesAsync();

        try
        {
            // Read file
            var (ok, error, rows) = ReadFile(file);
            if (!ok)
            {
                upload.Status = "Failed";
                await _db.SaveChangesAsync();
                return BadRequest(new { success = false, message = error });
            }

            if (rows.Count < 2)
            {
                upload.Status = "Failed";
                await _db.SaveChangesAsync();
                return BadRequest(new { success = false, message = "File has no data rows." });
            }

            var headers  = rows[0].Select(h => h.Trim()).ToArray();
            var dataRows = rows.Skip(1)
                               .Where(r => r.Any(c => !string.IsNullOrWhiteSpace(c)))
                               .ToList();

            // If no mapping provided, auto-map
            if (fieldMapping.Count == 0)
            {
                var fields = GetFieldDict(uploadType);
                foreach (var h in headers)
                {
                    var (canon, _) = MapHeader(h, fields);
                    if (canon is not null) fieldMapping[h] = canon;
                }
            }

            var result = uploadType.Equals("Company", StringComparison.OrdinalIgnoreCase)
                ? await ProcessCompanyRows(headers, dataRows, fieldMapping, upload)
                : await ProcessContactRows(headers, dataRows, fieldMapping, upload);

            sw.Stop();
            upload.Status           = "Completed";
            upload.RecordCount      = result.RecordCount;
            upload.ValidCount       = result.ValidCount;
            upload.InvalidCount     = result.InvalidCount;
            upload.DuplicateCount   = result.DuplicateCount;
            await _db.SaveChangesAsync();

            return Ok(new
            {
                FileUploadId     = upload.FileUploadId,
                result.RecordCount,
                result.ValidCount,
                result.InvalidCount,
                result.DuplicateCount,
                result.InsertedCount,
                result.UpdatedCount,
                Status           = "Completed",
                Errors           = result.Errors.Take(20),
                ProcessingTimeMs = sw.ElapsedMilliseconds
            });
        }
        catch (Exception ex)
        {
            upload.Status = "Failed";
            await _db.SaveChangesAsync();
            return StatusCode(500, new { success = false, message = $"Processing failed: {ex.Message}" });
        }
    }

    // ── Contact processing ────────────────────────────────────────────────────

    private async Task<ProcessResult> ProcessContactRows(
        string[] headers,
        List<string[]> dataRows,
        Dictionary<string, string> mapping,
        FileUpload upload)
    {
        var result = new ProcessResult();
        var errors = new List<string>();

        // Load existing emails for dedup (HashSet for O(1) lookup)
        var existingEmailMap = await _db.Contacts
            .AsNoTracking()
            .Where(c => c.Email != "")
            .Select(c => new { c.Email, c.LeadProfileId })
            .ToDictionaryAsync(c => c.Email.ToLowerInvariant(), c => c.LeadProfileId);

        // Track emails seen in this file to dedup within-file
        var seenEmailsInFile = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var toInsert = new List<Contact>();
        var toUpdate = new List<(Guid id, Dictionary<string, string> fields)>();

        // Preload companies for lookup (URL + name → id)
        var companyUrlMap  = await _db.Companies.AsNoTracking()
            .Where(c => c.CompanyURL != "")
            .ToDictionaryAsync(c => c.CompanyURL.ToLowerInvariant(), c => c.CompanyId);
        var companyNameMap = await _db.Companies.AsNoTracking()
            .Where(c => c.CompanyName != "")
            .ToDictionaryAsync(c => c.CompanyName.ToLowerInvariant(), c => c.CompanyId, StringComparer.OrdinalIgnoreCase);

        var newCompanies = new Dictionary<string, Company>(StringComparer.OrdinalIgnoreCase); // track new in-flight companies

        int rowNum = 1;
        foreach (var rawRow in dataRows)
        {
            rowNum++;
            result.RecordCount++;

            var row = BuildRowDict(headers, rawRow, mapping);

            // Clean
            var firstName  = TitleCase(StripHtml(F(row, "FirstName")));
            var lastName   = TitleCase(StripHtml(F(row, "LastName")));
            var email      = StripHtml(F(row, "Email")).ToLowerInvariant().Trim();
            var phone      = NormalizePhone(F(row, "DirectPhone"));
            var companyName = StripHtml(F(row, "CompanyName")).Trim();
            var companyUrl  = !string.IsNullOrEmpty(F(row, "CompanyURL")) ? NormalizeUrl(F(row, "CompanyURL")) : "";
            var seniority   = NormalizeSeniority(F(row, "SeniorityLevel"));
            var empSize     = NormalizeEmployeeSize(F(row, "EmployeeSize"));

            // Validate
            if (string.IsNullOrEmpty(firstName) && string.IsNullOrEmpty(lastName))
            {
                result.InvalidCount++;
                errors.Add($"Row {rowNum}: At least one of FirstName or LastName is required.");
                continue;
            }
            if (!string.IsNullOrEmpty(email) && !EmailRegex.IsMatch(email))
            {
                result.InvalidCount++;
                errors.Add($"Row {rowNum}: Email '{email}' has invalid format.");
                continue;
            }

            // Dedup
            bool isDuplicate = false;
            if (!string.IsNullOrEmpty(email))
            {
                if (seenEmailsInFile.Contains(email))
                { result.DuplicateCount++; isDuplicate = true; }
                else seenEmailsInFile.Add(email);
            }

            // Resolve company
            Guid companyId = Guid.Empty;
            if (!string.IsNullOrEmpty(companyUrl) || !string.IsNullOrEmpty(companyName))
            {
                var urlKey  = companyUrl.ToLowerInvariant();
                var nameKey = companyName.ToLowerInvariant();

                if (!string.IsNullOrEmpty(urlKey) && companyUrlMap.TryGetValue(urlKey, out var cId))
                    companyId = cId;
                else if (!string.IsNullOrEmpty(nameKey) && companyNameMap.TryGetValue(nameKey, out var cIdN))
                    companyId = cIdN;
                else if (!string.IsNullOrEmpty(companyName))
                {
                    // Check in-flight new companies
                    if (newCompanies.TryGetValue(companyName, out var inflightCo))
                    {
                        companyId = inflightCo.CompanyId;
                    }
                    else
                    {
                        var newCo = new Company
                        {
                            CompanyId   = Guid.NewGuid(),
                            CompanyName = companyName,
                            CompanyURL  = companyUrl,
                            IsActive    = true
                        };
                        newCompanies[companyName] = newCo;
                        _db.Companies.Add(newCo);
                        companyId = newCo.CompanyId;
                        companyUrlMap[urlKey]   = companyId;
                        companyNameMap[nameKey] = companyId;
                    }
                }
            }

            result.ValidCount++;

            if (!isDuplicate && !string.IsNullOrEmpty(email) && existingEmailMap.TryGetValue(email, out var existingId))
            {
                // Upsert: schedule update
                var updateFields = new Dictionary<string, string>
                {
                    ["FirstName"]       = firstName,
                    ["LastName"]        = lastName,
                    ["Title"]           = StripHtml(F(row, "Title")),
                    ["SeniorityLevel"]  = seniority,
                    ["Department"]      = StripHtml(F(row, "Department")),
                    ["DirectPhone"]     = phone,
                    ["EmployeeLinkedIn"] = F(row, "EmployeeLinkedIn"),
                    ["Keywords"]        = StripHtml(F(row, "Keywords")),
                    ["CompanyId"]       = companyId == Guid.Empty ? "" : companyId.ToString()
                };
                toUpdate.Add((existingId, updateFields));
                result.UpdatedCount++;
            }
            else if (!isDuplicate)
            {
                toInsert.Add(new Contact
                {
                    LeadProfileId    = Guid.NewGuid(),
                    CompanyId        = companyId == Guid.Empty ? Guid.NewGuid() : companyId,
                    FirstName        = firstName,
                    LastName         = lastName,
                    Email            = email,
                    Title            = StripHtml(F(row, "Title")),
                    SeniorityLevel   = seniority,
                    Department       = StripHtml(F(row, "Department")),
                    DirectPhone      = phone,
                    EmployeeLinkedIn = F(row, "EmployeeLinkedIn"),
                    Keywords         = StripHtml(F(row, "Keywords")),
                    IsActive         = true,
                    CreatedOnUtc     = DateTime.UtcNow
                });
                result.InsertedCount++;
            }
        }

        // Flush new companies first
        if (newCompanies.Count > 0)
            await _db.SaveChangesAsync();

        // Batch insert contacts (batches of 500)
        for (int i = 0; i < toInsert.Count; i += 500)
        {
            _db.Contacts.AddRange(toInsert.Skip(i).Take(500));
            await _db.SaveChangesAsync();
            _db.ChangeTracker.Clear();
        }

        // Apply updates (load tracked entity, update non-empty fields)
        if (toUpdate.Count > 0)
        {
            var updateIds = toUpdate.Select(u => u.id).ToHashSet();
            var tracked   = await _db.Contacts
                .Where(c => updateIds.Contains(c.LeadProfileId))
                .ToListAsync();
            var trackedMap = tracked.ToDictionary(c => c.LeadProfileId);

            foreach (var (id, fields) in toUpdate)
            {
                if (!trackedMap.TryGetValue(id, out var contact)) continue;
                if (!string.IsNullOrEmpty(fields["FirstName"]))       contact.FirstName       = fields["FirstName"];
                if (!string.IsNullOrEmpty(fields["LastName"]))        contact.LastName        = fields["LastName"];
                if (!string.IsNullOrEmpty(fields["Title"]))           contact.Title           = fields["Title"];
                if (!string.IsNullOrEmpty(fields["SeniorityLevel"]))  contact.SeniorityLevel  = fields["SeniorityLevel"];
                if (!string.IsNullOrEmpty(fields["Department"]))      contact.Department      = fields["Department"];
                if (!string.IsNullOrEmpty(fields["DirectPhone"]))     contact.DirectPhone     = fields["DirectPhone"];
                if (!string.IsNullOrEmpty(fields["EmployeeLinkedIn"])) contact.EmployeeLinkedIn = fields["EmployeeLinkedIn"];
                if (!string.IsNullOrEmpty(fields["Keywords"]))        contact.Keywords        = fields["Keywords"];
                if (fields["CompanyId"] is { Length: > 0 } cIdStr && Guid.TryParse(cIdStr, out var cGuid))
                    contact.CompanyId = cGuid;
            }
            await _db.SaveChangesAsync();
            _db.ChangeTracker.Clear();
        }

        result.Errors = errors;
        return result;
    }

    // ── Company processing ────────────────────────────────────────────────────

    private async Task<ProcessResult> ProcessCompanyRows(
        string[] headers,
        List<string[]> dataRows,
        Dictionary<string, string> mapping,
        FileUpload upload)
    {
        var result = new ProcessResult();
        var errors = new List<string>();

        // Load existing companies for dedup
        var existingByUrl  = await _db.Companies.AsNoTracking()
            .Where(c => c.CompanyURL != "")
            .ToDictionaryAsync(c => c.CompanyURL.ToLowerInvariant(), c => c.CompanyId);
        var existingByName = await _db.Companies.AsNoTracking()
            .Where(c => c.CompanyName != "")
            .ToDictionaryAsync(c => c.CompanyName.ToLowerInvariant(), c => c.CompanyId, StringComparer.OrdinalIgnoreCase);

        var seenUrlsInFile  = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenNamesInFile = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var toInsert = new List<Company>();
        var toUpdate = new List<(Guid id, Dictionary<string, string> fields)>();

        int rowNum = 1;
        foreach (var rawRow in dataRows)
        {
            rowNum++;
            result.RecordCount++;

            var row = BuildRowDict(headers, rawRow, mapping);

            var companyName = StripHtml(F(row, "CompanyName")).Trim();
            var companyUrl  = !string.IsNullOrEmpty(F(row, "CompanyURL")) ? NormalizeUrl(F(row, "CompanyURL")) : "";

            if (string.IsNullOrEmpty(companyName))
            {
                result.InvalidCount++;
                errors.Add($"Row {rowNum}: CompanyName is required.");
                continue;
            }

            var urlKey  = companyUrl.ToLowerInvariant();
            var nameKey = companyName.ToLowerInvariant();

            // Dedup
            bool isDuplicate = false;
            if ((!string.IsNullOrEmpty(urlKey) && seenUrlsInFile.Contains(urlKey)) ||
                seenNamesInFile.Contains(nameKey))
            {
                result.DuplicateCount++;
                isDuplicate = true;
            }
            else
            {
                if (!string.IsNullOrEmpty(urlKey)) seenUrlsInFile.Add(urlKey);
                seenNamesInFile.Add(nameKey);
            }

            result.ValidCount++;

            // Clean fields
            var fields = new Dictionary<string, string>
            {
                ["CompanyName"]     = companyName,
                ["CompanyURL"]      = companyUrl,
                ["Address"]         = StripHtml(F(row, "Address")),
                ["City"]            = StripHtml(F(row, "City")),
                ["State"]           = StripHtml(F(row, "State")),
                ["Country"]         = StripHtml(F(row, "Country")),
                ["ZipCode"]         = F(row, "ZipCode").Trim(),
                ["Phone"]           = NormalizePhone(F(row, "Phone")),
                ["EmployeeSize"]    = NormalizeEmployeeSize(F(row, "EmployeeSize")),
                ["Revenue"]         = StripHtml(F(row, "Revenue")),
                ["IndustryType"]    = StripHtml(F(row, "IndustryType")),
                ["SubIndustry"]     = StripHtml(F(row, "SubIndustry")),
                ["Technology"]      = StripHtml(F(row, "Technology")),
                ["About"]           = StripHtml(F(row, "About")),
                ["CompanyLinkedin"] = F(row, "CompanyLinkedin").Trim(),
                ["SIC_code"]        = F(row, "SIC_code").Trim()
            };

            // Check if exists in DB
            Guid? existingId = null;
            if (!string.IsNullOrEmpty(urlKey) && existingByUrl.TryGetValue(urlKey, out var byUrl))
                existingId = byUrl;
            else if (existingByName.TryGetValue(nameKey, out var byName))
                existingId = byName;

            if (!isDuplicate && existingId.HasValue)
            {
                toUpdate.Add((existingId.Value, fields));
                result.UpdatedCount++;
            }
            else if (!isDuplicate)
            {
                toInsert.Add(new Company
                {
                    CompanyId       = Guid.NewGuid(),
                    CompanyName     = fields["CompanyName"],
                    CompanyURL      = fields["CompanyURL"],
                    Address         = fields["Address"],
                    City            = fields["City"],
                    State           = fields["State"],
                    Country         = fields["Country"],
                    ZipCode         = fields["ZipCode"],
                    Phone           = fields["Phone"],
                    EmployeeSize    = fields["EmployeeSize"],
                    Revenue         = fields["Revenue"],
                    IndustryType    = fields["IndustryType"],
                    SubIndustry     = fields["SubIndustry"],
                    Technology      = fields["Technology"],
                    About           = fields["About"],
                    CompanyLinkedin = fields["CompanyLinkedin"],
                    SIC_code        = fields["SIC_code"],
                    IsActive        = true,
                    CreatedOnUtc    = DateTime.UtcNow
                });
                result.InsertedCount++;
            }
        }

        // Batch insert
        for (int i = 0; i < toInsert.Count; i += 500)
        {
            _db.Companies.AddRange(toInsert.Skip(i).Take(500));
            await _db.SaveChangesAsync();
            _db.ChangeTracker.Clear();
        }

        // Apply updates
        if (toUpdate.Count > 0)
        {
            var updateIds = toUpdate.Select(u => u.id).ToHashSet();
            var tracked   = await _db.Companies
                .Where(c => updateIds.Contains(c.CompanyId))
                .ToListAsync();
            var trackedMap = tracked.ToDictionary(c => c.CompanyId);

            foreach (var (id, f) in toUpdate)
            {
                if (!trackedMap.TryGetValue(id, out var company)) continue;
                if (!string.IsNullOrEmpty(f["CompanyURL"]))      company.CompanyURL      = f["CompanyURL"];
                if (!string.IsNullOrEmpty(f["Address"]))         company.Address         = f["Address"];
                if (!string.IsNullOrEmpty(f["City"]))            company.City            = f["City"];
                if (!string.IsNullOrEmpty(f["State"]))           company.State           = f["State"];
                if (!string.IsNullOrEmpty(f["Country"]))         company.Country         = f["Country"];
                if (!string.IsNullOrEmpty(f["ZipCode"]))         company.ZipCode         = f["ZipCode"];
                if (!string.IsNullOrEmpty(f["Phone"]))           company.Phone           = f["Phone"];
                if (!string.IsNullOrEmpty(f["EmployeeSize"]))    company.EmployeeSize    = f["EmployeeSize"];
                if (!string.IsNullOrEmpty(f["Revenue"]))         company.Revenue         = f["Revenue"];
                if (!string.IsNullOrEmpty(f["IndustryType"]))    company.IndustryType    = f["IndustryType"];
                if (!string.IsNullOrEmpty(f["SubIndustry"]))     company.SubIndustry     = f["SubIndustry"];
                if (!string.IsNullOrEmpty(f["Technology"]))      company.Technology      = f["Technology"];
                if (!string.IsNullOrEmpty(f["About"]))           company.About           = f["About"];
                if (!string.IsNullOrEmpty(f["CompanyLinkedin"])) company.CompanyLinkedin = f["CompanyLinkedin"];
                if (!string.IsNullOrEmpty(f["SIC_code"]))        company.SIC_code        = f["SIC_code"];
            }
            await _db.SaveChangesAsync();
            _db.ChangeTracker.Clear();
        }

        result.Errors = errors;
        return result;
    }

    // ══════════════════════════════════════════════════════════════════════════
    // STEP 5 — Get upload history (enhanced)
    // ══════════════════════════════════════════════════════════════════════════

    [HttpGet, Route("GetFileUploadHistory")]
    public async Task<IActionResult> GetFileUploadHistory(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? uploadType = null,
        [FromQuery] string? status = null)
    {
        var userId   = GetUserId();
        var tenantId = GetTenantId();

        var query = _db.FileUploads
            .Where(f => f.TenantId == tenantId || f.CreatedBy == userId);

        if (!string.IsNullOrWhiteSpace(uploadType))
            query = query.Where(f => f.UploadType == uploadType);

        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(f => f.Status == status);

        var total = await query.CountAsync();

        var uploads = await query
            .OrderByDescending(f => f.CreatedOnUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        var result = uploads.Select(f => new
        {
            f.FileUploadId,
            f.FileName,
            f.FileSize,
            f.RecordCount,
            f.ValidCount,
            f.InvalidCount,
            f.DuplicateCount,
            f.Status,
            f.UploadType,
            f.CreatedOnUtc,
            FileSizeFormatted = FormatFileSize(f.FileSize)
        });

        return Ok(new
        {
            Uploads  = result,
            Total    = total,
            Page     = page,
            PageSize = pageSize,
            TotalPages = (int)Math.Ceiling(total / (double)pageSize)
        });
    }

    // ── DTOs ──────────────────────────────────────────────────────────────────

    private class ProcessResult
    {
        public int RecordCount   { get; set; }
        public int ValidCount    { get; set; }
        public int InvalidCount  { get; set; }
        public int DuplicateCount { get; set; }
        public int InsertedCount  { get; set; }
        public int UpdatedCount   { get; set; }
        public List<string> Errors { get; set; } = new();
    }

    public class AutoMapRequest
    {
        public List<string> Headers    { get; set; } = new();
        public string?      UploadType { get; set; }
    }
}
