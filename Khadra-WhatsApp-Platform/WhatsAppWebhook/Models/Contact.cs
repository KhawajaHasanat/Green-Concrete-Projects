using System.ComponentModel.DataAnnotations;

namespace WhatsAppWebhook.Models;

public class Contact
{
    [Key]
    public int Id { get; set; }

    [Required]
    [MaxLength(20)]
    public string PhoneNumber { get; set; } = string.Empty;

    [MaxLength(100)]
    public string? Name { get; set; }

    [MaxLength(50)]
    public string? WhatsAppId { get; set; }

    public DateTime FirstContactAt { get; set; } = DateTime.UtcNow;

    public DateTime LastContactAt { get; set; } = DateTime.UtcNow;

    public bool IsActive { get; set; } = true;

    // Navigation Property
    public ICollection<Message> Messages { get; set; } = new List<Message>();
}
