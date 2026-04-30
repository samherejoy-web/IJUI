using InfoJoy.Api.Data;
using InfoJoy.Api.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Stripe;
using System.Security.Claims;

namespace InfoJoy.Api.Controllers;

[ApiController]
[Route("")]
public class BillingController : ControllerBase
{
    private readonly InfoJoyContext _db;
    private readonly IConfiguration _config;
    private readonly ILogger<BillingController> _logger;

    public BillingController(InfoJoyContext db, IConfiguration config, ILogger<BillingController> logger)
    {
        _db = db;
        _config = config;
        _logger = logger;
    }

    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
    private string TenantId => User.FindFirstValue("tenantId") ?? "";

    public record SubscribeRequest(Guid PlanId, string PaymentMethodId);
    public record ChangePlanRequest(Guid NewPlanId);
    public record UpdatePaymentMethodRequest(string PaymentMethodId);

    // ── Plans (public) ─────────────────────────────────────────────────────
    [HttpGet, Route("GetPlans")]
    public async Task<IActionResult> GetPlans()
    {
        var plans = await _db.SubscriptionPlans.AsNoTracking()
            .Where(p => p.IsActive)
            .OrderBy(p => p.Price)
            .Select(p => new {
                p.Id, p.PlanName, p.Price, p.DownloadLimit, p.ViewLimit,
                p.UsersLimit, p.FeaturesJson, p.StripePriceId
            })
            .ToListAsync();
        return Ok(new { Plans = plans });
    }

    // ── Current plan (Authorize) ───────────────────────────────────────────
    [HttpGet, Route("GetCurrentPlan"), Authorize]
    public async Task<IActionResult> GetCurrentPlan()
    {
        var tenant = await _db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.TenantId == TenantId);
        if (tenant == null) return NotFound();

        var subscription = await _db.TenantSubscriptions.AsNoTracking()
            .Include(s => s.Plan)
            .FirstOrDefaultAsync(s => s.TenantId == TenantId);

        var downloadCount = await _db.Downloads.CountAsync(d => d.TenantId == TenantId);

        return Ok(new {
            Tenant = new { tenant.TenantId, tenant.TenantName, tenant.IsTrialActive, tenant.TrialEndsOnUtc, tenant.AvailableCredit },
            Subscription = subscription == null ? null : new {
                subscription.Id, subscription.Status, subscription.ValidFrom, subscription.ValidTo,
                Plan = new {
                    subscription.Plan.Id, subscription.Plan.PlanName, subscription.Plan.Price,
                    subscription.Plan.DownloadLimit, subscription.Plan.UsersLimit
                }
            },
            Usage = new { DownloadCount = downloadCount, DownloadLimit = subscription?.Plan?.DownloadLimit ?? 0 }
        });
    }

    // ── Subscribe ──────────────────────────────────────────────────────────
    [HttpPost, Route("Subscribe"), Authorize]
    public async Task<IActionResult> Subscribe([FromBody] SubscribeRequest req)
    {
        var plan = await _db.SubscriptionPlans.FindAsync(req.PlanId);
        if (plan == null) return NotFound(new { message = "Plan not found." });

        var stripeKey = _config["Stripe:SecretKey"];
        if (string.IsNullOrEmpty(stripeKey))
            return BadRequest(new { message = "Stripe is not configured." });

        StripeConfiguration.ApiKey = stripeKey;

        var tenant = await _db.Tenants.FirstOrDefaultAsync(t => t.TenantId == TenantId);
        if (tenant == null) return NotFound(new { message = "Tenant not found." });

        try
        {
            // Create/get Stripe customer
            if (string.IsNullOrEmpty(tenant.StripeCustomerId))
            {
                var customerService = new CustomerService();
                var customer = await customerService.CreateAsync(new CustomerCreateOptions
                {
                    Email = User.FindFirstValue(ClaimTypes.Email),
                    Name = tenant.TenantName,
                    PaymentMethod = req.PaymentMethodId,
                    InvoiceSettings = new CustomerInvoiceSettingsOptions { DefaultPaymentMethod = req.PaymentMethodId }
                });
                tenant.StripeCustomerId = customer.Id;
            }

            // Create subscription
            var subscriptionService = new SubscriptionService();
            var stripeSubscription = await subscriptionService.CreateAsync(new SubscriptionCreateOptions
            {
                Customer = tenant.StripeCustomerId,
                Items = [new SubscriptionItemOptions { Price = plan.StripePriceId }],
                PaymentBehavior = "default_incomplete",
                Expand = ["latest_invoice.payment_intent"]
            });

            // Upsert local subscription record
            var sub = await _db.TenantSubscriptions.FirstOrDefaultAsync(s => s.TenantId == TenantId) ?? new TenantSubscription { TenantId = TenantId };
            sub.PlanId = req.PlanId;
            sub.StripeCustomerId = tenant.StripeCustomerId;
            sub.StripeSubscriptionId = stripeSubscription.Id;
            sub.Status = stripeSubscription.Status;
            sub.ValidFrom = DateTime.UtcNow;
            sub.ValidTo = DateTime.UtcNow.AddMonths(1);
            if (sub.Id == Guid.Empty) _db.TenantSubscriptions.Add(sub);

            tenant.PlanId = req.PlanId;
            tenant.SubscriptionName = plan.PlanName;
            tenant.IsTrialActive = false;
            await _db.SaveChangesAsync();

            return Ok(new {
                SubscriptionId = stripeSubscription.Id,
                Status = stripeSubscription.Status,
                ClientSecret = (stripeSubscription.LatestInvoice?.PaymentIntent as PaymentIntent)?.ClientSecret
            });
        }
        catch (StripeException ex)
        {
            _logger.LogError(ex, "Stripe error during Subscribe for tenant {TenantId}", TenantId);
            return BadRequest(new { message = ex.StripeError?.Message ?? "Stripe payment failed." });
        }
    }

    // ── Cancel subscription ────────────────────────────────────────────────
    [HttpPost, Route("CancelSubscription"), Authorize]
    public async Task<IActionResult> CancelSubscription()
    {
        var sub = await _db.TenantSubscriptions.FirstOrDefaultAsync(s => s.TenantId == TenantId);
        if (sub == null) return NotFound(new { message = "No active subscription found." });

        var stripeKey = _config["Stripe:SecretKey"];
        if (!string.IsNullOrEmpty(stripeKey) && !string.IsNullOrEmpty(sub.StripeSubscriptionId))
        {
            StripeConfiguration.ApiKey = stripeKey;
            var service = new SubscriptionService();
            await service.CancelAsync(sub.StripeSubscriptionId, new SubscriptionCancelOptions { InvoiceNow = false, Prorate = false });
        }

        sub.Status = "Cancelled";
        await _db.SaveChangesAsync();

        return Ok(new { message = "Subscription cancelled at period end." });
    }

    // ── Payment history ────────────────────────────────────────────────────
    [HttpGet, Route("GetPaymentHistory"), Authorize]
    public async Task<IActionResult> GetPaymentHistory([FromQuery] int page = 1, [FromQuery] int pageSize = 10)
    {
        pageSize = Math.Clamp(pageSize, 1, 50);
        page = Math.Max(1, page);

        var total = await _db.PaymentHistories.CountAsync(p => p.TenantId == TenantId);
        var payments = await _db.PaymentHistories.AsNoTracking()
            .Where(p => p.TenantId == TenantId)
            .OrderByDescending(p => p.CreatedOnUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return Ok(new { Payments = payments, Total = total, Page = page, PageSize = pageSize });
    }

    // ── Stripe Webhook ─────────────────────────────────────────────────────
    [HttpPost, Route("StripeWebhook")]
    public async Task<IActionResult> StripeWebhook()
    {
        var webhookSecret = _config["Stripe:WebhookSecret"];
        if (string.IsNullOrEmpty(webhookSecret))
            return Ok(); // not configured — skip

        StripeConfiguration.ApiKey = _config["Stripe:SecretKey"];

        string json;
        using (var reader = new System.IO.StreamReader(HttpContext.Request.Body))
            json = await reader.ReadToEndAsync();

        try
        {
            var stripeEvent = EventUtility.ConstructEvent(json,
                Request.Headers["Stripe-Signature"], webhookSecret);

            switch (stripeEvent.Type)
            {
                case "invoice.payment_succeeded":
                    {
                        var invoice = stripeEvent.Data.Object as Invoice;
                        if (invoice == null) break;
                        var sub = await _db.TenantSubscriptions.FirstOrDefaultAsync(s => s.StripeSubscriptionId == invoice.SubscriptionId);
                        if (sub != null)
                        {
                            sub.Status = "Active";
                            sub.ValidTo = DateTime.UtcNow.AddMonths(1);
                            _db.PaymentHistories.Add(new PaymentHistory
                            {
                                TenantId = sub.TenantId,
                                Amount = invoice.AmountPaid / 100m,
                                Currency = invoice.Currency,
                                StripePaymentIntentId = invoice.PaymentIntentId ?? "",
                                Status = "Succeeded",
                                Description = $"Invoice {invoice.Id}"
                            });
                            await _db.SaveChangesAsync();
                        }
                        break;
                    }
                case "customer.subscription.deleted":
                    {
                        var stripeSub = stripeEvent.Data.Object as Stripe.Subscription;
                        if (stripeSub == null) break;
                        var sub = await _db.TenantSubscriptions.FirstOrDefaultAsync(s => s.StripeSubscriptionId == stripeSub.Id);
                        if (sub != null) { sub.Status = "Cancelled"; await _db.SaveChangesAsync(); }
                        break;
                    }
                case "invoice.payment_failed":
                    {
                        var invoice = stripeEvent.Data.Object as Invoice;
                        if (invoice == null) break;
                        var sub = await _db.TenantSubscriptions.FirstOrDefaultAsync(s => s.StripeSubscriptionId == invoice.SubscriptionId);
                        if (sub != null) { sub.Status = "PastDue"; await _db.SaveChangesAsync(); }
                        break;
                    }
            }

            return Ok();
        }
        catch (StripeException ex)
        {
            _logger.LogWarning(ex, "Stripe webhook signature verification failed");
            return BadRequest();
        }
    }
}
