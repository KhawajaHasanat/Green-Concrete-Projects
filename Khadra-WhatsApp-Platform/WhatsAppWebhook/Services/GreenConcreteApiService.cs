using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace WhatsAppWebhook.Services;

/// <summary>
/// Client for the Green Concrete backend APIs.
///
/// ┌─────────────────────────────────────────────────────────────────────┐
/// │  IMPORTANT: Fill in the real values in appsettings.json BEFORE     │
/// │  testing. The keys are:                                             │
/// │    GreenConcreteApi:ApiKey                                          │
/// │    GreenConcreteApi:VerifyCustomerUrl                               │
/// │    GreenConcreteApi:AllCustomerProjectsUrl                          │
/// └─────────────────────────────────────────────────────────────────────┘
///
/// Auth assumption: Authorization: Bearer {apiKey}
/// If the backend uses a different header (e.g. X-Api-Key), update
/// BuildAuthHeaders() below — no other code changes needed.
/// </summary>
public class GreenConcreteApiService : IGreenConcreteApiService
{
    private readonly HttpClient                  _http;
    private readonly IConfiguration             _config;
    private readonly ILogger<GreenConcreteApiService> _logger;

    public GreenConcreteApiService(
        HttpClient http,
        IConfiguration config,
        ILogger<GreenConcreteApiService> logger)
    {
        _http   = http;
        _config = config;
        _logger = logger;
    }

    // ─── Verify Customer ─────────────────────────────────────────────────────
    public async Task<VerifyResult> VerifyCustomerAsync(string username, string? password)
    {
        try
        {
            var baseUrl = _config["GreenConcreteApi:VerifyCustomerUrl"] ?? "";
            var apiKey  = _config["GreenConcreteApi:ApiKey"] ?? "";

            // Build GET URL with query params
            // Example: http://erp.greenconcrete.sa:9675/GCCCustAPI/api/Login/VerifyCustomer?usid=C00057&pwd=C00057@786
            var url = $"{baseUrl}?usid={Uri.EscapeDataString(username)}";
            
            if (password != null)
            {
                url += $"&pwd={Uri.EscapeDataString(password)}";
            }

            var request = new HttpRequestMessage(HttpMethod.Get, url);
            
            // Still adding auth header just in case they use it for API key validation
            if (!string.IsNullOrEmpty(apiKey))
            {
                AddAuthHeader(request, apiKey);
            }

            var response = await _http.SendAsync(request);
            var raw      = await response.Content.ReadAsStringAsync();

            _logger.LogInformation("VerifyCustomer response [{Status}]: {Body}", (int)response.StatusCode, raw);

            if (!response.IsSuccessStatusCode)
            {
                if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                    return VerifyResult.UsernameNotFound;

                return password == null ? VerifyResult.UsernameNotFound : VerifyResult.InvalidPassword;
            }

            // If the API returned a 200 OK, the credentials are valid.
            // The API returns the user object: {"usid":"C00057", "uName":...} on success.
            return VerifyResult.Valid;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "VerifyCustomerAsync threw an exception");
            return password == null ? VerifyResult.UsernameNotFound : VerifyResult.InvalidPassword;
        }
    }

    // ─── Get Customer Project ─────────────────────────────────────────────────
    public async Task<string?> GetCustomerProjectAsync(string username, string projectCode)
    {
        try
        {
            var baseUrl = _config["GreenConcreteApi:AllCustomerProjectsUrl"] ?? "";
            var apiKey  = _config["GreenConcreteApi:ApiKey"] ?? "";

            // The API expects custcode to fetch ALL projects for that customer
            var url = $"{baseUrl}?custcode={Uri.EscapeDataString(username)}";

            var request = new HttpRequestMessage(HttpMethod.Get, url);
            
            if (!string.IsNullOrEmpty(apiKey))
            {
                AddAuthHeader(request, apiKey);
            }

            var response = await _http.SendAsync(request);
            var raw      = await response.Content.ReadAsStringAsync();

            _logger.LogInformation("GetCustomerProject response [{Status}]: {Body}", (int)response.StatusCode, raw);

            if (!response.IsSuccessStatusCode)
                return null;

            // The response is a JSON array of projects
            using var doc = JsonDocument.Parse(raw);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
                return null;

            // Find the specific project by project_code
            JsonElement? targetProject = null;
            foreach (var proj in doc.RootElement.EnumerateArray())
            {
                if (proj.TryGetProperty("project_code", out var codeElement))
                {
                    // The API sometimes returns padded strings like "PC04460-18    "
                    var code = codeElement.GetString()?.Trim();
                    if (string.Equals(code, projectCode.Trim(), StringComparison.OrdinalIgnoreCase))
                    {
                        targetProject = proj;
                        break;
                    }
                }
            }

            if (targetProject == null)
            {
                return null; // Project code not found in the list
            }

            var p = targetProject.Value;
            var sb = new StringBuilder();
            sb.AppendLine("📋 *Project Details:*");

            if (p.TryGetProperty("project_code", out var pc))
                sb.AppendLine($"🆔 Project Code: {pc.GetString()?.Trim()}");

            if (p.TryGetProperty("project_desc", out var pd))
                sb.AppendLine($"📌 Name: {pd.GetString()?.Trim()}");
                
            if (p.TryGetProperty("project_location", out var pl))
                sb.AppendLine($"📍 Location: {pl.GetString()?.Trim()}");

            if (p.TryGetProperty("project_qty", out var pq))
                sb.AppendLine($"📊 Total Qty: {pq}");

            if (p.TryGetProperty("suppliedQty", out var sq))
                sb.AppendLine($"🚚 Supplied Qty: {sq}");

            if (p.TryGetProperty("balanceQty", out var bq))
                sb.AppendLine($"⚖️ Balance Qty: {bq}");

            return sb.ToString().Trim();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "GetCustomerProjectAsync threw an exception for Username={User}, ProjectCode={Code}", username, projectCode);
            return null;
        }
    }

    // ─── Helpers ──────────────────────────────────────────────────────────────

    /// <summary>
    /// Adds the X-Api-Key header.
    /// </summary>
    private static void AddAuthHeader(HttpRequestMessage request, string apiKey)
    {
        request.Headers.Add("X-Api-Key", apiKey);
    }

    private static bool? TryGetBool(JsonElement root, string key)
    {
        if (root.TryGetProperty(key, out var el) && el.ValueKind == JsonValueKind.True)
            return true;
        if (root.TryGetProperty(key, out el) && el.ValueKind == JsonValueKind.False)
            return false;
        return null;
    }

    private static string? TryGetString(JsonElement root, params string[] keys)
    {
        foreach (var key in keys)
        {
            if (root.TryGetProperty(key, out var el) && el.ValueKind == JsonValueKind.String)
                return el.GetString();
        }
        return null;
    }
}
