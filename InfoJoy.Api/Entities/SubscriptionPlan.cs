namespace InfoJoy.Api.Entities;

public class SubscriptionPlan
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string PlanName { get; set; } = "";
    public decimal Price { get; set; } = 0;
    public int DownloadLimit { get; set; } = 0;   // -1 = unlimited
    public int ViewLimit { get; set; } = 0;         // -1 = unlimited
    public int UsersLimit { get; set; } = 1;
    public string FeaturesJson { get; set; } = "[]";
    public bool IsActive { get; set; } = true;
    public string StripePriceId { get; set; } = ""; // Stripe price ID for checkout
    public DateTime CreatedOnUtc { get; set; } = DateTime.UtcNow;
}

public class TenantSubscription
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string TenantId { get; set; } = "";
    public Guid PlanId { get; set; }
    public string StripeCustomerId { get; set; } = "";
    public string StripeSubscriptionId { get; set; } = "";
    public string Status { get; set; } = "Active"; // Active | Cancelled | PastDue | Trialing
    public DateTime ValidFrom { get; set; } = DateTime.UtcNow;
    public DateTime ValidTo { get; set; } = DateTime.UtcNow.AddYears(1);
    public DateTime CreatedOnUtc { get; set; } = DateTime.UtcNow;

    public SubscriptionPlan Plan { get; set; } = null!;
}

public class PaymentHistory
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string TenantId { get; set; } = "";
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "usd";
    public string StripePaymentIntentId { get; set; } = "";
    public string Status { get; set; } = "Succeeded"; // Succeeded | Failed | Refunded
    public string Description { get; set; } = "";
    public DateTime CreatedOnUtc { get; set; } = DateTime.UtcNow;
}
