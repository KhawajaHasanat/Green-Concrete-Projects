namespace WhatsAppWebhook.Services;

public interface IWhatsAppService
{
    /// <summary>Send a plain text message to a WhatsApp number</summary>
    Task<bool> SendTextMessageAsync(string toPhoneNumber, string message);

    /// <summary>Send an image message via a public URL (PNG / JPG / WEBP)</summary>
    Task<bool> SendImageMessageAsync(string toPhoneNumber, string imageUrl, string? caption = null);

    /// <summary>Send a document message via media_id or public URL (PDF, DOCX, etc.)</summary>
    Task<bool> SendDocumentMessageAsync(string toPhoneNumber, string mediaIdOrUrl, string filename, string? caption = null);

    /// <summary>
    /// Send a WhatsApp STICKER — MUST be a .webp file, max 100 KB, 512x512 px.
    /// Stickers do NOT support captions — send a separate text message for text.
    /// </summary>
    Task<bool> SendStickerMessageAsync(string toPhoneNumber, string stickerWebpUrl);

    /// <summary>
    /// Send a sticker using a Meta media_id (RECOMMENDED — no URL hosting needed).
    /// Upload once with UploadStickerFileAsync, then reuse the returned media_id.
    /// </summary>
    Task<bool> SendStickerByIdAsync(string toPhoneNumber, string mediaId);

    /// <summary>
    /// Upload a local .webp file to Meta's media endpoint.
    /// Returns the media_id string, or null on failure.
    /// Media IDs are valid for 30 days if used regularly.
    /// </summary>
    Task<string?> UploadStickerFileAsync(string localFilePath);

    /// <summary>Send an interactive button message</summary>
    Task<bool> SendInteractiveButtonMessageAsync(string toPhoneNumber, string? headerText, string bodyText, string footerText, object[] buttons);

    /// <summary>Send an interactive button message with an image header (e.g. 3D Khadra avatar)</summary>
    Task<bool> SendInteractiveImageButtonMessageAsync(string toPhoneNumber, string imageMediaIdOrUrl, string bodyText, string footerText, object[] buttons);

    /// <summary>Send an interactive list message</summary>
    Task<bool> SendInteractiveListMessageAsync(string toPhoneNumber, string bodyText, string footerText, string buttonText, object[] sections);

    /// <summary>Send an interactive CTA URL message</summary>
    Task<bool> SendInteractiveCtaUrlMessageAsync(string toPhoneNumber, string bodyText, string footerText, string buttonText, string url);



    /// <summary>Send a pre-approved template (no variables)</summary>
    Task<bool> SendTemplateMessageAsync(string toPhoneNumber, string templateName, string languageCode = "en");

    /// <summary>
    /// Send a WhatsApp FLOW template (interactive survey/form).
    /// Flow templates require a flow_token in the button component — use this instead
    /// of SendTemplateMessageAsync to avoid error 131009.
    /// </summary>
    Task<bool> SendFlowTemplateMessageAsync(string toPhoneNumber, string templateName, string languageCode, string flowToken = "default");

    Task<bool> SendInteractiveFlowMessageAsync(string toPhoneNumber, string flowId, string flowToken, string bodyText, string headerText = "Help and Support", string footerText = "Green Concrete Company", string buttonText = "Get Help");

    /// <summary>Send a pre-approved template with body variable parameters e.g. {{1}}, {{2}}</summary>
    Task<bool> SendTemplateWithParamsAsync(string toPhoneNumber, string templateName, string languageCode, List<string> bodyParams);

    /// <summary>Send the same text message to multiple numbers. Returns per-number results.</summary>
    Task<List<BulkSendResult>> SendBulkTextMessageAsync(IEnumerable<string> toPhoneNumbers, string message, int delayMs = 500);

    /// <summary>Send a template to multiple numbers. Returns per-number results.</summary>
    Task<List<BulkSendResult>> SendBulkTemplateAsync(IEnumerable<string> toPhoneNumbers, string templateName, string languageCode, List<string>? bodyParams = null, int delayMs = 500);

    Task<bool> SendRawJsonMessageAsync(string toPhoneNumber, System.Text.Json.JsonElement jsonPayload);
}

/// <summary>Result of a single number in a bulk send operation</summary>
public class BulkSendResult
{
    public string PhoneNumber { get; set; } = string.Empty;
    public bool Success       { get; set; }
    public string? MessageId  { get; set; }
    public string? Error      { get; set; }
}
