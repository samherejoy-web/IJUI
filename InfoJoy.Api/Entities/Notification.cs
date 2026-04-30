namespace InfoJoy.Api.Entities;

public class Notification
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Title { get; set; } = "";
    public string Message { get; set; } = "";
    public string Type { get; set; } = "Info"; // Info | Warning | Success | Billing
    public bool IsRead { get; set; } = false;
    public string? ActionUrl { get; set; }
    public string UserId { get; set; } = "";
    public string TenantId { get; set; } = "";
    public DateTime CreatedOnUtc { get; set; } = DateTime.UtcNow;
}
