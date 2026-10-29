using System;

using System.Collections.Generic;

using System.IO;

using System.Linq;

using System.Net.Http;

using System.Net.Http.Headers;

using System.Text;

using System.Text.Json;

using System.Threading.Tasks;

using Dapper;

using Khadra.Dashboard.Models;

using Microsoft.AspNetCore.Hosting;

using Microsoft.Data.SqlClient;

using Microsoft.Extensions.Configuration;

using Microsoft.Extensions.Logging;



namespace Khadra.Dashboard.Services;



public class WhatsAppInquiryService

{

    private readonly string _connectionString;

    private readonly IConfiguration _config;

    private readonly HttpClient _http;

    private readonly IWebHostEnvironment _env;

    private readonly ILogger<WhatsAppInquiryService> _logger;

    private readonly string _uploadsDir;



    private readonly string _accessToken;

    private readonly string _phoneNumberId;

    private readonly string _businessPhoneNumber;

    private readonly string _apiVersion;

    private readonly string _serverApiBaseUrl;

    private readonly bool _serverApiEnabled;



    public WhatsAppInquiryService(

        IConfiguration config, 

        HttpClient http, 

        IWebHostEnvironment env,

        ILogger<WhatsAppInquiryService> logger)

    {

        _config = config;

        _http = http;

        _env = env;

        _logger = logger;



        _connectionString = config.GetConnectionString("DefaultConnection") 

            ?? throw new InvalidOperationException("DefaultConnection string not found.");



        _accessToken = _config["WhatsApp:AccessToken"] ?? string.Empty;

        _phoneNumberId = _config["WhatsApp:PhoneNumberId"] ?? "1244362872095428";

        _businessPhoneNumber = _config["WhatsApp:PhoneNumber"] ?? "9668001000162";

        _apiVersion = _config["WhatsApp:ApiVersion"] ?? "v21.0";



        _serverApiBaseUrl = _config["ChatbotServerApi:BaseUrl"] ?? "https://erp.greenconcrete.sa:8010/ChatbotWhatsappApi";

        _serverApiEnabled = bool.TryParse(_config["ChatbotServerApi:Enabled"], out var enabled) ? enabled : true;



        var webRoot = _env.WebRootPath ?? Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");

        _uploadsDir = Path.Combine(webRoot, "uploads");

        if (!Directory.Exists(_uploadsDir))

        {

            Directory.CreateDirectory(_uploadsDir);

        }

    }



    public async Task<DepartmentSummaryDto> GetDepartmentSummaryAsync()

    {

        var summary = new DepartmentSummaryDto();

        try

        {

            using var conn = new SqlConnection(_connectionString);

            await conn.OpenAsync();



            const string sql = @"

                SELECT 

                    ISNULL(Department, 'GeneralInquiry') AS Department,

                    Status,

                    COUNT(*) AS Cnt

                FROM CRMLeads.dbo.WhatsAppInquiryTickets

                GROUP BY Department, Status

            ";



            var rows = (await conn.QueryAsync(sql)).ToList();



            foreach (var r in rows)

            {

                string dept = (string)r.Department ?? "Helpdesk";

                string status = (string)r.Status ?? "OpenQueue";

                int cnt = (int)r.Cnt;



                bool isOpen = !status.Equals("Resolved", StringComparison.OrdinalIgnoreCase);



                if (isOpen)

                {

                    summary.TotalOpen += cnt;

                    if (dept.Contains("Order", StringComparison.OrdinalIgnoreCase) || 

                        dept.Contains("Sales", StringComparison.OrdinalIgnoreCase) || 

                        dept.Contains("Quote", StringComparison.OrdinalIgnoreCase) ||

                        dept.Contains("Booking", StringComparison.OrdinalIgnoreCase))

                    {

                        summary.SalesCount += cnt;

                    }

                    else if (dept.Contains("Operation", StringComparison.OrdinalIgnoreCase) || 

                             dept.Contains("Urgent", StringComparison.OrdinalIgnoreCase) || 

                             dept.Contains("Delivery", StringComparison.OrdinalIgnoreCase) ||

                             dept.Contains("Dispatch", StringComparison.OrdinalIgnoreCase))

                    {

                        summary.OperationsCount += cnt;

                    }

                    else

                    {

                        summary.HelpdeskCount += cnt;

                    }

                }

                else

                {

                    summary.TotalResolved += cnt;

                }

            }



            // Fallback: If no tickets found, count active contacts from WhatsAppDb

            if (summary.TotalOpen == 0 && summary.TotalResolved == 0)

            {

                var totalContacts = await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Contacts WHERE IsActive = 1");

                summary.TotalOpen = totalContacts;

                summary.HelpdeskCount = totalContacts;

            }

        }

        catch (Exception ex)

        {

            _logger.LogError(ex, "Error getting department summary from CRM WhatsApp tickets");

        }



        return summary;

    }



    public async Task<List<InquiryItemDto>> GetInquiriesAsync(

        string? department = null,

        string? status = null,

        string? search = null)

    {

        try

        {

            using var conn = new SqlConnection(_connectionString);

            await conn.OpenAsync();



            // Unified Query: contacts from WhatsAppDb, synced support tickets from CRMLeads.dbo.WhatsAppInquiryTickets

            const string sql = @"

                SELECT 

                    c.Id AS ContactId,

                    c.PhoneNumber,

                    ISNULL(NULLIF(t.CustomerName, ''), ISNULL(NULLIF(c.Name, ''), c.PhoneNumber)) AS CustomerName,

                    c.LastContactAt,

                    m.Body AS LastMessageText,

                    m.ReceivedAt AS LastMessageTime,

                    m.Direction,

                    inMsg.ReceivedAt AS LastIncomingTime,

                    ISNULL(t.Id, 0) AS TicketId,

                    t.TicketNumber AS TicketNumber,

                    ISNULL(t.Department, 'Helpdesk') AS Department,

                    ISNULL(t.Status, 'OpenQueue') AS Status,

                    t.AssignedAgentName,

                    t.LastInquiryMessage AS TicketSummary

                FROM Contacts c

                OUTER APPLY (

                    SELECT TOP 1 Body, ReceivedAt, Direction

                    FROM Messages 

                    WHERE ContactId = c.Id 

                    ORDER BY Id DESC

                ) m

                OUTER APPLY (

                    SELECT TOP 1 ReceivedAt

                    FROM Messages 

                    WHERE ContactId = c.Id 

                      AND (Direction = 'incoming' OR Direction = 'inbound')

                    ORDER BY Id DESC

                ) inMsg

                LEFT JOIN CRMLeads.dbo.WhatsAppInquiryTickets t ON t.WhatsAppContactId = c.Id

                WHERE c.IsActive = 1

                ORDER BY ISNULL(m.ReceivedAt, c.LastContactAt) DESC

            ";



            var rows = (await conn.QueryAsync(sql)).ToList();



            var result = new List<InquiryItemDto>();



            foreach (var r in rows)

            {

                string rDept = (string)r.Department ?? "Helpdesk";

                string rStatus = (string)r.Status ?? "OpenQueue";

                string rPhone = (string)r.PhoneNumber ?? string.Empty;

                string rName = (string)r.CustomerName ?? rPhone;

                string? rMsg = (string?)r.LastMessageText;

                string? tSummary = (string?)r.TicketSummary;

                string? agent = (string?)r.AssignedAgentName;

                DateTime? lastInTime = (DateTime?)r.LastIncomingTime;

                DateTime rTime = r.LastMessageTime != null ? (DateTime)r.LastMessageTime : (DateTime)r.LastContactAt;

                int ticketId = (int)r.TicketId;

                string? rawTicketNumber = (string?)r.TicketNumber;

                string? tktNum = !string.IsNullOrWhiteSpace(rawTicketNumber) 

                    ? rawTicketNumber 

                    : (ticketId > 0 ? $"GC-SUP-{ticketId:D6}" : null);



                // Standardize Department into the 3 Core Departments: Sales, Operations, Helpdesk

                string normalizedDept;

                if (rDept.Contains("Sales", StringComparison.OrdinalIgnoreCase) || 

                    rDept.Contains("Order", StringComparison.OrdinalIgnoreCase) || 

                    rDept.Contains("Quote", StringComparison.OrdinalIgnoreCase) || 

                    rDept.Contains("Booking", StringComparison.OrdinalIgnoreCase))

                {

                    normalizedDept = "Sales";

                }

                else if (rDept.Contains("Operation", StringComparison.OrdinalIgnoreCase) || 

                         rDept.Contains("Urgent", StringComparison.OrdinalIgnoreCase) || 

                         rDept.Contains("Delivery", StringComparison.OrdinalIgnoreCase) ||

                         rDept.Contains("Dispatch", StringComparison.OrdinalIgnoreCase))

                {

                    normalizedDept = "Operations";

                }

                else

                {

                    normalizedDept = "Helpdesk";

                }



                // Department classification fallback if still Helpdesk and message hints at Sales or Operations

                if (normalizedDept == "Helpdesk" && !string.IsNullOrWhiteSpace(rMsg))

                {

                    var lm = rMsg.ToLowerInvariant();

                    if (lm.Contains("quote") || lm.Contains("سعر") || lm.Contains("order") || lm.Contains("طلب") || lm.Contains("حجز") || lm.Contains("booking"))

                    {

                        normalizedDept = "Sales";

                    }

                    else if (lm.Contains("pour") || lm.Contains("صب") || lm.Contains("pump") || lm.Contains("مضخة") || lm.Contains("urgent") || lm.Contains("عاجل") || lm.Contains("tracking") || lm.Contains("تأخر") || lm.Contains("شاحنة"))

                    {

                        normalizedDept = "Operations";

                    }

                }



                // Filter by Department

                if (!string.IsNullOrWhiteSpace(department) && !department.Equals("All", StringComparison.OrdinalIgnoreCase))

                {

                    string target = department switch

                    {

                        "OrderBooking" => "Sales",

                        "OperationSupport" => "Operations",

                        "General" or "GeneralInquiry" => "Helpdesk",

                        _ => department

                    };



                    if (!normalizedDept.Equals(target, StringComparison.OrdinalIgnoreCase))

                    {

                        continue;

                    }

                }



                // Filter by Status

                if (!string.IsNullOrWhiteSpace(status) && !status.Equals("All", StringComparison.OrdinalIgnoreCase))

                {

                    if (!rStatus.Equals(status, StringComparison.OrdinalIgnoreCase))

                        continue;

                }



                // Filter by Search (phone, name, message, or ticket number)

                if (!string.IsNullOrWhiteSpace(search))

                {

                    var s = search.Trim().ToLowerInvariant();

                    if (!rPhone.ToLowerInvariant().Contains(s) &&

                        !rName.ToLowerInvariant().Contains(s) &&

                        (tktNum == null || !tktNum.ToLowerInvariant().Contains(s)) &&

                        (rMsg == null || !rMsg.ToLowerInvariant().Contains(s)))

                    {

                        continue;

                    }

                }



                result.Add(new InquiryItemDto

                {

                    ContactId = (int)r.ContactId,

                    PhoneNumber = rPhone,

                    CustomerName = rName,

                    Department = normalizedDept,

                    Status = rStatus,

                    LastMessageText = rMsg,

                    LastMessageTime = rTime,

                    TicketId = ticketId > 0 ? ticketId : null,

                    TicketNumber = tktNum,

                    TicketSummary = tSummary,

                    AssignedAgentName = agent,

                    UnreadCount = rStatus == "OpenQueue" ? 1 : 0,

                    LastIncomingTime = lastInTime

                });

            }



            return result;

        }

        catch (Exception ex)

        {

            _logger.LogError(ex, "Error getting inquiries");

            return new List<InquiryItemDto>();

        }

    }



    public async Task<List<MessageItemDto>> GetChatHistoryAsync(int contactId)

    {

        try

        {

            using var conn = new SqlConnection(_connectionString);

            await conn.OpenAsync();



            const string sql = @"

                SELECT 

                    Id,

                    Direction,

                    FromNumber,

                    ToNumber,

                    Body,

                    MessageType,

                    RawPayload,

                    ReceivedAt AS Timestamp,

                    Status

                FROM Messages

                WHERE ContactId = @ContactId

                ORDER BY ReceivedAt ASC

            ";



            var rows = (await conn.QueryAsync<MessageItemDto>(sql, new { ContactId = contactId })).ToList();



            foreach (var m in rows)

            {

                if (!string.IsNullOrWhiteSpace(m.RawPayload))

                {

                    try

                    {

                        using var doc = JsonDocument.Parse(m.RawPayload);

                        var root = doc.RootElement;

                        if (root.TryGetProperty("mediaUrl", out var mUrl) && mUrl.ValueKind == JsonValueKind.String)

                        {

                            m.MediaUrl = mUrl.GetString();

                        }

                        if (root.TryGetProperty("fileName", out var fName) && fName.ValueKind == JsonValueKind.String)

                        {

                            m.MediaFileName = fName.GetString();

                        }

                        if (root.TryGetProperty("fileSizeBytes", out var fSize) && fSize.ValueKind == JsonValueKind.Number)

                        {

                            m.MediaSizeBytes = fSize.GetInt64();

                        }



                        // Also parse incoming Meta webhook payload

                        if (root.TryGetProperty("entry", out var entryArr) && entryArr.ValueKind == JsonValueKind.Array && entryArr.GetArrayLength() > 0)

                        {

                            var firstEntry = entryArr[0];

                            if (firstEntry.TryGetProperty("changes", out var chgArr) && chgArr.ValueKind == JsonValueKind.Array && chgArr.GetArrayLength() > 0)

                            {

                                var firstChg = chgArr[0];

                                if (firstChg.TryGetProperty("value", out var val) && val.ValueKind == JsonValueKind.Object)

                                {

                                    if (val.TryGetProperty("messages", out var msgArr) && msgArr.ValueKind == JsonValueKind.Array && msgArr.GetArrayLength() > 0)

                                    {

                                        var firstMsg = msgArr[0];



                                        string? msgType = null;

                                        if (firstMsg.TryGetProperty("type", out var typeEl) && typeEl.ValueKind == JsonValueKind.String)

                                        {

                                            msgType = typeEl.GetString();

                                        }



                                        // Extract media ID for incoming audio, image, document, video

                                        string? incomingMediaId = null;



                                        if ((msgType == "document" || string.IsNullOrEmpty(msgType)) && 

                                            firstMsg.TryGetProperty("document", out var docEl) && docEl.ValueKind == JsonValueKind.Object)

                                        {

                                            if (docEl.TryGetProperty("id", out var dId) && dId.ValueKind == JsonValueKind.String)

                                                incomingMediaId = dId.GetString();

                                            if (docEl.TryGetProperty("filename", out var fn) && fn.ValueKind == JsonValueKind.String)

                                                m.MediaFileName = fn.GetString();

                                            if (docEl.TryGetProperty("caption", out var cap) && cap.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(cap.GetString()))

                                                m.Body = cap.GetString()!;

                                        }

                                        else if ((msgType == "image" || string.IsNullOrEmpty(msgType)) && 

                                                 firstMsg.TryGetProperty("image", out var imgEl) && imgEl.ValueKind == JsonValueKind.Object)

                                        {

                                            if (imgEl.TryGetProperty("id", out var iId) && iId.ValueKind == JsonValueKind.String)

                                                incomingMediaId = iId.GetString();

                                            if (imgEl.TryGetProperty("caption", out var cap) && cap.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(cap.GetString()))

                                                m.Body = cap.GetString()!;

                                        }

                                        else if ((msgType == "audio" || msgType == "voice" || string.IsNullOrEmpty(msgType)) && 

                                                 firstMsg.TryGetProperty("audio", out var audioEl) && audioEl.ValueKind == JsonValueKind.Object)

                                        {

                                            if (audioEl.TryGetProperty("id", out var aId) && aId.ValueKind == JsonValueKind.String)

                                                incomingMediaId = aId.GetString();

                                        }

                                        else if (msgType == "video" && 

                                                 firstMsg.TryGetProperty("video", out var vidEl) && vidEl.ValueKind == JsonValueKind.Object)

                                        {

                                            if (vidEl.TryGetProperty("id", out var vId) && vId.ValueKind == JsonValueKind.String)

                                                incomingMediaId = vId.GetString();

                                        }



                                        if (!string.IsNullOrEmpty(incomingMediaId))

                                        {

                                            m.MediaUrl = $"/api/whatsapp/media/{incomingMediaId}";



                                            // Check if already cached locally on server to get exact file size

                                            try

                                            {

                                                var cached = Directory.GetFiles(_uploadsDir, $"{incomingMediaId}.*");

                                                if (cached.Length > 0)

                                                {

                                                    var fi = new FileInfo(cached[0]);

                                                    m.MediaSizeBytes = fi.Length;

                                                    if (string.IsNullOrWhiteSpace(m.MediaFileName))

                                                    {

                                                        m.MediaFileName = fi.Name;

                                                    }

                                                }

                                            }

                                            catch { }

                                        }

                                    }

                                }

                            }

                        }

                    }

                    catch (Exception ex)

                    {

                        _logger.LogWarning(ex, "Failed to parse RawPayload for message {Id}", m.Id);

                    }

                }



                // Friendly fallback filename for media without explicit name

                if (string.IsNullOrWhiteSpace(m.MediaFileName))

                {

                    if (m.MessageType == "image") m.MediaFileName = "WhatsApp_Photo.jpg";

                    else if (m.MessageType == "audio" || m.MessageType == "voice") m.MediaFileName = "Voice_Note.ogg";

                    else if (m.MessageType == "document") m.MediaFileName = "Document.pdf";

                }

            }



            // Deduplicate any historical double-logged outgoing messages

            var deduplicated = new List<MessageItemDto>();

            foreach (var m in rows)

            {

                if (m.Direction?.Equals("outgoing", StringComparison.OrdinalIgnoreCase) == true &&

                    deduplicated.Any(prev =>

                        prev.Direction?.Equals("outgoing", StringComparison.OrdinalIgnoreCase) == true &&

                        prev.Body == m.Body &&

                        Math.Abs((prev.Timestamp - m.Timestamp).TotalSeconds) <= 10))

                {

                    continue; // Skip duplicate record

                }

                deduplicated.Add(m);

            }



            return deduplicated;

        }

        catch (Exception ex)

        {

            _logger.LogError(ex, "Error fetching chat history for ContactId {ContactId}", contactId);

            return new List<MessageItemDto>();

        }

    }



    public async Task<List<TicketItemDto>> GetCustomerTicketsAsync(string phoneNumber)

    {

        try

        {

            var clean = phoneNumber.Replace("+", "").Replace(" ", "").Replace("-", "").Trim();

            using var conn = new SqlConnection(_connectionString);

            await conn.OpenAsync();



            const string sql = @"

                SELECT 

                    Id,

                    TicketNumber,

                    PhoneNumber,

                    CustomerName,

                    Department,

                    Category,

                    Status,

                    Summary,

                    CreatedAt,

                    ResolvedAt

                FROM WhatsAppDb.dbo.Tickets

                WHERE (PhoneNumber = @Phone OR PhoneNumber = @Clean)

                UNION ALL

                SELECT 

                    Id,

                    TicketNumber,

                    CustomerPhone AS PhoneNumber,

                    CustomerName,

                    Department,

                    'Support' AS Category,

                    Status,

                    LastInquiryMessage AS Summary,

                    CreatedAt,

                    ResolvedAt

                FROM CRMLeads.dbo.WhatsAppInquiryTickets

                WHERE (CustomerPhone = @Phone OR CustomerPhone = @Clean)

                  AND TicketNumber IS NOT NULL

            ";



            var rows = (await conn.QueryAsync<TicketItemDto>(sql, new { Phone = phoneNumber, Clean = clean })).ToList();



            // Deduplicate by TicketNumber so only one clean unified record exists per ticket reference

            var distinctTickets = rows

                .Where(t => !string.IsNullOrWhiteSpace(t.TicketNumber))

                .GroupBy(t => t.TicketNumber, StringComparer.OrdinalIgnoreCase)

                .Select(g => g.OrderByDescending(t => t.CreatedAt).First())

                .OrderByDescending(t => t.CreatedAt)

                .ToList();



            return distinctTickets;

        }

        catch (Exception ex)

        {

            _logger.LogError(ex, "Error fetching tickets for {Phone}", phoneNumber);

            return new List<TicketItemDto>();

        }

    }



    public async Task<string?> UploadMediaToMetaAsync(byte[] fileBytes, string fileName, string mimeType)

    {

        try

        {

            using var form = new MultipartFormDataContent();

            form.Add(new StringContent("whatsapp"), "messaging_product");

            form.Add(new StringContent(mimeType), "type");



            var fileContent = new ByteArrayContent(fileBytes);

            fileContent.Headers.ContentType = new MediaTypeHeaderValue(mimeType);

            form.Add(fileContent, "file", fileName);



            var url = $"https://graph.facebook.com/{_apiVersion}/{_phoneNumberId}/media";

            using var req = new HttpRequestMessage(HttpMethod.Post, url);

            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _accessToken);

            req.Content = form;



            var response = await _http.SendAsync(req);

            var respBody = await response.Content.ReadAsStringAsync();



            if (response.IsSuccessStatusCode)

            {

                using var doc = JsonDocument.Parse(respBody);

                if (doc.RootElement.TryGetProperty("id", out var idProp))

                {

                    var mediaId = idProp.GetString();

                    _logger.LogInformation("✅ Meta media upload succeeded | ID: {MediaId} | File: {File}", mediaId, fileName);

                    return mediaId;

                }

            }



            _logger.LogWarning("Meta media upload failed. Status: {Status}, Body: {Body}", response.StatusCode, respBody);

            return null;

        }

        catch (Exception ex)

        {

            _logger.LogError(ex, "Error uploading media {File} to Meta", fileName);

            return null;

        }

    }



    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, System.Threading.SemaphoreSlim> _mediaLocks = new();



    public async Task<(Stream? stream, string mimeType)> GetMediaStreamAsync(string mediaId)

    {

        try

        {

            if (string.IsNullOrWhiteSpace(mediaId)) return (null, "application/octet-stream");



            if (!Directory.Exists(_uploadsDir)) Directory.CreateDirectory(_uploadsDir);



            // Helper to get mime type from extension

            static string GetMimeType(string ext) => ext switch

            {

                ".ogg" or ".opus" => "audio/ogg",

                ".mp3" => "audio/mpeg",

                ".wav" => "audio/wav",

                ".m4a" or ".mp4" => "audio/mp4",

                ".jpg" or ".jpeg" => "image/jpeg",

                ".png" => "image/png",

                ".webp" => "image/webp",

                ".pdf" => "application/pdf",

                ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",

                ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",

                ".pptx" => "application/vnd.openxmlformats-officedocument.presentationml.presentation",

                ".doc" => "application/msword",

                ".xls" => "application/vnd.ms-excel",

                ".zip" => "application/zip",

                _ => "application/octet-stream"

            };



            // 1. Fast path: check if cached locally on server disk

            var matchedFiles = Directory.GetFiles(_uploadsDir, $"{mediaId}.*");

            var validCached = matchedFiles.FirstOrDefault(f => !f.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase));

            if (validCached != null)

            {

                var ext = Path.GetExtension(validCached).ToLowerInvariant();

                var mime = GetMimeType(ext);

                return (new FileStream(validCached, FileMode.Open, FileAccess.Read, FileShare.ReadWrite), mime);

            }



            // 2. Lock per mediaId to avoid simultaneous Meta downloads/file collisions

            var sem = _mediaLocks.GetOrAdd(mediaId, _ => new System.Threading.SemaphoreSlim(1, 1));

            await sem.WaitAsync();

            try

            {

                // Double check under lock in case another thread just completed downloading it

                matchedFiles = Directory.GetFiles(_uploadsDir, $"{mediaId}.*");

                validCached = matchedFiles.FirstOrDefault(f => !f.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase));

                if (validCached != null)

                {

                    var ext = Path.GetExtension(validCached).ToLowerInvariant();

                    var mime = GetMimeType(ext);

                    return (new FileStream(validCached, FileMode.Open, FileAccess.Read, FileShare.ReadWrite), mime);

                }



                // Fetch media URL from Meta Graph API

                var metaUrl = $"https://graph.facebook.com/{_apiVersion}/{mediaId}";

                using var reqInfo = new HttpRequestMessage(HttpMethod.Get, metaUrl);

                reqInfo.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _accessToken);



                var respInfo = await _http.SendAsync(reqInfo);

                if (!respInfo.IsSuccessStatusCode)

                {

                    _logger.LogWarning("Meta media info lookup failed for {MediaId}: {Status}", mediaId, respInfo.StatusCode);

                    return (null, "application/octet-stream");

                }



                var infoBody = await respInfo.Content.ReadAsStringAsync();

                using var doc = JsonDocument.Parse(infoBody);

                var root = doc.RootElement;



                if (!root.TryGetProperty("url", out var downloadUrlProp))

                {

                    _logger.LogWarning("Meta response missing 'url' property for {MediaId}", mediaId);

                    return (null, "application/octet-stream");

                }



                var downloadUrl = downloadUrlProp.GetString();

                var mimeType = root.TryGetProperty("mime_type", out var mtProp) ? mtProp.GetString() ?? "application/octet-stream" : "application/octet-stream";



                if (string.IsNullOrEmpty(downloadUrl)) return (null, mimeType);



                // Download media bytes from Meta lookaside URL

                using var reqDownload = new HttpRequestMessage(HttpMethod.Get, downloadUrl);

                reqDownload.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _accessToken);

                reqDownload.Headers.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64)");



                var respDownload = await _http.SendAsync(reqDownload);

                if (!respDownload.IsSuccessStatusCode)

                {

                    _logger.LogWarning("Meta media download failed for {MediaId} from {Url}: {Status}", mediaId, downloadUrl, respDownload.StatusCode);

                    return (null, mimeType);

                }



                var fileBytes = await respDownload.Content.ReadAsByteArrayAsync();



                // Determine file extension

                var extSave = mimeType.ToLowerInvariant() switch

                {

                    var m when m.Contains("ogg") || m.Contains("opus") => ".ogg",

                    var m when m.Contains("mpeg") || m.Contains("mp3") => ".mp3",

                    var m when m.Contains("mp4") || m.Contains("m4a") => ".m4a",

                    var m when m.Contains("jpeg") || m.Contains("jpg") => ".jpg",

                    var m when m.Contains("png") => ".png",

                    var m when m.Contains("webp") => ".webp",

                    var m when m.Contains("pdf") => ".pdf",

                    var m when m.Contains("word") || m.Contains("officedocument.wordprocessingml") => ".docx",

                    var m when m.Contains("excel") || m.Contains("officedocument.spreadsheetml") => ".xlsx",

                    var m when m.Contains("presentation") || m.Contains("officedocument.presentationml") => ".pptx",

                    var m when m.Contains("msword") => ".doc",

                    var m when m.Contains("ms-excel") => ".xls",

                    var m when m.Contains("zip") => ".zip",

                    _ => ".bin"

                };



                var savePath = Path.Combine(_uploadsDir, $"{mediaId}{extSave}");

                var tmpPath = Path.Combine(_uploadsDir, $"{mediaId}_{Guid.NewGuid():N}.tmp");

                await File.WriteAllBytesAsync(tmpPath, fileBytes);

                if (File.Exists(savePath)) File.Delete(savePath);

                File.Move(tmpPath, savePath);



                _logger.LogInformation("✅ Cached media file locally on server: {Path} ({Bytes} bytes)", savePath, fileBytes.Length);



                return (new FileStream(savePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite), mimeType);

            }

            finally

            {

                sem.Release();

            }

        }

        catch (Exception ex)

        {

            _logger.LogError(ex, "Error streaming media for {MediaId}", mediaId);

            return (null, "application/octet-stream");

        }

    }



    public async Task<int> GetGlobalMaxMessageIdAsync()

    {

        try

        {

            using var conn = new SqlConnection(_connectionString);

            await conn.OpenAsync();

            return await conn.ExecuteScalarAsync<int>("SELECT ISNULL(MAX(Id), 0) FROM Messages");

        }

        catch

        {

            return 0;

        }

    }



    public async Task<bool> SendReplyAsync(

        int contactId,

        string recipientPhone,

        string messageText,

        string? mediaBase64 = null,

        string? mediaFileName = null,

        string? mediaType = null,

        string? agentName = null,

        bool bypass24hWindow = false)

    {

        try

        {

            var cleanPhone = recipientPhone.Replace("+", "").Replace(" ", "").Replace("-", "").Trim();



            // ── 24-Hour WhatsApp Billing Window Safeguard ─────────────────────────

            if (!bypass24hWindow)

            {

                using var checkConn = new SqlConnection(_connectionString);

                var lastIn = await checkConn.QueryFirstOrDefaultAsync<DateTime?>(

                    "SELECT TOP 1 ReceivedAt FROM Messages WHERE ContactId = @ContactId AND Direction = 'incoming' ORDER BY Id DESC",

                    new { ContactId = contactId }

                );



                if (!lastIn.HasValue || (DateTime.UtcNow - lastIn.Value).TotalHours >= 24)

                {

                    _logger.LogWarning("Outbound reply blocked: 24-hour service window expired for Contact #{ContactId} ({Phone}). Last inbound: {Time}. Bypass is false.", contactId, recipientPhone, lastIn);

                    return false;

                }

            }



            bool sent = false;

            bool sentViaServerApi = false;

            string? waMessageId = null;

            string? localMediaUrl = null;

            string? uploadedMediaId = null;

            string finalMessageType = "text";

            string savedBody = messageText;

            byte[]? fileBytes = null;



            // ── Case 1: Sending Media Attachment (Document, Image, Voice) ─────────

            if (!string.IsNullOrWhiteSpace(mediaBase64))

            {

                try

                {

                    fileBytes = Convert.FromBase64String(mediaBase64);

                    var ext = Path.GetExtension(mediaFileName ?? "").ToLowerInvariant();



                    // Detect MIME type

                    string mime = ext switch

                    {

                        ".pdf" => "application/pdf",

                        ".png" => "image/png",

                        ".jpg" or ".jpeg" => "image/jpeg",

                        ".webp" => "image/webp",

                        ".ogg" or ".opus" => "audio/ogg",

                        ".mp3" => "audio/mpeg",

                        ".wav" => "audio/wav",

                        ".m4a" or ".mp4" => "audio/mp4",

                        ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",

                        ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",

                        _ => "application/octet-stream"

                    };



                    // Detect category

                    finalMessageType = mediaType?.ToLowerInvariant() switch

                    {

                        "image" or "photo" => "image",

                        "audio" or "voice" => "audio",

                        _ => (mime.StartsWith("image/") ? "image" : (mime.StartsWith("audio/") ? "audio" : "document"))

                    };



                    // Save locally to wwwroot/uploads

                    try

                    {

                        var uploadsDir = _uploadsDir;

                        if (!Directory.Exists(uploadsDir)) Directory.CreateDirectory(uploadsDir);

                        var safeName = $"{Guid.NewGuid():N}_{Path.GetFileName(mediaFileName ?? $"attachment{ext}")}";

                        var fullSavePath = Path.Combine(uploadsDir, safeName);

                        await File.WriteAllBytesAsync(fullSavePath, fileBytes);

                        localMediaUrl = $"/uploads/{safeName}";

                    }

                    catch (Exception fileSaveEx)

                    {

                        _logger.LogWarning(fileSaveEx, "Could not cache uploaded media to local wwwroot");

                    }



                    // Upload to Meta API

                    uploadedMediaId = await UploadMediaToMetaAsync(fileBytes, mediaFileName ?? $"file{ext}", mime);

                    var mediaId = uploadedMediaId;



                    if (!string.IsNullOrEmpty(mediaId))

                    {

                        var url = $"https://graph.facebook.com/{_apiVersion}/{_phoneNumberId}/messages";

                        using var req = new HttpRequestMessage(HttpMethod.Post, url);

                        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _accessToken);



                        object payload;

                        if (finalMessageType == "image")

                        {

                            payload = new

                            {

                                messaging_product = "whatsapp",

                                recipient_type = "individual",

                                to = cleanPhone,

                                type = "image",

                                image = string.IsNullOrWhiteSpace(messageText)

                                    ? (object)new { id = mediaId }

                                    : new { id = mediaId, caption = messageText }

                            };

                        }

                        else if (finalMessageType == "audio")

                        {

                            payload = new

                            {

                                messaging_product = "whatsapp",

                                recipient_type = "individual",

                                to = cleanPhone,

                                type = "audio",

                                audio = new { id = mediaId }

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

                                document = string.IsNullOrWhiteSpace(messageText)

                                    ? (object)new { id = mediaId, filename = mediaFileName ?? "document.pdf" }

                                    : new { id = mediaId, filename = mediaFileName ?? "document.pdf", caption = messageText }

                            };

                        }



                        req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

                        var response = await _http.SendAsync(req);

                        if (response.IsSuccessStatusCode)

                        {

                            sent = true;

                            var bodyStr = await response.Content.ReadAsStringAsync();

                            using var doc = JsonDocument.Parse(bodyStr);

                            if (doc.RootElement.TryGetProperty("messages", out var msgs) && msgs.GetArrayLength() > 0)

                            {

                                waMessageId = msgs[0].GetProperty("id").GetString();

                            }

                            _logger.LogInformation("✅ WhatsApp media message ({Type}) sent successfully to {Phone}", finalMessageType, cleanPhone);

                        }

                        else

                        {

                            var errStr = await response.Content.ReadAsStringAsync();

                            _logger.LogWarning("Meta WhatsApp media send error: {StatusCode} {Error}", response.StatusCode, errStr);

                        }

                    }



                    // Format display body

                    var prefixLabel = finalMessageType switch

                    {

                        "image" => "📷 [Image]",

                        "audio" => "🎙️ [Voice Note]",

                        _ => "📄 [Document]"

                    };

                    savedBody = string.IsNullOrWhiteSpace(messageText)

                        ? $"{prefixLabel} {mediaFileName}"

                        : $"{prefixLabel} {mediaFileName} — {messageText}";

                }

                catch (Exception mediaEx)

                {

                    _logger.LogError(mediaEx, "Failed to process media attachment for {Phone}", cleanPhone);

                }

            }



            // ── Case 2: Pure Text Message ──────────────────────────────────────────

            if (fileBytes == null)

            {

                // Method A: Send via Live Server API (Primary Sync)

                if (_serverApiEnabled && !string.IsNullOrWhiteSpace(_serverApiBaseUrl))

                {

                    try

                    {

                        sent = await SendViaServerApiAsync(cleanPhone, messageText);

                        if (sent)

                        {

                            sentViaServerApi = true;

                            _logger.LogInformation("✅ Message successfully sent via Live Server API to {Phone}", cleanPhone);

                        }

                    }

                    catch (Exception srvEx)

                    {

                        _logger.LogWarning(srvEx, "Live Server API send attempt failed, falling back to direct Meta API.");

                    }

                }



                // Method B: Direct Meta WhatsApp Cloud API Fallback

                if (!sent && !string.IsNullOrWhiteSpace(_accessToken))

                {

                    try

                    {

                        var url = $"https://graph.facebook.com/{_apiVersion}/{_phoneNumberId}/messages";

                        using var req = new HttpRequestMessage(HttpMethod.Post, url);

                        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _accessToken);



                        var payload = new

                        {

                            messaging_product = "whatsapp",

                            recipient_type = "individual",

                            to = cleanPhone,

                            type = "text",

                            text = new { body = messageText }

                        };



                        req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");



                        var response = await _http.SendAsync(req);

                        if (response.IsSuccessStatusCode)

                        {

                            sent = true;

                            var bodyStr = await response.Content.ReadAsStringAsync();

                            using var doc = JsonDocument.Parse(bodyStr);

                            if (doc.RootElement.TryGetProperty("messages", out var msgs) && msgs.GetArrayLength() > 0)

                            {

                                waMessageId = msgs[0].GetProperty("id").GetString();

                            }

                        }

                        else

                        {

                            var errStr = await response.Content.ReadAsStringAsync();

                            _logger.LogWarning("Meta WhatsApp API error: {StatusCode} {Error}", response.StatusCode, errStr);

                        }

                    }

                    catch (Exception apiEx)

                    {

                        _logger.LogWarning(apiEx, "Failed to call Meta Cloud API directly.");

                    }

                }

            }



            // ── Update Local Database Records ──────────────────────────────────────

            using var conn = new SqlConnection(_connectionString);

            await conn.OpenAsync();



            // Insert into Messages table if sent directly via Meta or media.

            // When sent via Server API, the API server has already recorded the message in the database.

            if (sent && !sentViaServerApi)

            {

                string payloadMetaJson = JsonSerializer.Serialize(new

                {

                    mediaUrl = localMediaUrl,

                    fileName = mediaFileName,

                    mediaType = finalMessageType,

                    fileSizeBytes = fileBytes?.Length ?? 0,

                    waMessageId = waMessageId,

                    mediaId = uploadedMediaId

                });



                const string insertSql = @"

                    INSERT INTO Messages 

                    (ContactId, WhatsAppMessageId, FromNumber, ToNumber, Body, MessageType, Direction, Status, ReceivedAt, RawPayload)

                    VALUES 

                    (@ContactId, @WhatsAppMessageId, @FromNumber, @ToNumber, @Body, @MessageType, 'outgoing', 'sent', GETUTCDATE(), @RawPayload);

                ";



                await conn.ExecuteAsync(insertSql, new

                {

                    ContactId = contactId,

                    WhatsAppMessageId = waMessageId ?? $"out_{Guid.NewGuid():N}",

                    FromNumber = _businessPhoneNumber,

                    ToNumber = cleanPhone,

                    Body = savedBody,

                    MessageType = finalMessageType,

                    RawPayload = payloadMetaJson

                });

            }



            // Update contact LastContactAt

            await conn.ExecuteAsync("UPDATE Contacts SET LastContactAt = GETUTCDATE() WHERE Id = @Id", new { Id = contactId });



            // Update CRMLeads.dbo.WhatsAppInquiryTickets

            try

            {

                const string updateCrmSql = @"

                    UPDATE CRMLeads.dbo.WhatsAppInquiryTickets 

                    SET LastInquiryMessage = @MessageText,

                        LastInquiryAt = GETUTCDATE(),

                        Status = CASE WHEN Status = 'OpenQueue' THEN 'InProgress' ELSE Status END,

                        AssignedAgentName = ISNULL(AssignedAgentName, @AgentName)

                    WHERE WhatsAppContactId = @ContactId OR CustomerPhone = @Clean;

                ";

                await conn.ExecuteAsync(updateCrmSql, new { ContactId = contactId, Clean = cleanPhone, MessageText = savedBody, AgentName = agentName ?? "Support Agent" });

            }

            catch (Exception crmEx)

            {

                _logger.LogWarning(crmEx, "Notice: CRMLeads ticket update on reply skipped or table not present.");

            }



            // Automatically set any open tickets in WhatsAppDb for this phone to InProgress

            const string updateTicketSql = @"

                UPDATE Tickets 

                SET Status = 'In Progress' 

                WHERE (PhoneNumber = @Phone OR PhoneNumber = @Clean) 

                  AND Status IN ('Open', 'Awaiting review', 'Waiting for an Operations agent');

            ";

            await conn.ExecuteAsync(updateTicketSql, new { Phone = recipientPhone, Clean = cleanPhone });



            return sent;

        }

        catch (Exception ex)

        {

            _logger.LogError(ex, "Error sending reply to {Phone}", recipientPhone);

            return false;

        }

    }



    private async Task<bool> SendViaServerApiAsync(string toPhone, string message)

    {

        var targetUrl = $"{_serverApiBaseUrl.TrimEnd('/')}/send-message";



        // Create handler ignoring self-signed/intranet cert warnings

        var handler = new HttpClientHandler

        {

            ServerCertificateCustomValidationCallback = (sender, cert, chain, sslPolicyErrors) => true

        };



        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(15) };



        var payload = new

        {

            to = toPhone,

            message = message

        };



        var json = JsonSerializer.Serialize(payload);

        using var content = new StringContent(json, Encoding.UTF8, "application/json");



        var response = await client.PostAsync(targetUrl, content);

        if (response.IsSuccessStatusCode)

        {

            return true;

        }



        var err = await response.Content.ReadAsStringAsync();

        _logger.LogWarning("Server API returned {StatusCode}: {Error}", response.StatusCode, err);

        return false;

    }



    public async Task<bool> ClaimInquiryAsync(int ticketId, string agentName)

    {

        try

        {

            using var conn = new SqlConnection(_connectionString);

            await conn.OpenAsync();



            const string sql = @"

                UPDATE CRMLeads.dbo.WhatsAppInquiryTickets 

                SET Status = 'InProgress',

                    AssignedAgentName = @AgentName,

                    ClaimedAt = GETUTCDATE()

                WHERE Id = @TicketId;



                UPDATE WhatsAppDb.dbo.Tickets 

                SET Status = 'InProgress'

                WHERE Id = @TicketId;

            ";



            await conn.ExecuteAsync(sql, new { TicketId = ticketId, AgentName = agentName });

            return true;

        }

        catch (Exception ex)

        {

            _logger.LogError(ex, "Error claiming ticket {TicketId}", ticketId);

            return false;

        }

    }



    public async Task<bool> ResolveInquiryAsync(int ticketId)

    {

        try

        {

            using var conn = new SqlConnection(_connectionString);

            await conn.OpenAsync();



            const string sql = @"

                UPDATE CRMLeads.dbo.WhatsAppInquiryTickets 

                SET Status = 'Resolved', ResolvedAt = GETUTCDATE() 

                WHERE Id = @TicketId;



                UPDATE WhatsAppDb.dbo.Tickets 

                SET Status = 'Resolved', ResolvedAt = GETUTCDATE() 

                WHERE Id = @TicketId;

            ";



            await conn.ExecuteAsync(sql, new { TicketId = ticketId });

            return true;

        }

        catch (Exception ex)

        {

            _logger.LogError(ex, "Error resolving ticket {TicketId}", ticketId);

            return false;

        }

    }



    public async Task<bool> UpdateTicketDepartmentAsync(int ticketId, string department)

    {

        try

        {

            using var conn = new SqlConnection(_connectionString);

            await conn.OpenAsync();



            const string sql = @"

                UPDATE CRMLeads.dbo.WhatsAppInquiryTickets 

                SET Department = @Department 

                WHERE Id = @TicketId;



                UPDATE WhatsAppDb.dbo.Tickets 

                SET Department = @Department 

                WHERE Id = @TicketId;

            ";



            await conn.ExecuteAsync(sql, new { TicketId = ticketId, Department = department });

            return true;

        }

        catch (Exception ex)

        {

            _logger.LogError(ex, "Error updating department for ticket {TicketId}", ticketId);

            return false;

        }

    }



    public async Task<List<AgentWorkloadDto>> GetDepartmentAgentsWithWorkloadAsync(string targetDepartment)

    {

        try

        {

            using var conn = new SqlConnection(_connectionString);

            await conn.OpenAsync();



            string cleanDept = targetDepartment switch

            {

                "Sales" or "OrderBooking" => "Sales",

                "Operations" or "OperationSupport" => "Operations",

                _ => "Helpdesk"

            };



            const string sql = @"

                SELECT 

                    u.Id AS UserId,

                    u.Username,

                    u.FullName,

                    u.Email,

                    u.Role,

                    u.Department,

                    u.LastLoginAt,

                    (

                        SELECT COUNT(*)

                        FROM CRMLeads.dbo.WhatsAppInquiryTickets t

                        WHERE t.Status IN ('OpenQueue', 'InProgress')

                          AND (t.AssignedAgentName = u.FullName OR t.AssignedAgentName = u.Username)

                    ) AS ActiveTicketCount

                FROM DashboardUsers u

                WHERE u.IsActive = 1

                  AND (

                    u.Department = @TargetDept 

                    OR u.Department = 'All' 

                    OR u.Role = 'Admin'

                    OR (@TargetDept = 'Sales' AND u.Department IN ('Sales', 'OrderBooking'))

                    OR (@TargetDept = 'Operations' AND u.Department IN ('Operations', 'OperationSupport'))

                    OR (@TargetDept = 'Helpdesk' AND u.Department IN ('Helpdesk', 'General', 'GeneralInquiry'))

                  )

                ORDER BY 

                    CASE WHEN u.Department = @TargetDept THEN 0 ELSE 1 END,

                    ActiveTicketCount ASC,

                    ISNULL(u.LastLoginAt, '1970-01-01') DESC;

            ";



            var list = (await conn.QueryAsync<AgentWorkloadDto>(sql, new { TargetDept = cleanDept })).ToList();

            if (list.Count > 0)

            {

                list[0].IsRecommended = true;

            }

            return list;

        }

        catch (Exception ex)

        {

            _logger.LogError(ex, "Error getting agent workloads for department {Dept}", targetDepartment);

            return new List<AgentWorkloadDto>();

        }

    }



    public async Task<SmartTransferResultDto> SmartTransferInquiryAsync(

        int ticketId,

        int contactId,

        string targetDepartment,

        string targetAgentName,

        int? targetAgentUserId,

        string? transferReason,

        string transferredBy)

    {

        try

        {

            using var conn = new SqlConnection(_connectionString);

            await conn.OpenAsync();



            string cleanDept = targetDepartment switch

            {

                "Sales" or "OrderBooking" => "Sales",

                "Operations" or "OperationSupport" => "Operations",

                _ => "Helpdesk"

            };



            // 1. Get contact details for ticket sync if ticket does not exist

            const string getContactSql = "SELECT PhoneNumber, ISNULL(Name, PhoneNumber) AS CustomerName FROM Contacts WHERE Id = @ContactId";

            var contactInfo = await conn.QueryFirstOrDefaultAsync<dynamic>(getContactSql, new { ContactId = contactId });

            string phone = (string)(contactInfo?.PhoneNumber ?? "");

            string customerName = (string)(contactInfo?.CustomerName ?? phone);



            // 2. Update or Insert CRMLeads.dbo.WhatsAppInquiryTickets

            const string syncCrmSql = @"

                IF EXISTS (SELECT 1 FROM CRMLeads.dbo.WhatsAppInquiryTickets WHERE Id = @TicketId AND @TicketId > 0)

                BEGIN

                    UPDATE CRMLeads.dbo.WhatsAppInquiryTickets

                    SET Department = @Department,

                        AssignedAgentName = @AgentName,

                        AssignedAgentId = @AgentId,

                        Status = 'InProgress',

                        ClaimedAt = GETUTCDATE()

                    WHERE Id = @TicketId;

                END

                ELSE IF EXISTS (SELECT 1 FROM CRMLeads.dbo.WhatsAppInquiryTickets WHERE WhatsAppContactId = @ContactId AND @ContactId > 0)

                BEGIN

                    UPDATE CRMLeads.dbo.WhatsAppInquiryTickets

                    SET Department = @Department,

                        AssignedAgentName = @AgentName,

                        AssignedAgentId = @AgentId,

                        Status = 'InProgress',

                        ClaimedAt = GETUTCDATE()

                    WHERE WhatsAppContactId = @ContactId;

                END

                ELSE

                BEGIN

                    INSERT INTO CRMLeads.dbo.WhatsAppInquiryTickets 

                        (WhatsAppContactId, CustomerPhone, CustomerName, Department, Status, AssignedAgentName, AssignedAgentId, ClaimedAt, CreatedAt)

                    VALUES 

                        (@ContactId, @Phone, @CustomerName, @Department, 'InProgress', @AgentName, @AgentId, GETUTCDATE(), GETUTCDATE());

                END

            ";



            await conn.ExecuteAsync(syncCrmSql, new {

                TicketId = ticketId,

                ContactId = contactId,

                Department = cleanDept,

                AgentName = targetAgentName,

                AgentId = targetAgentUserId,

                Phone = phone,

                CustomerName = customerName

            });



            // 3. Update WhatsAppDb.dbo.Tickets if applicable

            if (ticketId > 0)

            {

                const string updateDbSql = @"

                    UPDATE WhatsAppDb.dbo.Tickets

                    SET Department = @Department,

                        Status = 'InProgress'

                    WHERE Id = @TicketId;

                ";

                await conn.ExecuteAsync(updateDbSql, new { Department = cleanDept, TicketId = ticketId });

            }



            // 4. Record Internal WhatsApp System Audit Note in Messages table

            string reasonText = !string.IsNullOrWhiteSpace(transferReason) ? $" | Note: {transferReason.Trim()}" : "";

            string auditBody = $"🔄 Chat transferred to {cleanDept} (Assigned to {targetAgentName} by {transferredBy}){reasonText}";



            const string insertSystemMsgSql = @"

                INSERT INTO Messages (ContactId, WhatsAppMessageId, FromNumber, ToNumber, Body, MessageType, Direction, Status, ReceivedAt)

                VALUES (@ContactId, CONCAT('sys_tr_', NEWID()), 'SYSTEM', @Phone, @Body, 'system', 'incoming', 'received', GETUTCDATE());

            ";

            await conn.ExecuteAsync(insertSystemMsgSql, new {

                ContactId = contactId,

                Phone = phone,

                Body = auditBody

            });



            return new SmartTransferResultDto

            {

                Success = true,

                Message = $"Chat successfully shifted to {cleanDept} (Assigned to {targetAgentName}).",

                TargetDepartment = cleanDept,

                TargetAgentName = targetAgentName

            };

        }

        catch (Exception ex)

        {

            _logger.LogError(ex, "Error executing smart transfer for ticket {TicketId}", ticketId);

            return new SmartTransferResultDto

            {

                Success = false,

                Message = $"Transfer error: {ex.Message}"

            };

        }

    }

}



