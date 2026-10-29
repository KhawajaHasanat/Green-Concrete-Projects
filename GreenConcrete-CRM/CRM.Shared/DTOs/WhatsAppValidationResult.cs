namespace CRM.Shared.DTOs;

public class WhatsAppValidationResult
{
    public string OriginalPhone { get; set; } = string.Empty;
    public string CleanNumber { get; set; } = string.Empty;
    public string FormattedPhone { get; set; } = string.Empty;
    public bool IsValidPhone { get; set; }
    public bool IsOnWhatsApp { get; set; }
    public string PhoneType { get; set; } = "Unknown"; // "Mobile", "Landline", "TollFree", "Invalid"
    public string Country { get; set; } = string.Empty;
    public string Region { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public string SuggestedAction { get; set; } = "WhatsApp"; // "WhatsApp", "Call", "Email", "None"
}
