using System;
using System.Collections.Generic;

namespace Khadra.Dashboard.Models;

public class DashboardUser
{
    public int Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string PasswordHash { get; set; } = string.Empty;
    public string Role { get; set; } = "Admin";
    public string Department { get; set; } = "All"; // All, Sales, Operations, Helpdesk
    public string AllowedPages { get; set; } = "[\"dashboard\",\"queries\",\"users\"]";
    public bool IsActive { get; set; } = true;
    public bool CanBypass24hWindow { get; set; } = false;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastLoginAt { get; set; }
}

public class Contact
{
    public int Id { get; set; }
    public string PhoneNumber { get; set; } = string.Empty;
    public string? Name { get; set; }
    public string? WhatsAppId { get; set; }
    public DateTime FirstContactAt { get; set; } = DateTime.UtcNow;
    public DateTime LastContactAt { get; set; } = DateTime.UtcNow;
    public bool IsActive { get; set; } = true;
}

public class Message
{
    public int Id { get; set; }
    public int ContactId { get; set; }
    public string? WhatsAppMessageId { get; set; }
    public string FromNumber { get; set; } = string.Empty;
    public string ToNumber { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public string MessageType { get; set; } = "text";
    public string Direction { get; set; } = "incoming";
    public string Status { get; set; } = "received";
    public DateTime ReceivedAt { get; set; } = DateTime.UtcNow;
}

public class Ticket
{
    public int Id { get; set; }
    public string TicketNumber { get; set; } = string.Empty;
    public string PhoneNumber { get; set; } = string.Empty;
    public string? CustomerName { get; set; }
    public string? Category { get; set; }
    public string? Department { get; set; }
    public string Status { get; set; } = "Open";
    public string? Summary { get; set; }
    public string? DetailsJson { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ResolvedAt { get; set; }
}

public class InquiryItemDto
{
    public int ContactId { get; set; }
    public string PhoneNumber { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string? CompanyName { get; set; }
    public string Department { get; set; } = "General";
    public string Status { get; set; } = "OpenQueue"; // OpenQueue, InProgress, Resolved
    public string? LastMessageText { get; set; }
    public DateTime LastMessageTime { get; set; } = DateTime.UtcNow;
    public int? TicketId { get; set; }
    public string? TicketNumber { get; set; }
    public string? TicketSummary { get; set; }
    public string? AssignedAgentName { get; set; }
    public int UnreadCount { get; set; }
    public DateTime? LastIncomingTime { get; set; }
    public bool IsInside24hWindow => LastIncomingTime.HasValue && (DateTime.UtcNow - LastIncomingTime.Value).TotalHours < 24;
    public TimeSpan? RemainingWindowTime => LastIncomingTime.HasValue 
        ? (TimeSpan.FromHours(24) - (DateTime.UtcNow - LastIncomingTime.Value)) 
        : null;
    public string WindowRemainingLabel
    {
        get
        {
            if (!LastIncomingTime.HasValue) return "Expired";
            var rem = RemainingWindowTime;
            if (!rem.HasValue || rem.Value <= TimeSpan.Zero) return "Expired";
            int h = (int)rem.Value.TotalHours;
            int m = rem.Value.Minutes;
            return $"{h}h {m}m left";
        }
    }
}

public class TicketItemDto
{
    public int Id { get; set; }
    public string TicketNumber { get; set; } = string.Empty;
    public string PhoneNumber { get; set; } = string.Empty;
    public string? CustomerName { get; set; }
    public string? Category { get; set; }
    public string? Department { get; set; }
    public string Status { get; set; } = "Open";
    public string? Summary { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ResolvedAt { get; set; }
}

public class AgenticDraftResult
{
    public string SuggestedText { get; set; } = string.Empty;
    public string DetectedIntent { get; set; } = string.Empty;
    public string Language { get; set; } = "en"; // en or ar
    public string RecommendedAction { get; set; } = string.Empty;
    public string Department { get; set; } = "General";
}

public class MessageItemDto
{
    public int Id { get; set; }
    public string Direction { get; set; } = "incoming"; // incoming, outgoing
    public string FromNumber { get; set; } = string.Empty;
    public string ToNumber { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public string MessageType { get; set; } = "text"; // text, document, image, audio, voice
    public string? MediaUrl { get; set; }
    public string? MediaFileName { get; set; }
    public long? MediaSizeBytes { get; set; }
    public string? RawPayload { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public string Status { get; set; } = "received";
}

public class StagedAttachmentDto
{
    public string FileName { get; set; } = string.Empty;
    public string FileExtension { get; set; } = string.Empty;
    public string MediaType { get; set; } = "document"; // document, image, audio
    public string MimeType { get; set; } = "application/octet-stream";
    public long FileSizeBytes { get; set; }
    public string Base64Data { get; set; } = string.Empty;
    public string? PreviewUrl { get; set; }
}

public class DepartmentSummaryDto
{
    public int TotalOpen { get; set; }

    // Core 3 Departments
    public int SalesCount { get; set; }
    public int OperationsCount { get; set; }
    public int HelpdeskCount { get; set; }

    // Backward compatibility getters/setters
    public int OrderBookingCount 
    { 
        get => SalesCount; 
        set => SalesCount = value; 
    }
    public int OperationSupportCount 
    { 
        get => OperationsCount; 
        set => OperationsCount = value; 
    }
    public int GeneralCount 
    { 
        get => HelpdeskCount; 
        set => HelpdeskCount = value; 
    }

    public int TotalResolved { get; set; }
}

public class DashboardOverviewDto
{
    public int TotalContacts { get; set; }
    public int MessagesToday { get; set; }
    public int IncomingToday { get; set; }
    public int OutgoingToday { get; set; }
    public int OpenTickets { get; set; }
    public int ResolvedTickets { get; set; }
    public int TotalMessagesAllTime { get; set; }
    public DepartmentSummaryDto DeptSummary { get; set; } = new();
    public List<DailyMessageStatDto> DailyTrend { get; set; } = new();
    public List<InquiryItemDto> RecentInquiries { get; set; } = new();
}

public class DailyMessageStatDto
{
    public string DateLabel { get; set; } = string.Empty;
    public int Incoming { get; set; }
    public int Outgoing { get; set; }
    public int Total => Incoming + Outgoing;
}

public class UserFormModel
{
    public int Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string? Password { get; set; }
    public string Role { get; set; } = "SupportAgent";
    public string Department { get; set; } = "All"; // All, Sales, Operations, Helpdesk
    public bool CanAccessDashboard { get; set; } = true;
    public bool CanAccessQueries { get; set; } = true;
    public bool CanAccessUsers { get; set; } = false;
    public bool CanBypass24hWindow { get; set; } = false;
    public bool IsActive { get; set; } = true;
}

public class AgentWorkloadDto
{
    public int UserId { get; set; }
    public string Username { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string Role { get; set; } = "SupportAgent";
    public string Department { get; set; } = "General";
    public DateTime? LastLoginAt { get; set; }
    public int ActiveTicketCount { get; set; }
    public bool IsIdle => ActiveTicketCount == 0;
    public string WorkloadBadgeClass => ActiveTicketCount switch
    {
        0 => "idle-free",
        1 or 2 => "idle-moderate",
        _ => "idle-busy"
    };
    public string WorkloadLabel => ActiveTicketCount switch
    {
        0 => "Idle (0 active chats)",
        1 => "1 active chat",
        _ => $"{ActiveTicketCount} active chats"
    };
    public bool IsRecommended { get; set; }
}

public class SmartTransferResultDto
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public string TargetDepartment { get; set; } = string.Empty;
    public string TargetAgentName { get; set; } = string.Empty;
}

