namespace InfoJoy.Api.Entities;

public class Activity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Description { get; set; } = "";
    public string EntityId { get; set; } = "";
    public string EntityType { get; set; } = ""; // Contact | Company | List | Export
    public string UserId { get; set; } = "";
    public string TenantId { get; set; } = "";
    public DateTime CreatedOnUtc { get; set; } = DateTime.UtcNow;
}
