namespace InfoJoy.Api.Entities;

public class Tenant
{
    public string TenantId { get; set; } = Guid.NewGuid().ToString();
    public string TenantName { get; set; } = "";
    public string OwnerId { get; set; } = "";
    public string SubscriptionName { get; set; } = "Professional";
    public int AvailableCredit { get; set; } = 1000;
    public int UserLimit { get; set; } = 5;
    public DateTime ValidityStartFrom { get; set; } = DateTime.UtcNow;
    public DateTime ValidityEndOn { get; set; } = DateTime.UtcNow.AddYears(1);
    public string SubscriptionStatus { get; set; } = "Active";
    public bool IsActive { get; set; } = true;
    public DateTime CreatedOnUtc { get; set; } = DateTime.UtcNow;

    // Stripe / billing
    public string? StripeCustomerId { get; set; }
    public Guid? PlanId { get; set; }
    public bool IsTrialActive { get; set; } = true;
    public DateTime? TrialEndsOnUtc { get; set; } = DateTime.UtcNow.AddDays(14);
}
