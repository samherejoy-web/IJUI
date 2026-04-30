namespace InfoJoy.Api.Entities;

public class ContactReveal
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string TenantId { get; set; } = "";
    public string UserId { get; set; } = "";
    public Guid LeadProfileId { get; set; }
    public bool EmailRevealed { get; set; } = false;
    public bool PhoneRevealed { get; set; } = false;
    public int CreditsUsed { get; set; } = 0;
    public DateTime RevealedOnUtc { get; set; } = DateTime.UtcNow;
}
