namespace InfoJoy.Api.Entities;

public class Download
{
    public Guid MyDownloadsId { get; set; } = Guid.NewGuid();
    public string DownloadName { get; set; } = "";
    public int DownloadCount { get; set; }
    public string AzureStorageLink { get; set; } = "";
    public string CreatedBy { get; set; } = "";
    public string TenantId { get; set; } = "";
    public string DownloadType { get; set; } = "Contact";
    public DateTime CreatedOnUtc { get; set; } = DateTime.UtcNow;

    // Export job tracking
    public string ExportStatus { get; set; } = "Ready"; // Queued | Processing | Ready | Failed
    public string? FilePath { get; set; }
    public DateTime? ExpiresOnUtc { get; set; }
    public string? FilterParamsJson { get; set; }
    public int TotalRecords { get; set; } = 0;
}
