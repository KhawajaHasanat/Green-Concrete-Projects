namespace CRM.Data.Entities;

public class Document
{
    public int Id { get; set; }
    public string LinkedEntityType { get; set; } = string.Empty; // "Lead" | "Project" | "Quotation"
    public int LinkedEntityId { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;
    public string? ContentType { get; set; }
    public long FileSizeBytes { get; set; }
    public string? Description { get; set; }
    public int? UploadedByUserId { get; set; }
    public DateTime UploadedAt { get; set; } = DateTime.UtcNow;
}
