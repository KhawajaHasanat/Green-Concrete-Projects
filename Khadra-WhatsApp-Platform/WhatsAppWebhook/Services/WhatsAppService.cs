using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using WhatsAppWebhook.Data;
using WhatsAppWebhook.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace WhatsAppWebhook.Services;

public class WhatsAppService : IWhatsAppService
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<WhatsAppService> _logger;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly string _phoneNumberId;
    private readonly string _apiVersion;
    private readonly string _businessPhoneNumber;

    public WhatsAppService(
        HttpClient httpClient, 
        IConfiguration config, 
        ILogger<WhatsAppService> logger,
        IServiceScopeFactory scopeFactory)
    {
        _httpClient = httpClient;
        _logger = logger;
        _scopeFactory = scopeFactory;
        _businessPhoneNumber = config["WhatsApp:PhoneNumber"] ?? "9668001000162";

        _phoneNumberId = config["WhatsApp:PhoneNumberId"]
            ?? throw new InvalidOperationException("WhatsApp:PhoneNumberId is not configured.");
        _apiVersion = config["WhatsApp:ApiVersion"] ?? "v21.0";

        var accessToken = config["WhatsApp:AccessToken"]
            ?? throw new InvalidOperationException("WhatsApp:AccessToken is not configured.");

        _httpClient.BaseAddress = new Uri("https://graph.facebook.com/");
        _httpClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", accessToken);
        _httpClient.DefaultRequestHeaders.Accept.Add(
            new MediaTypeWithQualityHeaderValue("application/json"));
    }

    // ─── Send Text Message ────────────────────────────────────────────────────
    public async Task<bool> SendTextMessageAsync(string toPhoneNumber, string message)
    {
        try
        {
            var payload = new
            {
                messaging_product = "whatsapp",
                recipient_type    = "individual",
                to                = toPhoneNumber,
                type              = "text",
                text              = new { preview_url = false, body = message }
            };
            return await PostMessageAsync(toPhoneNumber, payload);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Exception while sending text message to {Phone}", toPhoneNumber);
            return false;
        }
    }

    // ─── Send Image Message (PNG / JPG / WEBP — supports caption) ────────────
    public async Task<bool> SendImageMessageAsync(string toPhoneNumber, string imageUrl, string? caption = null)
    {
        try
        {
            object imageObj = caption != null
                ? new { link = imageUrl, caption }
                : new { link = imageUrl };

            var payload = new
            {
                messaging_product = "whatsapp",
                recipient_type    = "individual",
                to                = toPhoneNumber,
                type              = "image",
                image             = imageObj
            };
            return await PostMessageAsync(toPhoneNumber, payload);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Exception while sending image to {Phone}", toPhoneNumber);
            return false;
        }
    }

    // ─── Send Document Message (PDF / DOCX — supports media ID or public URL) ──
    public async Task<bool> SendDocumentMessageAsync(
        string toPhoneNumber,
        string mediaIdOrUrl,
        string filename,
        string? caption = null)
    {
        try
        {
            object docObj = mediaIdOrUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                ? (caption != null
                    ? new { link = mediaIdOrUrl, filename = filename, caption = caption }
                    : (object)new { link = mediaIdOrUrl, filename = filename })
                : (caption != null
                    ? new { id = mediaIdOrUrl, filename = filename, caption = caption }
                    : (object)new { id = mediaIdOrUrl, filename = filename });

            var payload = new
            {
                messaging_product = "whatsapp",
                recipient_type    = "individual",
                to                = toPhoneNumber,
                type              = "document",
                document          = docObj
            };
            return await PostMessageAsync(toPhoneNumber, payload);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Exception while sending document to {Phone}", toPhoneNumber);
            return false;
        }
    }

    // ─── Send Sticker Message by URL (WEBP only — no caption supported) ────────
    // WhatsApp stickers MUST be:
    //   • Format  : .webp  (static or animated)
    //   • Size    : ≤ 100 KB (static) / ≤ 500 KB (animated)
    //   • Pixels  : 512 × 512
    //   • Caption : NOT supported — send a separate text message for text
    public async Task<bool> SendStickerMessageAsync(string toPhoneNumber, string stickerWebpUrl)
    {
        try
        {
            var payload = new
            {
                messaging_product = "whatsapp",
                recipient_type    = "individual",
                to                = toPhoneNumber,
                type              = "sticker",
                sticker           = new { link = stickerWebpUrl }
            };
            return await PostMessageAsync(toPhoneNumber, payload);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Exception while sending sticker to {Phone}", toPhoneNumber);
            return false;
        }
    }

    // ─── Send Sticker by Media ID (RECOMMENDED — no URL hosting needed) ──────
    public async Task<bool> SendStickerByIdAsync(string toPhoneNumber, string mediaId)
    {
        try
        {
            var payload = new
            {
                messaging_product = "whatsapp",
                recipient_type    = "individual",
                to                = toPhoneNumber,
                type              = "sticker",
                sticker           = new { id = mediaId }
            };
            return await PostMessageAsync(toPhoneNumber, payload);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Exception while sending sticker by ID to {Phone}", toPhoneNumber);
            return false;
        }
    }

    // ─── Upload Media File to Meta — returns media_id ────────────────────────
    // Upload once → get media_id → use it forever (valid for 30 days if used)
    public async Task<string?> UploadStickerFileAsync(string localFilePath)
    {
        try
        {
            if (!File.Exists(localFilePath))
            {
                _logger.LogError("Sticker file not found: {Path}", localFilePath);
                return null;
            }

            using var form = new MultipartFormDataContent();

            // Messaging product field
            form.Add(new StringContent("whatsapp"), "messaging_product");

            // File content
            var fileBytes   = await File.ReadAllBytesAsync(localFilePath);
            var fileContent = new ByteArrayContent(fileBytes);
            fileContent.Headers.ContentType =
                new System.Net.Http.Headers.MediaTypeHeaderValue("image/webp");
            form.Add(fileContent, "file", Path.GetFileName(localFilePath));

            _logger.LogInformation("Uploading sticker to Meta media endpoint...");

            var response = await _httpClient.PostAsync(
                $"{_apiVersion}/{_phoneNumberId}/media", form);

            var responseBody = await response.Content.ReadAsStringAsync();

            if (response.IsSuccessStatusCode)
            {
                using var doc     = JsonDocument.Parse(responseBody);
                var mediaId       = doc.RootElement.GetProperty("id").GetString();
                _logger.LogInformation("✅ Sticker uploaded to Meta | media_id: {Id}", mediaId);
                return mediaId;
            }

            _logger.LogError("❌ Failed to upload sticker. HTTP {Status}: {Body}",
                (int)response.StatusCode, responseBody);
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Exception while uploading sticker to Meta");
            return null;
        }
    }

    // ─── Send Template Message (no variables) ────────────────────────────────
    public async Task<bool> SendTemplateMessageAsync(string toPhoneNumber, string templateName, string languageCode = "en_US")
    {
        try
        {
            var payload = new
            {
                messaging_product = "whatsapp",
                to                = toPhoneNumber,
                type              = "template",
                template          = new
                {
                    name     = templateName,
                    language = new { code = languageCode }
                }
            };
            return await PostMessageAsync(toPhoneNumber, payload);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Exception while sending template to {Phone}", toPhoneNumber);
            return false;
        }
    }

    // ─── Send WhatsApp FLOW Template ─────────────────────────────────────────
    // Flow templates have interactive buttons (survey forms, booking, etc.)
    // They require a "flow_token" in the button component — without it Meta returns 131009.
    // flowToken can be any string (used to track sessions / passed back to your server).
    public async Task<bool> SendFlowTemplateMessageAsync(
        string toPhoneNumber,
        string templateName,
        string languageCode,
        string flowToken = "default")
    {
        try
        {
            var payload = new
            {
                messaging_product = "whatsapp",
                to                = toPhoneNumber,
                type              = "template",
                template          = new
                {
                    name       = templateName,
                    language   = new { code = languageCode },
                    components = new[]
                    {
                        new
                        {
                            type       = "button",
                            sub_type   = "flow",
                            index      = "0",
                            parameters = new[]
                            {
                                new
                                {
                                    type   = "action",
                                    action = new { flow_token = flowToken }
                                }
                            }
                        }
                    }
                }
            };
            return await PostMessageAsync(toPhoneNumber, payload);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Exception while sending flow template to {Phone}", toPhoneNumber);
            return false;
        }
    }

    // ─── Send Interactive Flow Message (no template needed, 24h window) ──────
    public async Task<bool> SendInteractiveFlowMessageAsync(
        string toPhoneNumber,
        string flowId,
        string flowToken,
        string bodyText,
        string headerText = "Help and Support",
        string footerText = "Green Concrete Company",
        string buttonText = "Get Help")
    {
        try
        {
            var payload = new
            {
                messaging_product = "whatsapp",
                recipient_type = "individual",
                to = toPhoneNumber,
                type = "interactive",
                interactive = new
                {
                    type = "flow",
                    header = new { type = "text", text = headerText },
                    body = new { text = bodyText },
                    footer = new { text = footerText },
                    action = new
                    {
                        name = "flow",
                        parameters = new
                        {
                            flow_message_version = "3",
                            flow_token = flowToken,
                            flow_id = flowId,
                            flow_cta = buttonText,
                            flow_action = "navigate",
                            flow_action_payload = new
                            {
                                screen = "GET_HELP",
                                data = new { }
                            }
                        }
                    }
                }
            };
            return await PostMessageAsync(toPhoneNumber, payload);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Exception while sending interactive flow to {Phone}", toPhoneNumber);
            return false;
        }
    }

    // ─── Send Interactive Button Message ─────────────────────────────────────
    public async Task<bool> SendInteractiveButtonMessageAsync(
        string toPhoneNumber, 
        string? headerText, 
        string bodyText, 
        string footerText, 
        object[] buttons)
    {
        try
        {
            object interactiveObj;
            if (string.IsNullOrEmpty(headerText))
            {
                interactiveObj = new
                {
                    type = "button",
                    body = new { text = bodyText },
                    footer = new { text = footerText },
                    action = new { buttons = buttons }
                };
            }
            else
            {
                interactiveObj = new
                {
                    type = "button",
                    header = new { type = "text", text = headerText },
                    body = new { text = bodyText },
                    footer = new { text = footerText },
                    action = new { buttons = buttons }
                };
            }

            var payload = new
            {
                messaging_product = "whatsapp",
                recipient_type    = "individual",
                to                = toPhoneNumber,
                type              = "interactive",
                interactive       = interactiveObj
            };
            return await PostMessageAsync(toPhoneNumber, payload);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Exception while sending interactive buttons to {Phone}", toPhoneNumber);
            return false;
        }
    }

    // ─── Send Interactive Button Message with Image Header ───────────────────
    public async Task<bool> SendInteractiveImageButtonMessageAsync(
        string toPhoneNumber,
        string imageMediaIdOrUrl,
        string bodyText,
        string footerText,
        object[] buttons)
    {
        try
        {
            object imageObj = imageMediaIdOrUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                ? (object)new { link = imageMediaIdOrUrl }
                : (object)new { id = imageMediaIdOrUrl };

            var interactiveObj = new
            {
                type = "button",
                header = new { type = "image", image = imageObj },
                body = new { text = bodyText },
                footer = new { text = footerText },
                action = new { buttons = buttons }
            };

            var payload = new
            {
                messaging_product = "whatsapp",
                recipient_type    = "individual",
                to                = toPhoneNumber,
                type              = "interactive",
                interactive       = interactiveObj
            };
            return await PostMessageAsync(toPhoneNumber, payload);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Exception while sending interactive image buttons to {Phone}", toPhoneNumber);
            return false;
        }
    }

    // ─── Send Interactive List Message ───────────────────────────────────────
    public async Task<bool> SendInteractiveListMessageAsync(
        string toPhoneNumber, 
        string bodyText, 
        string footerText,
        string buttonText, 
        object[] sections)
    {
        try
        {
            var payload = new
            {
                messaging_product = "whatsapp",
                recipient_type    = "individual",
                to                = toPhoneNumber,
                type              = "interactive",
                interactive       = new
                {
                    type   = "list",
                    body   = new { text = bodyText },
                    footer = new { text = footerText },
                    action = new
                    {
                        button   = buttonText,
                        sections = sections
                    }
                }
            };
            return await PostMessageAsync(toPhoneNumber, payload);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Exception while sending interactive list to {Phone}", toPhoneNumber);
            return false;
        }
    }

    // ─── Send Interactive CTA URL Message ────────────────────────────────────
    public async Task<bool> SendInteractiveCtaUrlMessageAsync(
        string toPhoneNumber, 
        string bodyText, 
        string footerText,
        string buttonText, 
        string url)
    {
        try
        {
            var payload = new
            {
                messaging_product = "whatsapp",
                recipient_type    = "individual",
                to                = toPhoneNumber,
                type              = "interactive",
                interactive       = new
                {
                    type   = "cta_url",
                    body   = new { text = bodyText },
                    footer = new { text = footerText },
                    action = new
                    {
                        name = "cta_url",
                        parameters = new
                        {
                            display_text = buttonText,
                            url = url
                        }
                    }
                }
            };
            return await PostMessageAsync(toPhoneNumber, payload);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Exception while sending CTA URL to {Phone}", toPhoneNumber);
            return false;
        }
    }



    // ─── Send Template With Variables e.g. {{1}}, {{2}} ──────────────────────
    public async Task<bool> SendTemplateWithParamsAsync(
        string toPhoneNumber, string templateName, string languageCode, List<string> bodyParams)
    {
        try
        {
            var components = new[]
            {
                new
                {
                    type       = "body",
                    parameters = bodyParams.Select(p => new { type = "text", text = p }).ToArray()
                }
            };

            var payload = new
            {
                messaging_product = "whatsapp",
                to                = toPhoneNumber,
                type              = "template",
                template          = new
                {
                    name       = templateName,
                    language   = new { code = languageCode },
                    components
                }
            };
            return await PostMessageAsync(toPhoneNumber, payload);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Exception while sending template with params to {Phone}", toPhoneNumber);
            return false;
        }
    }

    // ─── Send Bulk Template Messages ──────────────────────────────────────────
    public async Task<List<BulkSendResult>> SendBulkTemplateAsync(
        IEnumerable<string> toPhoneNumbers, string templateName, string languageCode,
        List<string>? bodyParams = null, int delayMs = 500)
    {
        var results = new List<BulkSendResult>();

        foreach (var phone in toPhoneNumbers)
        {
            var normalized = phone.Replace("+", "").Replace(" ", "").Replace("-", "").Trim();
            var result = new BulkSendResult { PhoneNumber = normalized };

            try
            {
                bool sent = bodyParams != null && bodyParams.Count > 0
                    ? await SendTemplateWithParamsAsync(normalized, templateName, languageCode, bodyParams)
                    : await SendTemplateMessageAsync(normalized, templateName, languageCode);

                result.Success = sent;
                if (!sent) result.Error = "Template send returned false — check server logs.";
            }
            catch (Exception ex)
            {
                result.Success = false;
                result.Error   = ex.Message;
                _logger.LogError(ex, "❌ Bulk template exception for {Phone}", normalized);
            }

            results.Add(result);
            if (delayMs > 0) await Task.Delay(delayMs);
        }

        return results;
    }

    // ─── Send Bulk Text Messages ──────────────────────────────────────────────
    public async Task<List<BulkSendResult>> SendBulkTextMessageAsync(
        IEnumerable<string> toPhoneNumbers, string message, int delayMs = 500)
    {
        var results = new List<BulkSendResult>();

        foreach (var phone in toPhoneNumbers)
        {
            var normalized = phone.Replace("+", "").Replace(" ", "").Replace("-", "").Trim();
            var result = new BulkSendResult { PhoneNumber = normalized };

            try
            {
                var payload = new
                {
                    messaging_product = "whatsapp",
                    recipient_type    = "individual",
                    to                = normalized,
                    type              = "text",
                    text              = new { preview_url = false, body = message }
                };

                var json         = JsonSerializer.Serialize(payload);
                var content      = new StringContent(json, Encoding.UTF8, "application/json");
                var response     = await _httpClient.PostAsync($"{_apiVersion}/{_phoneNumberId}/messages", content);
                var responseBody = await response.Content.ReadAsStringAsync();

                if (response.IsSuccessStatusCode)
                {
                    using var doc = JsonDocument.Parse(responseBody);
                    var msgId = doc.RootElement
                        .GetProperty("messages")[0]
                        .GetProperty("id")
                        .GetString();

                    result.Success   = true;
                    result.MessageId = msgId;
                    _logger.LogInformation("✅ Bulk sent to {Phone} | wamid: {Id}", normalized, msgId);
                }
                else
                {
                    result.Success = false;
                    result.Error   = responseBody;
                    _logger.LogError("❌ Bulk failed for {Phone}: {Body}", normalized, responseBody);
                }
            }
            catch (Exception ex)
            {
                result.Success = false;
                result.Error   = ex.Message;
                _logger.LogError(ex, "❌ Exception during bulk send to {Phone}", normalized);
            }

            results.Add(result);
            if (delayMs > 0) await Task.Delay(delayMs);
        }

        return results;
    }

    public async Task<bool> SendRawJsonMessageAsync(string toPhoneNumber, System.Text.Json.JsonElement jsonPayload)
    {
        try
        {
            var dict = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, object>>(jsonPayload.GetRawText());
            if (dict != null)
            {
                dict["messaging_product"] = "whatsapp";
                dict["to"] = toPhoneNumber;
                return await PostMessageAsync(toPhoneNumber, dict);
            }
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Exception while sending raw json to {Phone}", toPhoneNumber);
            return false;
        }
    }

    // ─── Internal: POST to Meta API ───────────────────────────────────────────
    private async Task<bool> PostMessageAsync(string toPhoneNumber, object payload)
    {
        var json    = JsonSerializer.Serialize(payload);
        var content = new StringContent(json, Encoding.UTF8, "application/json");

        var response     = await _httpClient.PostAsync($"{_apiVersion}/{_phoneNumberId}/messages", content);
        var responseBody = await response.Content.ReadAsStringAsync();

        if (response.IsSuccessStatusCode)
        {
            _logger.LogInformation("✅ Message sent to {Phone}. Response: {Response}", toPhoneNumber, responseBody);
            await RecordOutboundMessageAsync(toPhoneNumber, payload, responseBody);
            return true;
        }

        // 🚨 Categorize and record error
        LogMetaError(toPhoneNumber, (int)response.StatusCode, responseBody);

        _logger.LogError(
            "❌ Failed to send to {Phone}. HTTP {Status}: {Response}",
            toPhoneNumber, (int)response.StatusCode, responseBody);
        return false;
    }

    private void LogMetaError(string toPhone, int httpStatus, string responseBody)
    {
        try
        {
            string category = "❌ [META API ERROR]";
            string action = "Check raw response details.";
            int errorCode = 0;
            string errorMessage = responseBody;

            try
            {
                using var doc = JsonDocument.Parse(responseBody);
                if (doc.RootElement.TryGetProperty("error", out var errObj))
                {
                    if (errObj.TryGetProperty("code", out var c)) errorCode = c.GetInt32();
                    if (errObj.TryGetProperty("message", out var m)) errorMessage = m.GetString() ?? "";
                }
            }
            catch { }

            // Classification
            if (errorCode == 190 || errorMessage.Contains("OAuthException", StringComparison.OrdinalIgnoreCase) || errorMessage.Contains("token", StringComparison.OrdinalIgnoreCase))
            {
                category = "🔑 [CRITICAL - ACCESS TOKEN EXPIRED]";
                action = "ACTION: Refresh/generate permanent System User Token in Meta Developer Portal -> WhatsApp -> API Setup, and update appsettings.json.";
            }
            else if (errorCode == 131056 || errorCode == 131042 || errorCode == 131053 || errorMessage.Contains("payment", StringComparison.OrdinalIgnoreCase) || errorMessage.Contains("bill", StringComparison.OrdinalIgnoreCase))
            {
                category = "💳 [CRITICAL - PAYMENT / BILLING ISSUE]";
                action = "ACTION: Payment issue detected! Check credit card/billing in Meta Business Suite -> Settings -> Billing & Payments.";
            }
            else if (errorCode == 131047 || errorMessage.Contains("24 hours", StringComparison.OrdinalIgnoreCase))
            {
                category = "⏳ [CUSTOMER 24-HOUR WINDOW EXPIRED]";
                action = "ACTION: Customer has not messaged in 24 hours. Must send an approved Meta Template (e.g. hello_world or language) to re-engage.";
            }
            else if (errorCode == 131030 || errorCode == 80007)
            {
                category = "⚠️ [RATE LIMIT / SPAM RESTRICTION]";
                action = "ACTION: Messaging limit or account quality restriction reached on Meta WhatsApp Business Account.";
            }

            var timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            var logEntry = $"[{timestamp}] {category}\n  Target: +{toPhone} | HTTP {httpStatus} | Code {errorCode}\n  Details: {errorMessage}\n  👉 {action}\n------------------------------------------------------------\n";
            var logPath = System.IO.Path.Combine(AppContext.BaseDirectory, "error_log.txt");
            System.IO.File.AppendAllText(logPath, logEntry);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to write error to error_log.txt");
        }
    }

    // ─── Record Outbound Bot Message into WhatsAppDb.Messages ─────────────────
    private async Task RecordOutboundMessageAsync(string toPhoneNumber, object payload, string responseBody)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var cleanToPhone = new string(toPhoneNumber.Where(char.IsDigit).ToArray());
            if (cleanToPhone.StartsWith("00")) cleanToPhone = cleanToPhone.Substring(2);

            // 1. Resolve Contact
            var contact = await db.Contacts.FirstOrDefaultAsync(c => 
                c.PhoneNumber == cleanToPhone || 
                c.PhoneNumber == "+" + cleanToPhone ||
                c.PhoneNumber == toPhoneNumber);

            if (contact == null)
            {
                contact = new Contact
                {
                    PhoneNumber = cleanToPhone,
                    Name = cleanToPhone,
                    FirstContactAt = DateTime.UtcNow,
                    LastContactAt = DateTime.UtcNow
                };
                db.Contacts.Add(contact);
                await db.SaveChangesAsync();
            }
            else
            {
                contact.LastContactAt = DateTime.UtcNow;
            }

            // 2. Extract WAMID from Meta response
            string? wamid = null;
            try
            {
                using var respDoc = JsonDocument.Parse(responseBody);
                if (respDoc.RootElement.TryGetProperty("messages", out var msgs) && msgs.GetArrayLength() > 0)
                {
                    if (msgs[0].TryGetProperty("id", out var idProp))
                        wamid = idProp.GetString();
                }
            }
            catch { }

            // 3. Extract readable text & message type from payload
            string bodyText = "";
            string msgType = "text";

            var json = JsonSerializer.Serialize(payload);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            if (root.TryGetProperty("type", out var typeProp))
            {
                msgType = typeProp.GetString() ?? "text";
            }

            if (msgType == "text" && root.TryGetProperty("text", out var textObj))
            {
                if (textObj.TryGetProperty("body", out var b)) bodyText = b.GetString() ?? "";
            }
            else if (msgType == "interactive" && root.TryGetProperty("interactive", out var interObj))
            {
                var sb = new StringBuilder();
                if (interObj.TryGetProperty("body", out var bObj) && bObj.TryGetProperty("text", out var bt))
                {
                    sb.Append(bt.GetString());
                }

                if (interObj.TryGetProperty("action", out var actionObj))
                {
                    if (actionObj.TryGetProperty("buttons", out var btnsArr) && btnsArr.ValueKind == JsonValueKind.Array)
                    {
                        var btnTitles = new List<string>();
                        foreach (var btn in btnsArr.EnumerateArray())
                        {
                            if (btn.TryGetProperty("reply", out var replyObj) && replyObj.TryGetProperty("title", out var titleProp))
                            {
                                btnTitles.Add(titleProp.GetString() ?? "");
                            }
                        }
                        if (btnTitles.Count > 0)
                        {
                            sb.Append("\n[Options: ").Append(string.Join(" | ", btnTitles)).Append("]");
                        }
                    }
                    else if (actionObj.TryGetProperty("button", out var btnLabel))
                    {
                        sb.Append("\n[Menu: ").Append(btnLabel.GetString()).Append("]");
                    }
                }
                bodyText = sb.ToString();
            }
            else if (msgType == "document" && root.TryGetProperty("document", out var docObj))
            {
                string fn = docObj.TryGetProperty("filename", out var f) ? f.GetString() ?? "Document.pdf" : "Document.pdf";
                string cap = docObj.TryGetProperty("caption", out var c) ? c.GetString() ?? "" : "";
                bodyText = string.IsNullOrWhiteSpace(cap) ? $"[Document] {fn}" : $"[Document] {fn} — {cap}";
            }
            else if (msgType == "image" && root.TryGetProperty("image", out var imgObj))
            {
                string cap = imgObj.TryGetProperty("caption", out var c) ? c.GetString() ?? "" : "";
                bodyText = string.IsNullOrWhiteSpace(cap) ? "[Image] Khadra Avatar" : $"[Image] {cap}";
            }
            else if (msgType == "template" && root.TryGetProperty("template", out var tmplObj))
            {
                string tName = tmplObj.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                bodyText = $"[Template: {tName}]";
            }
            else
            {
                bodyText = $"[{msgType}]";
            }

            // 4. Record to Messages table
            var message = new Message
            {
                WhatsAppMessageId = wamid ?? $"bot_{Guid.NewGuid():N}",
                ContactId         = contact.Id,
                FromNumber        = _businessPhoneNumber,
                ToNumber          = cleanToPhone,
                Body              = bodyText,
                MessageType       = msgType,
                Direction         = "outgoing",
                Status            = "sent",
                ReceivedAt        = DateTime.UtcNow,
                SentAt            = DateTime.UtcNow,
                RawPayload        = json
            };

            db.Messages.Add(message);
            await db.SaveChangesAsync();

            _logger.LogInformation("💾 Recorded bot outgoing message {MsgId} for contact {ContactId} ({To})", 
                message.Id, contact.Id, cleanToPhone);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to record outbound bot message into WhatsAppDb for {Phone}", toPhoneNumber);
        }
    }
}
