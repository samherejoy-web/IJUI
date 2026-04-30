namespace InfoJoy.Api.Entities;

public class UserSequence
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string UserId { get; set; } = "";
    public string EntityType { get; set; } = "Contact"; // Contact | Company
    public string ColumnsJson { get; set; } = "[]"; // ordered column names
    public DateTime UpdatedOnUtc { get; set; } = DateTime.UtcNow;
}
