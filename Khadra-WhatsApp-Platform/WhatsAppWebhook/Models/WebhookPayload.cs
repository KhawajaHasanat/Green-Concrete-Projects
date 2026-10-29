using System.Text.Json.Serialization;

namespace WhatsAppWebhook.Models;

// ─── Root Payload ──────────────────────────────────────────────────────────────
public class WebhookPayload
{
    [JsonPropertyName("object")]
    public string Object { get; set; } = string.Empty;

    [JsonPropertyName("entry")]
    public List<Entry> Entry { get; set; } = new();
}

// ─── Entry ────────────────────────────────────────────────────────────────────
public class Entry
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("changes")]
    public List<Change> Changes { get; set; } = new();
}

// ─── Change ───────────────────────────────────────────────────────────────────
public class Change
{
    [JsonPropertyName("value")]
    public ChangeValue Value { get; set; } = new();

    [JsonPropertyName("field")]
    public string Field { get; set; } = string.Empty;
}

// ─── Change Value ─────────────────────────────────────────────────────────────
public class ChangeValue
{
    [JsonPropertyName("messaging_product")]
    public string MessagingProduct { get; set; } = string.Empty;

    [JsonPropertyName("metadata")]
    public Metadata Metadata { get; set; } = new();

    [JsonPropertyName("contacts")]
    public List<ContactInfo>? Contacts { get; set; }

    [JsonPropertyName("messages")]
    public List<IncomingMessage>? Messages { get; set; }

    [JsonPropertyName("statuses")]
    public List<MessageStatus>? Statuses { get; set; }
}

// ─── Metadata ─────────────────────────────────────────────────────────────────
public class Metadata
{
    [JsonPropertyName("display_phone_number")]
    public string DisplayPhoneNumber { get; set; } = string.Empty;

    [JsonPropertyName("phone_number_id")]
    public string PhoneNumberId { get; set; } = string.Empty;
}

// ─── Contact Info (from Meta) ─────────────────────────────────────────────────
public class ContactInfo
{
    [JsonPropertyName("profile")]
    public Profile Profile { get; set; } = new();

    [JsonPropertyName("wa_id")]
    public string WaId { get; set; } = string.Empty;
}

public class Profile
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;
}

// ─── Incoming Message ─────────────────────────────────────────────────────────
public class IncomingMessage
{
    [JsonPropertyName("from")]
    public string From { get; set; } = string.Empty;

    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("timestamp")]
    public string Timestamp { get; set; } = string.Empty;

    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;

    [JsonPropertyName("text")]
    public TextContent? Text { get; set; }

    [JsonPropertyName("image")]
    public MediaContent? Image { get; set; }

    [JsonPropertyName("audio")]
    public MediaContent? Audio { get; set; }

    [JsonPropertyName("video")]
    public MediaContent? Video { get; set; }

    [JsonPropertyName("document")]
    public MediaContent? Document { get; set; }

    [JsonPropertyName("sticker")]
    public MediaContent? Sticker { get; set; }

    [JsonPropertyName("interactive")]
    public InteractiveReply? Interactive { get; set; }

    [JsonPropertyName("button")]
    public ButtonContent? Button { get; set; }
}

public class ButtonContent
{
    [JsonPropertyName("payload")]
    public string Payload { get; set; } = string.Empty;

    [JsonPropertyName("text")]
    public string Text { get; set; } = string.Empty;
}

public class TextContent
{
    [JsonPropertyName("body")]
    public string Body { get; set; } = string.Empty;
}

public class MediaContent
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("mime_type")]
    public string? MimeType { get; set; }

    [JsonPropertyName("caption")]
    public string? Caption { get; set; }
}

public class InteractiveReply
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;

    [JsonPropertyName("button_reply")]
    public ReplyContent? ButtonReply { get; set; }

    [JsonPropertyName("list_reply")]
    public ReplyContent? ListReply { get; set; }

    [JsonPropertyName("nfm_reply")]
    public NfmReplyContent? NfmReply { get; set; }
}

public class NfmReplyContent
{
    [JsonPropertyName("response_json")]
    public string ResponseJson { get; set; } = string.Empty;

    [JsonPropertyName("body")]
    public string Body { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;
}

public class ReplyContent
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;
}

// ─── Message Status Update ────────────────────────────────────────────────────
public class MessageStatus
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("status")]
    public string Status { get; set; } = string.Empty;

    [JsonPropertyName("timestamp")]
    public string Timestamp { get; set; } = string.Empty;

    [JsonPropertyName("recipient_id")]
    public string RecipientId { get; set; } = string.Empty;

    [JsonPropertyName("errors")]
    public List<StatusError>? Errors { get; set; }
}

public class StatusError
{
    [JsonPropertyName("code")]
    public int Code { get; set; }

    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("message")]
    public string Message { get; set; } = string.Empty;

    [JsonPropertyName("error_data")]
    public ErrorData? ErrorData { get; set; }
}

public class ErrorData
{
    [JsonPropertyName("details")]
    public string Details { get; set; } = string.Empty;
}

// ─── Send Message Request DTO ─────────────────────────────────────────────────
public class SendMessageRequest
{
    /// <summary>Phone number in international format, e.g. 966501234567</summary>
    public string To { get; set; } = string.Empty;

    /// <summary>Message body text</summary>
    public string Message { get; set; } = string.Empty;
}

// ─── Bulk Send Request DTO ────────────────────────────────────────────────────
public class BulkSendRequest
{
    /// <summary>List of phone numbers in international format (e.g. 966501234567)</summary>
    public IEnumerable<string> Numbers { get; set; } = new List<string>();

    /// <summary>The message to send to all numbers</summary>
    public string Message { get; set; } = string.Empty;
}

// ─── Template Send Request DTO ────────────────────────────────────────────────
public class TemplateSendRequest
{
    /// <summary>Phone number in international format (e.g. 966501234567)</summary>
    public string To { get; set; } = string.Empty;

    /// <summary>The Meta-approved template name e.g. "hello_world"</summary>
    public string TemplateName { get; set; } = string.Empty;

    /// <summary>Language code e.g. "en_US", "ar" — defaults to en_US</summary>
    public string LanguageCode { get; set; } = "en";

    /// <summary>Optional variable values for {{1}}, {{2}} placeholders in the template body</summary>
    public List<string>? Params { get; set; }
}

// ─── Bulk Template Send Request DTO ──────────────────────────────────────────
public class BulkTemplateSendRequest
{
    /// <summary>List of phone numbers in international format (e.g. 966501234567)</summary>
    public IEnumerable<string> Numbers { get; set; } = new List<string>();

    /// <summary>The Meta-approved template name e.g. "hello_world"</summary>
    public string TemplateName { get; set; } = string.Empty;

    /// <summary>Language code e.g. "en_US", "ar" — defaults to en_US</summary>
    public string LanguageCode { get; set; } = "en";

    /// <summary>Optional variable values for {{1}}, {{2}} placeholders in the template body</summary>
    public List<string>? Params { get; set; }
}
