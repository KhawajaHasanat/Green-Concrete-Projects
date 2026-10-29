using System.ComponentModel.DataAnnotations;

namespace WhatsAppWebhook.Models;

public class Ticket
{
    [Key]
    public int Id { get; set; }

    [Required]
    [MaxLength(50)]
    public string TicketNumber { get; set; } = string.Empty; // e.g. GC-QT-001234

    [Required]
    [MaxLength(20)]
    public string PhoneNumber { get; set; } = string.Empty;

    [MaxLength(100)]
    public string CustomerName { get; set; } = string.Empty;

    [MaxLength(50)]
    public string Category { get; set; } = string.Empty; // Quote, Booking, Delivery, Change, Cancel, Urgent, QC, Accounts, Complaint, Callback

    [MaxLength(50)]
    public string Department { get; set; } = string.Empty; // Sales, Operations, Quality Control, Accounts, Customer Service

    [MaxLength(50)]
    public string Status { get; set; } = "Open"; // Open, Waiting for Agent, Awaiting Review, In Progress, Resolved

    [MaxLength(500)]
    public string Summary { get; set; } = string.Empty;

    public string DetailsJson { get; set; } = "{}";

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime? ResolvedAt { get; set; }
}
