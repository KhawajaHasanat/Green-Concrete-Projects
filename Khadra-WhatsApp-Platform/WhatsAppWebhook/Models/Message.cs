using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace WhatsAppWebhook.Models;

public class Message
{
    [Key]
    public int Id { get; set; }

    /// <summary>The unique message ID from Meta/WhatsApp</summary>
    [MaxLength(100)]
    public string? WhatsAppMessageId { get; set; }

    [ForeignKey(nameof(Contact))]
    public int ContactId { get; set; }

    [Required]
    [MaxLength(20)]
    public string FromNumber { get; set; } = string.Empty;

    [Required]
    [MaxLength(20)]
    public string ToNumber { get; set; } = string.Empty;

    [Required]
    public string Body { get; set; } = string.Empty;

    /// <summary>text | image | audio | video | document | location | sticker</summary>
    [MaxLength(20)]
    public string MessageType { get; set; } = "text";

    /// <summary>incoming | outgoing</summary>
    [MaxLength(20)]
    public string Direction { get; set; } = "incoming";

    /// <summary>received | sent | delivered | read | failed</summary>
    [MaxLength(20)]
    public string Status { get; set; } = "received";

    public DateTime ReceivedAt { get; set; } = DateTime.UtcNow;

    public DateTime? SentAt { get; set; }

    /// <summary>Full raw JSON payload from Meta (for debugging)</summary>
    public string? RawPayload { get; set; }

    // Navigation Property
    public Contact Contact { get; set; } = null!;
}
