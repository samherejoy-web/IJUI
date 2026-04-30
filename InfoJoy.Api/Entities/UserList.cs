namespace InfoJoy.Api.Entities;

public class UserList
{
    public Guid ListId { get; set; } = Guid.NewGuid();
    public string ListName { get; set; } = "";
    public string CreatedBy { get; set; } = "";
    public string TenantId { get; set; } = "";
    public bool IsLeadList { get; set; } = true;
    public int RecordCount { get; set; } = 0;
    public DateTime CreatedOnUtc { get; set; } = DateTime.UtcNow;
    public ICollection<UserListItem> Items { get; set; } = new List<UserListItem>();
}

public class UserListItem
{
    public Guid ItemId { get; set; } = Guid.NewGuid();
    public Guid ListId { get; set; }
    public Guid LeadProfileId { get; set; }
    public DateTime AddedOnUtc { get; set; } = DateTime.UtcNow;
    public UserList? List { get; set; }
}
