using System.Text.Json.Serialization;

namespace WhatsAppWebhook.Models;

public class DynamicForm
{
    [JsonPropertyName("form_id")]
    public string FormId { get; set; } = string.Empty;

    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("steps")]
    public List<FormStep> Steps { get; set; } = new();

    [JsonPropertyName("on_complete")]
    public OnCompleteAction OnComplete { get; set; } = new();
}

public class FormStep
{
    [JsonPropertyName("step")]
    public string Step { get; set; } = string.Empty;

    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty; // "text" or "interactive_list"

    [JsonPropertyName("prompt")]
    public string Prompt { get; set; } = string.Empty;

    [JsonPropertyName("field")]
    public string Field { get; set; } = string.Empty;

    [JsonPropertyName("required")]
    public bool Required { get; set; }

    [JsonPropertyName("max_length")]
    public int? MaxLength { get; set; }

    [JsonPropertyName("whatsapp_payload")]
    public object? WhatsAppPayload { get; set; }
}

public class OnCompleteAction
{
    [JsonPropertyName("action")]
    public string Action { get; set; } = string.Empty;

    [JsonPropertyName("collected_fields")]
    public List<string> CollectedFields { get; set; } = new();
}
