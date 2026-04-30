namespace InfoJoy.Api.Middleware;

public class RateLimitMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<RateLimitMiddleware> _logger;

    // (path-prefix, max-requests, window-seconds, key-by: "ip" or "user")
    private static readonly (string Prefix, int Max, int WindowSec, string KeyBy)[] Rules =
    [
        // ── Auth ──────────────────────────────────────────────────────────
        ("/IsEmailRegistered",        5,   60, "ip"),
        ("/Register",                 3,   60, "ip"),
        ("/ForgotPassword",           3,  300, "ip"),
        ("/ResetPassword",            5,   60, "ip"),
        ("/GetUserContext",            5,   60, "ip"),
        ("/RefreshToken",            10,   60, "ip"),
        ("/ValidateResetToken",       5,   60, "ip"),
        ("/VerifyEmail",              5,   60, "ip"),
        ("/Setup2FA",                 5,   60, "user"),
        ("/Verify2FA",               10,   60, "user"),
        // ── Search ────────────────────────────────────────────────────────
        ("/GetContactSearch",        60,   60, "user"),
        ("/GetContactSearchSorted",  60,   60, "user"),
        ("/GetAccountsSearch",       60,   60, "user"),
        ("/GetAccountsSearchSorted", 60,   60, "user"),
        ("/SemanticSearch",          20,   60, "user"),
        ("/GetLookalikesCompanies",  20,   60, "user"),
        ("/GetLookalikesContacts",   20,   60, "user"),
        ("/GetBuyingCommittee",      20,   60, "user"),
        ("/GetDecisionMakers",       20,   60, "user"),
        ("/GetAccountBasedCommittee",10,   60, "user"),
        // ── Export ────────────────────────────────────────────────────────
        ("/ExportContacts",           3,   60, "user"),
        ("/ExportCompanies",          3,   60, "user"),
        // ── Billing / Stripe ──────────────────────────────────────────────
        ("/Subscribe",                3,  300, "user"),
        ("/CancelSubscription",       2,  300, "user"),
        // ── Upload ────────────────────────────────────────────────────────
        ("/UploadSuppressionCSV",     5,   60, "user"),
        ("/UploadProfilePhoto",       5,   60, "user"),
    ];

    public RateLimitMiddleware(RequestDelegate next, ILogger<RateLimitMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext ctx, Services.IRedisService redis)
    {
        var path = ctx.Request.Path.Value ?? "";
        var rule = Rules.FirstOrDefault(r => path.StartsWith(r.Prefix, StringComparison.OrdinalIgnoreCase));

        if (rule == default)
        {
            await _next(ctx);
            return;
        }

        var keyPart = rule.KeyBy == "ip"
            ? ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown"
            : ctx.User?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        var redisKey = $"rl:{path}:{keyPart}";
        var count = await redis.IncrementAsync(redisKey, TimeSpan.FromSeconds(rule.WindowSec));

        ctx.Response.Headers.Append("X-RateLimit-Limit", rule.Max.ToString());
        ctx.Response.Headers.Append("X-RateLimit-Remaining", Math.Max(0, rule.Max - count).ToString());

        if (count > rule.Max)
        {
            _logger.LogWarning("Rate limit hit: {Path} by {Key}", path, keyPart);
            ctx.Response.StatusCode = 429;
            ctx.Response.ContentType = "application/json";
            await ctx.Response.WriteAsync("{\"error\":\"Too many requests. Please slow down.\",\"retryAfterSeconds\":" + rule.WindowSec + "}");
            return;
        }

        await _next(ctx);
    }
}
