namespace InfoJoy.Api.Entities;

public class SuppressionList
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string ListName { get; set; } = "";
    public string ListType { get; set; } = "Email"; // Email | Domain
    public string TenantId { get; set; } = "";
    public string CreatedBy { get; set; } = "";
    public DateTime CreatedOnUtc { get; set; } = DateTime.UtcNow;

    public ICollection<SuppressionRecord> Records { get; set; } = [];
}

public class SuppressionRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ListId { get; set; }
    public string Value { get; set; } = ""; // email or domain
    public DateTime CreatedOnUtc { get; set; } = DateTime.UtcNow;

    public SuppressionList List { get; set; } = null!;
}
