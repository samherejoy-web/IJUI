namespace InfoJoy.Api.Entities;

public class SavedSearch
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string SearchType { get; set; } = "Contact"; // Contact | Company
    public string ParamsJson { get; set; } = "{}";
    public string UserId { get; set; } = "";
    public string TenantId { get; set; } = "";
    public DateTime CreatedOnUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedOnUtc { get; set; } = DateTime.UtcNow;
}
