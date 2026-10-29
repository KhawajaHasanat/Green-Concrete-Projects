using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using CRM.Data;
using CRM.Data.Entities;
using CRM.Shared.DTOs;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CRM.Api.Services;

public class WhatsAppInquiryService : IWhatsAppInquiryService
{
    private readonly CrmDbContext _db;
    private readonly IConfiguration _config;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<WhatsAppInquiryService> _logger;
    private readonly string _whatsAppConnStr;
    private readonly string _accessToken;
    private readonly string _phoneNumberId;
    private readonly string _businessPhoneNumber;
    private readonly string _apiVersion;

    public WhatsAppInquiryService(
        CrmDbContext db,
        IConfiguration config,
        IHttpClientFactory httpClientFactory,
        ILogger<WhatsAppInquiryService> logger)
    {
        _db = db;
        _config = config;
        _httpClientFactory = httpClientFactory;
        _logger = logger;

        _whatsAppConnStr = _config.GetConnectionString("WhatsAppDb")
            ?? "Server=192.168.42.227;User ID=sa;password=GCC@PP$@786;Database=WhatsAppDb;Integrated Security=false;TrustServerCertificate=True;MultipleActiveResultSets=true";
        
        _accessToken = _config["WhatsApp:AccessToken"] ?? string.Empty;
        _phoneNumberId = _config["WhatsApp:PhoneNumberId"] ?? "1244362872095428";
        _businessPhoneNumber = _config["WhatsApp:PhoneNumber"] ?? "9668001000162";
        _apiVersion = _config["WhatsApp:ApiVersion"] ?? "v21.0";
    }

    public async Task SyncInquiriesFromWhatsAppDbAsync()
    {
        try
        {
            using var conn = new SqlConnection(_whatsAppConnStr);
            await conn.OpenAsync();

            const string sql = @"
                SELECT 
                    c.Id AS WhatsAppContactId,
                    c.PhoneNumber,
                    c.Name AS CustomerName,
                    c.LastContactAt,
                    m.Body AS LastMessageText,
                    m.ReceivedAt AS LastMessageTime,
                    m.Direction,
                    m.MessageType
                FROM Contacts c
                OUTER APPLY (
                    SELECT TOP 1 Body, ReceivedAt, Direction, MessageType
                    FROM Messages 
                    WHERE ContactId = c.Id 
                    ORDER BY Id DESC
                ) m
                WHERE c.IsActive = 1
            ";

            var contacts = (await conn.QueryAsync<WhatsAppSyncRow>(sql)).ToList();
            if (!contacts.Any()) return;

            var existingTickets = await _db.WhatsAppInquiryTickets.ToListAsync();
            var ticketMap = existingTickets.ToDictionary(t => t.WhatsAppContactId);

            foreach (var c in contacts)
            {
                // Classify department based on recent interactive choices in WhatsAppDb
                string dept = "GeneralInquiry";
                const string deptSql = @"
                    SELECT TOP 1 Body 
                    FROM Messages 
                    WHERE ContactId = @ContactId 
                      AND (Body LIKE '%Order Booking%' OR Body LIKE '%Operation Support%' OR Body LIKE '%Helpdesk%')
                    ORDER BY Id DESC";
                
                var deptBody = await conn.QueryFirstOrDefaultAsync<string>(deptSql, new { ContactId = c.WhatsAppContactId });
                if (!string.IsNullOrEmpty(deptBody))
                {
                    if (deptBody.Contains("Order Booking", StringComparison.OrdinalIgnoreCase))
                        dept = "OrderBooking";
                    else if (deptBody.Contains("Operation Support", StringComparison.OrdinalIgnoreCase))
                        dept = "OperationSupport";
                    else if (deptBody.Contains("Helpdesk", StringComparison.OrdinalIgnoreCase))
                        dept = "Helpdesk";
                }

                if (!ticketMap.TryGetValue(c.WhatsAppContactId, out var ticket))
                {
                    var newTicket = new WhatsAppInquiryTicket
                    {
                        WhatsAppContactId = c.WhatsAppContactId,
                        CustomerPhone = c.PhoneNumber ?? string.Empty,
                        CustomerName = string.IsNullOrWhiteSpace(c.CustomerName) ? (c.PhoneNumber ?? "Customer") : c.CustomerName,
                        Department = dept,
                        Status = "OpenQueue",
                        LastInquiryMessage = c.LastMessageText,
                        LastInquiryAt = c.LastMessageTime ?? c.LastContactAt,
                        CreatedAt = DateTime.UtcNow
                    };
                    _db.WhatsAppInquiryTickets.Add(newTicket);
                }
                else
                {
                    var msgTime = c.LastMessageTime ?? c.LastContactAt;
                    if (msgTime > ticket.LastInquiryAt)
                    {
                        ticket.LastInquiryMessage = c.LastMessageText;
                        ticket.LastInquiryAt = msgTime;

                        // Reopen ticket if customer sends a new message after resolution
                        if (ticket.Status == "Resolved" && string.Equals(c.Direction, "incoming", StringComparison.OrdinalIgnoreCase))
                        {
                            ticket.Status = "OpenQueue";
                            ticket.ResolvedAt = null;
                        }
                    }

                    if (dept != "GeneralInquiry" && ticket.Department == "GeneralInquiry")
                    {
                        ticket.Department = dept;
                    }
                }
            }

            await _db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error syncing WhatsApp inquiries from WhatsAppDb");
        }
    }

    public async Task<List<WhatsAppInquiryItemDto>> GetInquiriesAsync(
        string? department = null,
        string? status = null,
        int? agentId = null,
        string? search = null)
    {
        // 1. Sync latest from WhatsAppDb
        await SyncInquiriesFromWhatsAppDbAsync();

        // 2. Query tickets from CRMLeads
        var query = _db.WhatsAppInquiryTickets.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(department) && !department.Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(t => t.Department == department);
        }

        if (!string.IsNullOrWhiteSpace(status) && !status.Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(t => t.Status == status);
        }

        if (agentId.HasValue && agentId.Value > 0)
        {
            query = query.Where(t => t.AssignedAgentId == agentId.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim().ToLower();
            query = query.Where(t => t.CustomerPhone.Contains(s) || 
                                     t.CustomerName.ToLower().Contains(s) || 
                                     (t.LastInquiryMessage != null && t.LastInquiryMessage.ToLower().Contains(s)));
        }

        var tickets = await query.OrderByDescending(t => t.LastInquiryAt).ToListAsync();

        // 3. Pre-fetch matched CRM companies for phone enrichment
        var phoneList = tickets.Select(t => CleanPhone(t.CustomerPhone)).Where(p => p.Length >= 8).Distinct().ToList();
        var crmContacts = await _db.Contacts
            .AsNoTracking()
            .Include(c => c.Company)
            .Where(c => c.Phone != null || c.WhatsAppNumber != null)
            .Select(c => new { c.Phone, c.WhatsAppNumber, CompanyName = c.Company.Name })
            .ToListAsync();

        var phoneToCompany = new Dictionary<string, string>();
        foreach (var phone in phoneList)
        {
            var match = crmContacts.FirstOrDefault(c => 
                (c.Phone != null && CleanPhone(c.Phone).EndsWith(phone.Length > 9 ? phone.Substring(phone.Length - 9) : phone)) ||
                (c.WhatsAppNumber != null && CleanPhone(c.WhatsAppNumber).EndsWith(phone.Length > 9 ? phone.Substring(phone.Length - 9) : phone)));

            if (match != null && !string.IsNullOrWhiteSpace(match.CompanyName))
            {
                phoneToCompany[phone] = match.CompanyName;
            }
        }

        return tickets.Select(t =>
        {
            var clean = CleanPhone(t.CustomerPhone);
            phoneToCompany.TryGetValue(clean, out var compName);

            return new WhatsAppInquiryItemDto
            {
                TicketId = t.Id,
                WhatsAppContactId = t.WhatsAppContactId,
                CustomerPhone = t.CustomerPhone,
                CustomerName = t.CustomerName,
                CompanyName = compName,
                Department = t.Department,
                Status = t.Status,
                AssignedAgentId = t.AssignedAgentId,
                AssignedAgentName = t.AssignedAgentName,
                LastMessageText = t.LastInquiryMessage,
                LastMessageTime = t.LastInquiryAt,
                TicketNumber = t.TicketNumber,
                UnreadCount = t.Status == "OpenQueue" ? 1 : 0
            };
        }).ToList();
    }

    public async Task<List<WhatsAppMessageItemDto>> GetChatHistoryAsync(int whatsAppContactId)
    {
        try
        {
            using var conn = new SqlConnection(_whatsAppConnStr);
            await conn.OpenAsync();

            const string sql = @"
                SELECT 
                    Id,
                    Direction,
                    FromNumber,
                    ToNumber,
                    Body,
                    MessageType,
                    ReceivedAt AS Timestamp,
                    Status
                FROM Messages
                WHERE ContactId = @ContactId
                ORDER BY Id ASC
            ";

            var rows = await conn.QueryAsync<WhatsAppMessageRow>(sql, new { ContactId = whatsAppContactId });
            return rows.Select(r => new WhatsAppMessageItemDto
            {
                Id = r.Id,
                Direction = r.Direction ?? "incoming",
                FromNumber = r.FromNumber,
                ToNumber = r.ToNumber,
                Body = r.Body ?? string.Empty,
                MessageType = r.MessageType ?? "text",
                Timestamp = r.Timestamp,
                Status = r.Status ?? "sent"
            }).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load chat history for ContactId {ContactId}", whatsAppContactId);
            return new List<WhatsAppMessageItemDto>();
        }
    }

    public async Task<bool> ClaimInquiryAsync(ClaimInquiryRequest request)
    {
        var ticket = await _db.WhatsAppInquiryTickets.FindAsync(request.TicketId);
        if (ticket == null) return false;

        ticket.AssignedAgentId = request.AgentId;
        ticket.AssignedAgentName = request.AgentName ?? "Assigned Agent";
        ticket.Status = "InProgress";
        ticket.ClaimedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<bool> SendReplyAsync(SendWhatsAppReplyRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.MessageText) && string.IsNullOrWhiteSpace(request.MediaBase64))
        {
            _logger.LogWarning("SendReplyAsync called with empty message and no attachment.");
            return false;
        }

        if (string.IsNullOrWhiteSpace(request.RecipientPhone))
        {
            _logger.LogWarning("SendReplyAsync called with empty phone.");
            return false;
        }

        var cleanPhone = CleanPhone(request.RecipientPhone);
        string? wamid = null;

        // Determine media classification
        string msgType = "text";
        if (!string.IsNullOrWhiteSpace(request.MediaType))
        {
            msgType = request.MediaType.ToLowerInvariant();
        }
        else if (!string.IsNullOrWhiteSpace(request.MediaMimeType))
        {
            msgType = request.MediaMimeType.StartsWith("image/") ? "image" : "document";
        }
        else if (!string.IsNullOrWhiteSpace(request.MediaFileName))
        {
            var ext = Path.GetExtension(request.MediaFileName).ToLowerInvariant();
            msgType = (ext is ".jpg" or ".jpeg" or ".png" or ".webp") ? "image" : "document";
        }

        string? mediaId = null;

        // 1. Upload media to Meta Cloud API if provided
        if (!string.IsNullOrWhiteSpace(request.MediaBase64))
        {
            try
            {
                var fileBytes = Convert.FromBase64String(request.MediaBase64);
                var httpClient = _httpClientFactory.CreateClient("WhatsApp");
                var uploadUrl = $"{_apiVersion}/{_phoneNumberId}/media";

                using var form = new MultipartFormDataContent();
                var fileContent = new ByteArrayContent(fileBytes);
                var mime = request.MediaMimeType ?? (msgType == "image" ? "image/jpeg" : "application/pdf");
                fileContent.Headers.ContentType = new MediaTypeHeaderValue(mime);
                
                var fileName = request.MediaFileName ?? (msgType == "image" ? "attachment.jpg" : "document.pdf");
                form.Add(fileContent, "file", fileName);
                form.Add(new StringContent("whatsapp"), "messaging_product");
                form.Add(new StringContent(mime), "type");

                var uploadReq = new HttpRequestMessage(HttpMethod.Post, uploadUrl)
                {
                    Content = form
                };
                uploadReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _accessToken);

                var uploadResp = await httpClient.SendAsync(uploadReq);
                var uploadRespStr = await uploadResp.Content.ReadAsStringAsync();

                if (uploadResp.IsSuccessStatusCode)
                {
                    using var udoc = JsonDocument.Parse(uploadRespStr);
                    if (udoc.RootElement.TryGetProperty("id", out var idProp))
                    {
                        mediaId = idProp.GetString();
                        _logger.LogInformation("Meta Cloud API Media uploaded successfully. Media ID: {MediaId}", mediaId);
                    }
                }
                else
                {
                    _logger.LogWarning("Meta Cloud API Media upload returned HTTP {Code}: {Response}", uploadResp.StatusCode, uploadRespStr);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to upload media to Meta Cloud API for {Phone}", cleanPhone);
            }
        }

        // 2. Send message payload via Meta WhatsApp Cloud API
        try
        {
            var httpClient = _httpClientFactory.CreateClient("WhatsApp");
            var requestUrl = $"{_apiVersion}/{_phoneNumberId}/messages";

            object payload;
            if (!string.IsNullOrWhiteSpace(mediaId))
            {
                if (msgType == "image")
                {
                    payload = new
                    {
                        messaging_product = "whatsapp",
                        recipient_type = "individual",
                        to = cleanPhone,
                        type = "image",
                        image = new
                        {
                            id = mediaId,
                            caption = string.IsNullOrWhiteSpace(request.MessageText) ? null : request.MessageText
                        }
                    };
                }
                else
                {
                    payload = new
                    {
                        messaging_product = "whatsapp",
                        recipient_type = "individual",
                        to = cleanPhone,
                        type = "document",
                        document = new
                        {
                            id = mediaId,
                            filename = request.MediaFileName ?? "Document.pdf",
                            caption = string.IsNullOrWhiteSpace(request.MessageText) ? null : request.MessageText
                        }
                    };
                }
            }
            else
            {
                payload = new
                {
                    messaging_product = "whatsapp",
                    recipient_type = "individual",
                    to = cleanPhone,
                    type = "text",
                    text = new
                    {
                        preview_url = false,
                        body = request.MessageText
                    }
                };
            }

            var jsonContent = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
            var httpRequest = new HttpRequestMessage(HttpMethod.Post, requestUrl)
            {
                Content = jsonContent
            };
            httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _accessToken);

            var response = await httpClient.SendAsync(httpRequest);
            var responseString = await response.Content.ReadAsStringAsync();

            if (response.IsSuccessStatusCode)
            {
                using var doc = JsonDocument.Parse(responseString);
                if (doc.RootElement.TryGetProperty("messages", out var messagesEl) && 
                    messagesEl.GetArrayLength() > 0 && 
                    messagesEl[0].TryGetProperty("id", out var idEl))
                {
                    wamid = idEl.GetString();
                }
                _logger.LogInformation("Meta Cloud API sent {Type} message to {Phone}. WAMID: {Wamid}", msgType, cleanPhone, wamid);
            }
            else
            {
                _logger.LogWarning("Meta Cloud API reply returned HTTP {Code}: {Response}", response.StatusCode, responseString);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to call Meta Cloud API for {Phone}", cleanPhone);
        }

        // 3. Format message body for database storage
        string recordedBody = request.MessageText;
        if (!string.IsNullOrWhiteSpace(request.MediaFileName))
        {
            var prefix = msgType == "image" ? "[Image]" : "[Document]";
            recordedBody = string.IsNullOrWhiteSpace(request.MessageText) 
                ? $"{prefix} {request.MediaFileName}" 
                : $"{prefix} {request.MediaFileName} - {request.MessageText}";
        }

        // 4. Append outgoing message into WhatsAppDb.Messages
        try
        {
            using var conn = new SqlConnection(_whatsAppConnStr);
            await conn.OpenAsync();

            int contactId = request.WhatsAppContactId;
            if (contactId <= 0)
            {
                contactId = await conn.QueryFirstOrDefaultAsync<int>(
                    "SELECT TOP 1 Id FROM Contacts WHERE PhoneNumber = @Phone", 
                    new { Phone = cleanPhone });
            }

            if (contactId > 0)
            {
                const string insertSql = @"
                    INSERT INTO Messages (ContactId, FromNumber, ToNumber, Body, MessageType, Direction, Status, ReceivedAt, SentAt, WhatsAppMessageId)
                    VALUES (@ContactId, @FromNumber, @ToNumber, @Body, @MessageType, 'outgoing', 'sent', GETUTCDATE(), GETUTCDATE(), @Wamid);

                    UPDATE Contacts SET LastContactAt = GETUTCDATE() WHERE Id = @ContactId;
                ";

                await conn.ExecuteAsync(insertSql, new
                {
                    ContactId = contactId,
                    FromNumber = _businessPhoneNumber,
                    ToNumber = cleanPhone,
                    Body = recordedBody,
                    MessageType = msgType,
                    Wamid = wamid ?? $"local_{Guid.NewGuid():N}"
                });
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to record outgoing message into WhatsAppDb for {Phone}", cleanPhone);
        }

        // 5. Update WhatsAppInquiryTicket state in CRMLeads
        try
        {
            var ticket = await _db.WhatsAppInquiryTickets
                .FirstOrDefaultAsync(t => t.WhatsAppContactId == request.WhatsAppContactId || t.CustomerPhone == cleanPhone);

            if (ticket != null)
            {
                ticket.LastInquiryMessage = recordedBody;
                ticket.LastInquiryAt = DateTime.UtcNow;
                if (ticket.Status == "OpenQueue")
                {
                    ticket.Status = "InProgress";
                }
                if (request.AgentId.HasValue && ticket.AssignedAgentId == null)
                {
                    ticket.AssignedAgentId = request.AgentId;
                    ticket.AssignedAgentName = request.AgentName ?? "Agent";
                }
                await _db.SaveChangesAsync();
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to update WhatsAppInquiryTicket for {Phone}", cleanPhone);
        }

        return true;
    }

    public async Task<bool> ResolveInquiryAsync(int ticketId)
    {
        var ticket = await _db.WhatsAppInquiryTickets.FindAsync(ticketId);
        if (ticket == null) return false;

        ticket.Status = "Resolved";
        ticket.ResolvedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<WhatsAppDepartmentSummaryDto> GetDepartmentSummaryAsync()
    {
        var openTickets = await _db.WhatsAppInquiryTickets
            .AsNoTracking()
            .Where(t => t.Status == "OpenQueue")
            .ToListAsync();

        return new WhatsAppDepartmentSummaryDto
        {
            TotalOpen = openTickets.Count,
            OrderBookingCount = openTickets.Count(t => t.Department == "OrderBooking"),
            OperationSupportCount = openTickets.Count(t => t.Department == "OperationSupport"),
            HelpdeskCount = openTickets.Count(t => t.Department == "Helpdesk"),
            GeneralCount = openTickets.Count(t => t.Department == "GeneralInquiry")
        };
    }

    public async Task<WhatsAppMediaResult?> GetMessageMediaAsync(int messageId)
    {
        try
        {
            using var conn = new SqlConnection(_whatsAppConnStr);
            await conn.OpenAsync();

            const string sql = "SELECT Id, MessageType, Body, RawPayload FROM Messages WHERE Id = @Id";
            var row = await conn.QueryFirstOrDefaultAsync<dynamic>(sql, new { Id = messageId });
            if (row == null) return null;

            string messageType = (string)(row.MessageType ?? "text");
            string? rawPayload = (string?)row.RawPayload;

            // 1. Check local disk cache
            var cacheDir = Path.Combine(AppContext.BaseDirectory, "media_cache");
            if (!Directory.Exists(cacheDir)) Directory.CreateDirectory(cacheDir);

            var existingFiles = Directory.GetFiles(cacheDir, $"{messageId}_*.*");
            if (existingFiles.Length > 0)
            {
                var cachedPath = existingFiles[0];
                var bytes = await File.ReadAllBytesAsync(cachedPath);
                var ext = Path.GetExtension(cachedPath).ToLowerInvariant();
                var contentType = ext switch
                {
                    ".ogg" => "audio/ogg",
                    ".mp3" => "audio/mpeg",
                    ".jpg" or ".jpeg" => "image/jpeg",
                    ".png" => "image/png",
                    ".pdf" => "application/pdf",
                    _ => "application/octet-stream"
                };
                return new WhatsAppMediaResult
                {
                    Bytes = bytes,
                    ContentType = contentType,
                    FileName = Path.GetFileName(cachedPath)
                };
            }

            // 2. Try parsing media ID from RawPayload
            string? mediaId = null;
            string? mimeType = null;
            string? fileName = null;

            if (!string.IsNullOrWhiteSpace(rawPayload))
            {
                try
                {
                    using var doc = JsonDocument.Parse(rawPayload);
                    if (doc.RootElement.TryGetProperty("entry", out var entryEl) &&
                        entryEl.GetArrayLength() > 0 &&
                        entryEl[0].TryGetProperty("changes", out var changesEl) &&
                        changesEl.GetArrayLength() > 0 &&
                        changesEl[0].TryGetProperty("value", out var valEl) &&
                        valEl.TryGetProperty("messages", out var msgsEl) &&
                        msgsEl.GetArrayLength() > 0)
                    {
                        var msgObj = msgsEl[0];
                        string typeKey = msgObj.TryGetProperty("type", out var tProp) ? tProp.GetString() ?? messageType : messageType;

                        if (msgObj.TryGetProperty(typeKey, out var mediaObj))
                        {
                            if (mediaObj.TryGetProperty("id", out var idProp)) mediaId = idProp.GetString();
                            if (mediaObj.TryGetProperty("mime_type", out var mimeProp)) mimeType = mimeProp.GetString();
                            if (mediaObj.TryGetProperty("filename", out var fnProp)) fileName = fnProp.GetString();
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to parse RawPayload JSON for message {Id}", messageId);
                }
            }

            // 3. If mediaId found, attempt download from Meta Cloud API
            if (!string.IsNullOrWhiteSpace(mediaId))
            {
                try
                {
                    var httpClient = _httpClientFactory.CreateClient("WhatsApp");
                    var metaMediaUrl = $"{_apiVersion}/{mediaId}";
                    var req = new HttpRequestMessage(HttpMethod.Get, metaMediaUrl);
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _accessToken);

                    var resp = await httpClient.SendAsync(req);
                    if (resp.IsSuccessStatusCode)
                    {
                        var respStr = await resp.Content.ReadAsStringAsync();
                        using var mdoc = JsonDocument.Parse(respStr);
                        if (mdoc.RootElement.TryGetProperty("url", out var dlUrlProp))
                        {
                            var downloadUrl = dlUrlProp.GetString();
                            if (!string.IsNullOrWhiteSpace(downloadUrl))
                            {
                                var dlReq = new HttpRequestMessage(HttpMethod.Get, downloadUrl);
                                dlReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _accessToken);
                                dlReq.Headers.Add("User-Agent", "curl/7.68.0");
                                var dlResp = await httpClient.SendAsync(dlReq);
                                if (dlResp.IsSuccessStatusCode)
                                {
                                    var dlBytes = await dlResp.Content.ReadAsByteArrayAsync();
                                    var ext = mimeType?.Contains("ogg") == true ? ".ogg" : (mimeType?.Contains("png") == true ? ".png" : (mimeType?.Contains("pdf") == true ? ".pdf" : ".jpg"));
                                    var savePath = Path.Combine(cacheDir, $"{messageId}_{mediaId}{ext}");
                                    await File.WriteAllBytesAsync(savePath, dlBytes);

                                    return new WhatsAppMediaResult
                                    {
                                        Bytes = dlBytes,
                                        ContentType = mimeType ?? "application/octet-stream",
                                        FileName = fileName ?? Path.GetFileName(savePath)
                                    };
                                }
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to download media {MediaId} from Meta", mediaId);
                }
            }

            // 4. Fallback / placeholder content
            if (messageType == "image")
            {
                var svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"400\" height=\"300\" viewBox=\"0 0 400 300\"><rect width=\"400\" height=\"300\" fill=\"#e2e8f0\"/><text x=\"50%\" y=\"50%\" dominant-baseline=\"middle\" text-anchor=\"middle\" font-family=\"sans-serif\" font-size=\"18\" fill=\"#64748b\">📷 WhatsApp Photo</text></svg>";
                return new WhatsAppMediaResult
                {
                    Bytes = Encoding.UTF8.GetBytes(svg),
                    ContentType = "image/svg+xml",
                    FileName = "image.svg"
                };
            }

            return null;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in GetMessageMediaAsync for message {Id}", messageId);
            return null;
        }
    }

    private static string CleanPhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return string.Empty;
        var digits = new string(phone.Where(char.IsDigit).ToArray());
        if (digits.StartsWith("00")) digits = digits.Substring(2);
        return digits;
    }

    private class WhatsAppSyncRow
    {
        public int WhatsAppContactId { get; set; }
        public string? PhoneNumber { get; set; }
        public string? CustomerName { get; set; }
        public DateTime LastContactAt { get; set; }
        public string? LastMessageText { get; set; }
        public DateTime? LastMessageTime { get; set; }
        public string? Direction { get; set; }
        public string? MessageType { get; set; }
    }

    private class WhatsAppMessageRow
    {
        public int Id { get; set; }
        public string? Direction { get; set; }
        public string? FromNumber { get; set; }
        public string? ToNumber { get; set; }
        public string? Body { get; set; }
        public string? MessageType { get; set; }
        public DateTime Timestamp { get; set; }
        public string? Status { get; set; }
    }
}
