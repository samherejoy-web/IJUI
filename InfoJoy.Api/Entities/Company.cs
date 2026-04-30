namespace InfoJoy.Api.Entities;

public class Company
{
    public Guid CompanyId { get; set; } = Guid.NewGuid();
    public string CompanyName { get; set; } = "";
    public string CompanyURL { get; set; } = "";
    public string Address { get; set; } = "";
    public string City { get; set; } = "";
    public string State { get; set; } = "";
    public string Country { get; set; } = "";
    public string ZipCode { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Fax { get; set; } = "";
    public string EmployeeSize { get; set; } = "";
    public string Revenue { get; set; } = "";
    public string IndustryType { get; set; } = "";
    public string SubIndustry { get; set; } = "";
    public string Technology { get; set; } = "";
    public string About { get; set; } = "";
    public string CompanyLinkedin { get; set; } = "";
    public string CompanyFacebook { get; set; } = "";
    public string CompanyTwitter { get; set; } = "";
    public string SIC_code { get; set; } = "";
    public string RegionCode { get; set; } = "";
    public bool IsActive { get; set; } = true;
    public DateTime CreatedOnUtc { get; set; } = DateTime.UtcNow;
    public ICollection<Contact> Contacts { get; set; } = new List<Contact>();
}
