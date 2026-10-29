using System.Text.Json;
using CRM.Data;
using CRM.Data.Entities;
using CRM.Shared.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace CRM.Jobs.LeadAcquisition;

/// <summary>
/// Hangfire job: scrapes Google Places API for construction companies and tender-related businesses
/// in the configured GCC regions, writing each result to RawLeadPayload.
/// </summary>
public class GooglePlacesLeadJob
{
    private readonly CrmDbContext _db;
    private readonly IHttpClientFactory _httpFactory;
    private readonly IConfiguration _config;
    private readonly ILogger<GooglePlacesLeadJob> _logger;

    private const string PlacesApiBase = "https://maps.googleapis.com/maps/api/place";

    public GooglePlacesLeadJob(
        CrmDbContext db,
        IHttpClientFactory httpFactory,
        IConfiguration config,
        ILogger<GooglePlacesLeadJob> logger)
    {
        _db          = db;
        _httpFactory = httpFactory;
        _config      = config;
        _logger      = logger;
    }

    public async Task ExecuteAsync(CancellationToken ct)
    {
        var apiKey   = _config["GoogleMaps:ApiKey"];
        if (string.IsNullOrWhiteSpace(apiKey) || apiKey == "YOUR_GOOGLE_PLACES_API_KEY_HERE")
        {
            _logger.LogWarning("GooglePlacesLeadJob: API key not configured. Skipping.");
            return;
        }

        var keywords = _config.GetSection("GoogleMaps:SearchKeywords").Get<string[]>()
            ?? ["ready mix concrete", "concrete supplier"];
        var regions  = _config.GetSection("GoogleMaps:SearchRegions").Get<string[]>()
            ?? ["Riyadh,SA"];

        int total = 0, inserted = 0, skipped = 0;

        foreach (var region in regions)
        {
            var parts   = region.Split(',');
            var city    = parts[0];
            var country = parts.Length > 1 ? parts[1] : "SA";

            foreach (var keyword in keywords)
            {
                try
                {
                    var results = await SearchPlacesAsync(keyword, city, apiKey, ct);
                    total += results.Count;

                    foreach (var place in results)
                    {
                        var externalId = place.GetProperty("place_id").GetString() ?? "";

                        // Skip if already seen
                        var exists = await _db.RawLeadPayloads
                            .AnyAsync(r => r.ExternalId == externalId && r.Source == LeadSource.GoogleMaps, ct);
                        if (exists) { skipped++; continue; }

                        _db.RawLeadPayloads.Add(new RawLeadPayload
                        {
                            Source        = LeadSource.GoogleMaps,
                            SourceDetail  = $"{keyword} | {city}",
                            Payload       = place.GetRawText(),
                            ReceivedAt    = DateTime.UtcNow,
                            ProcessingStatus = "Pending",
                            ExternalId    = externalId
                        });
                        inserted++;
                    }

                    await _db.SaveChangesAsync(ct);
                    _logger.LogInformation("GooglePlaces [{Keyword}@{City}]: {Found} found, {Ins} inserted, {Skip} skipped",
                        keyword, city, results.Count, inserted, skipped);

                    // Respect Places API rate limits
                    await Task.Delay(200, ct);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "GooglePlaces error for [{Keyword}@{City}]", keyword, city);
                }
            }
        }

        _logger.LogInformation("GooglePlacesLeadJob done. Total: {T}, Inserted: {I}, Skipped: {S}", total, inserted, skipped);
    }

    private async Task<List<JsonElement>> SearchPlacesAsync(string keyword, string city, string apiKey, CancellationToken ct)
    {
        var results  = new List<JsonElement>();
        string? pageToken = null;

        // Google Places allows up to 3 pages of 20 results each
        for (int page = 0; page < 3; page++)
        {
            var url = pageToken is null
                ? $"{PlacesApiBase}/textsearch/json?query={Uri.EscapeDataString(keyword + " " + city)}&key={apiKey}&fields=place_id,name,formatted_address,formatted_phone_number,website,types"
                : $"{PlacesApiBase}/textsearch/json?pagetoken={pageToken}&key={apiKey}";

            var http = _httpFactory.CreateClient("GoogleMaps");
            var resp = await http.GetAsync(url, ct);
            if (!resp.IsSuccessStatusCode) break;

            var json = await JsonSerializer.DeserializeAsync<JsonElement>(
                await resp.Content.ReadAsStreamAsync(ct), cancellationToken: ct);

            if (json.TryGetProperty("results", out var items))
                foreach (var item in items.EnumerateArray())
                    results.Add(item);

            pageToken = json.TryGetProperty("next_page_token", out var npt) ? npt.GetString() : null;
            if (pageToken is null) break;

            // Next page token needs ~2s before it becomes valid
            await Task.Delay(2200, ct);
        }

        return results;
    }
}
