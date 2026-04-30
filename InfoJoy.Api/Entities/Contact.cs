namespace InfoJoy.Api.Entities;

public class Contact
{
    public Guid LeadProfileId { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string Email { get; set; } = "";
    public string Title { get; set; } = "";
    public string SeniorityLevel { get; set; } = "";
    public string Department { get; set; } = "";
    public string DirectPhone { get; set; } = "";
    public string Extension { get; set; } = "";
    public string EmployeeLinkedIn { get; set; } = "";
    public string EmployeeFacebook { get; set; } = "";
    public string EmployeeTwitter { get; set; } = "";
    public string TimeZone { get; set; } = "";
    public string Keywords { get; set; } = "";
    public bool IsActive { get; set; } = true;
    public DateTime CreatedOnUtc { get; set; } = DateTime.UtcNow;
    public Company? Company { get; set; }
}
