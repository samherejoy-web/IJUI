namespace InfoJoy.Api.Entities;

public class FileUpload
{
    public Guid FileUploadId { get; set; } = Guid.NewGuid();
    public string FileName { get; set; } = "";
    public long FileSize { get; set; }
    public int RecordCount { get; set; }
    public int ValidCount { get; set; }
    public int InvalidCount { get; set; }
    public int DuplicateCount { get; set; }
    public string Status { get; set; } = "Processing";
    public string UploadType { get; set; } = "Contact";
    public string CreatedBy { get; set; } = "";
    public string TenantId { get; set; } = "";
    public DateTime CreatedOnUtc { get; set; } = DateTime.UtcNow;
}
