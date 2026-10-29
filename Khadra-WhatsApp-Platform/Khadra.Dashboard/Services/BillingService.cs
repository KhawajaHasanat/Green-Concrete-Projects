using Microsoft.Data.SqlClient;
using System.Net.Http.Headers;
using System.Text.Json;
using Dapper;

namespace Khadra.Dashboard.Services;

public class MetaBillingHealthDto
{
    // Meta Cloud API Info
    public string PhoneNumber { get; set; } = "+966 800 100 0162";
    public string VerifiedName { get; set; } = "Green Concrete Company CJSC";
    public string QualityRating { get; set; } = "GREEN";
    public string ConnectionStatus { get; set; } = "CONNECTED";
    public string AccountReviewStatus { get; set; } = "APPROVED";
    public string Currency { get; set; } = "SAR";
    public string MessagingTier { get; set; } = "Standard (1,000+ daily)";
    public bool IsPaymentHealthy { get; set; } = true;
    public string PaymentStatusMessage { get; set; } = "Credit line active and payment standing in good health.";
    public DateTime LastCheckedAt { get; set; } = DateTime.UtcNow;

    // Database Message Volume
    public int TotalMessagesAllTime { get; set; }
    public int InboundMessagesAllTime { get; set; }
    public int OutboundMessagesAllTime { get; set; }

    // Current Month Metrics
    public int MonthTotalMessages { get; set; }
    public int MonthInboundMessages { get; set; }
    public int MonthOutboundMessages { get; set; }
    public int ActiveConversationsThisMonth { get; set; }

    // Free Tier Tracking (1,000 monthly service conversations)
    public int FreeTierAllowance { get; set; } = 1000;
    public int FreeTierUsed { get; set; }
    public int FreeTierRemaining { get; set; } = 1000;
    public double FreeTierPercentage { get; set; }

    // Estimated Meta Cost for Current Month
    public decimal EstimatedSpendSar { get; set; } = 0.00m;
    public decimal EstimatedSpendUsd { get; set; } = 0.00m;
}

public class BillingService
{
    private readonly IConfiguration _config;
    private readonly IHttpClientFactory _httpFactory;
    private readonly ILogger<BillingService> _logger;
    private readonly string _connectionString;
    private readonly string _accessToken;
    private readonly string _phoneNumberId;
    private readonly string _wabaId;
    private readonly string _apiVersion;

    public BillingService(IConfiguration config, IHttpClientFactory httpFactory, ILogger<BillingService> logger)
    {
        _config = config;
        _httpFactory = httpFactory;
        _logger = logger;
        _connectionString = _config.GetConnectionString("DefaultConnection") ?? "";
        _accessToken = _config["WhatsApp:AccessToken"] ?? "";
        _phoneNumberId = _config["WhatsApp:PhoneNumberId"] ?? "1244362872095428";
        _wabaId = _config["WhatsApp:BusinessAccountId"] ?? "1580455403465264";
        _apiVersion = _config["WhatsApp:ApiVersion"] ?? "v21.0";
    }

    public async Task<MetaBillingHealthDto> GetBillingHealthAsync()
    {
        var dto = new MetaBillingHealthDto();

        // 1. Fetch live metrics from Database
        try
        {
            using var conn = new SqlConnection(_connectionString);
            await conn.OpenAsync();

            const string sql = @"
                SELECT 
                    COUNT(*) AS TotalMessages,
                    SUM(CASE WHEN Direction = 'incoming' THEN 1 ELSE 0 END) AS TotalInbound,
                    SUM(CASE WHEN Direction = 'outgoing' THEN 1 ELSE 0 END) AS TotalOutbound,
                    COUNT(DISTINCT ContactId) AS TotalActiveContacts,
                    SUM(CASE WHEN ReceivedAt >= DATEADD(month, DATEDIFF(month, 0, GETUTCDATE()), 0) THEN 1 ELSE 0 END) AS MonthTotal,
                    SUM(CASE WHEN Direction = 'incoming' AND ReceivedAt >= DATEADD(month, DATEDIFF(month, 0, GETUTCDATE()), 0) THEN 1 ELSE 0 END) AS MonthInbound,
                    SUM(CASE WHEN Direction = 'outgoing' AND ReceivedAt >= DATEADD(month, DATEDIFF(month, 0, GETUTCDATE()), 0) THEN 1 ELSE 0 END) AS MonthOutbound,
                    COUNT(DISTINCT CASE WHEN ReceivedAt >= DATEADD(month, DATEDIFF(month, 0, GETUTCDATE()), 0) THEN ContactId ELSE NULL END) AS MonthActiveContacts
                FROM Messages;
            ";

            var row = await conn.QueryFirstOrDefaultAsync(sql);
            if (row != null)
            {
                dto.TotalMessagesAllTime = (int)(row.TotalMessages ?? 0);
                dto.InboundMessagesAllTime = (int)(row.TotalInbound ?? 0);
                dto.OutboundMessagesAllTime = (int)(row.TotalOutbound ?? 0);

                dto.MonthTotalMessages = (int)(row.MonthTotal ?? 0);
                dto.MonthInboundMessages = (int)(row.MonthInbound ?? 0);
                dto.MonthOutboundMessages = (int)(row.MonthOutbound ?? 0);
                dto.ActiveConversationsThisMonth = (int)(row.MonthActiveContacts ?? 0);

                // Free tier calculation: 1,000 monthly service conversations
                dto.FreeTierAllowance = 1000;
                dto.FreeTierUsed = Math.Min(dto.ActiveConversationsThisMonth, dto.FreeTierAllowance);
                dto.FreeTierRemaining = Math.Max(0, dto.FreeTierAllowance - dto.ActiveConversationsThisMonth);
                dto.FreeTierPercentage = Math.Round((dto.FreeTierUsed / (double)dto.FreeTierAllowance) * 100.0, 1);

                // Meta cost calculation:
                // Service conversations within 1000 are FREE
                int excessService = Math.Max(0, dto.ActiveConversationsThisMonth - dto.FreeTierAllowance);
                decimal excessServiceCostSar = excessService * 0.040m; // 4 halalas

                // Total estimated cost
                dto.EstimatedSpendSar = excessServiceCostSar;
                dto.EstimatedSpendUsd = Math.Round(dto.EstimatedSpendSar / 3.75m, 2);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to calculate database billing metrics");
        }

        // 2. Fetch live status from Meta Cloud API
        try
        {
            var client = _httpFactory.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(6);

            // Check Phone Number
            var phoneUrl = $"https://graph.facebook.com/{_apiVersion}/{_phoneNumberId}?fields=display_phone_number,verified_name,code_verification_status,quality_rating,status,throughput";
            using var phoneReq = new HttpRequestMessage(HttpMethod.Get, phoneUrl);
            phoneReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _accessToken);
            var phoneResp = await client.SendAsync(phoneReq);

            if (phoneResp.IsSuccessStatusCode)
            {
                var phoneBody = await phoneResp.Content.ReadAsStringAsync();
                using var phoneDoc = JsonDocument.Parse(phoneBody);
                var root = phoneDoc.RootElement;

                if (root.TryGetProperty("display_phone_number", out var dpn)) dto.PhoneNumber = dpn.GetString() ?? dto.PhoneNumber;
                if (root.TryGetProperty("verified_name", out var vn)) dto.VerifiedName = vn.GetString() ?? dto.VerifiedName;
                if (root.TryGetProperty("quality_rating", out var qr)) dto.QualityRating = qr.GetString() ?? dto.QualityRating;
                if (root.TryGetProperty("status", out var st)) dto.ConnectionStatus = st.GetString() ?? dto.ConnectionStatus;
                if (root.TryGetProperty("throughput", out var tp) && tp.TryGetProperty("level", out var tpl))
                {
                    dto.MessagingTier = $"{tpl.GetString()} Throughput";
                }
            }
            else
            {
                var errStr = await phoneResp.Content.ReadAsStringAsync();
                _logger.LogWarning("Meta Phone Info returned status {StatusCode}: {Error}", phoneResp.StatusCode, errStr);
                
                if (errStr.Contains("190") || errStr.Contains("OAuthException"))
                {
                    dto.IsPaymentHealthy = false;
                    dto.PaymentStatusMessage = "⚠️ Meta Access Token has expired or is invalid. Please refresh the access token in appsettings.json.";
                }
                else if (errStr.Contains("131031") || errStr.Contains("payment") || errStr.Contains("billing") || errStr.Contains("credit"))
                {
                    dto.IsPaymentHealthy = false;
                    dto.PaymentStatusMessage = "🚨 Meta Account / Payment Issue: Meta reports an issue with your account payment method or credit line.";
                }
            }

            // Check WABA
            var wabaUrl = $"https://graph.facebook.com/{_apiVersion}/{_wabaId}?fields=name,currency,account_review_status";
            using var wabaReq = new HttpRequestMessage(HttpMethod.Get, wabaUrl);
            wabaReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _accessToken);
            var wabaResp = await client.SendAsync(wabaReq);

            if (wabaResp.IsSuccessStatusCode)
            {
                var wabaBody = await wabaResp.Content.ReadAsStringAsync();
                using var wabaDoc = JsonDocument.Parse(wabaBody);
                var root = wabaDoc.RootElement;

                if (root.TryGetProperty("account_review_status", out var ars)) dto.AccountReviewStatus = ars.GetString() ?? dto.AccountReviewStatus;
                if (root.TryGetProperty("currency", out var curr)) dto.Currency = curr.GetString() ?? dto.Currency;
            }
        }
        catch (Exception metaEx)
        {
            _logger.LogWarning(metaEx, "Could not reach Meta Graph API for billing info");
            dto.PaymentStatusMessage = $"Unable to reach Meta Cloud API ({metaEx.Message}). Check server internet connection.";
        }

        dto.LastCheckedAt = DateTime.UtcNow;
        return dto;
    }
}
