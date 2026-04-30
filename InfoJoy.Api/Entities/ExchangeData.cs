namespace InfoJoy.Api.Entities;

public class ExchangeData
{
    public Guid ExchangeDataId { get; set; } = Guid.NewGuid();
    public string TenantId { get; set; } = "";
    public string ExchangeDataName { get; set; } = "";
    public int RecordCount { get; set; }
    public int ValidCount { get; set; }
    public int InvalidCount { get; set; }
    public int DuplicateCount { get; set; }
    public decimal CreditScore { get; set; }
    public bool IsFileGenerated { get; set; }
    public bool IsCreditGiven { get; set; }
    public string AzureStorageLink { get; set; } = "";
    public DateTime UploadOnUtc { get; set; } = DateTime.UtcNow;
}
