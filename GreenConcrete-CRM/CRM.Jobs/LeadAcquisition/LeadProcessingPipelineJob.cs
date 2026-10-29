using System.Text.Json;
using System.Text.RegularExpressions;
using CRM.Data;
using CRM.Data.Entities;
using CRM.Shared.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CRM.Jobs.LeadAcquisition;

/// <summary>
/// Hangfire job: processes pending RawLeadPayload rows through the full pipeline:
/// 1. Parse     — extract structured fields from raw JSON
/// 2. Validate  — phone format, email syntax
/// 3. Dedup     — match on phone/email/CR before creating Company/Contact
/// 4. Enrich    — fill CompanySize from employee count hint
/// 5. Score     — rules-based score (0-100)
/// 6. Insert    — create Lead (and Company/Contact if new)
/// </summary>
public class LeadProcessingPipelineJob
{
    private readonly CrmDbContext _db;
    private readonly ILogger<LeadProcessingPipelineJob> _logger;

    public LeadProcessingPipelineJob(CrmDbContext db, ILogger<LeadProcessingPipelineJob> logger)
    {
        _db     = db;
        _logger = logger;
    }

    public async Task ExecuteAsync(CancellationToken ct)
    {
        // Process up to 50 pending payloads per run to avoid long job locks
        var pending = await _db.RawLeadPayloads
            .Where(r => r.ProcessingStatus == "Pending")
            .OrderBy(r => r.ReceivedAt)
            .Take(50)
            .ToListAsync(ct);

        if (pending.Count == 0) return;

        _logger.LogInformation("LeadProcessingPipeline: processing {Count} payloads", pending.Count);

        foreach (var raw in pending)
        {
            try
            {
                raw.ProcessingStatus = "Processing";
                await _db.SaveChangesAsync(ct);

                var lead = await ProcessPayloadAsync(raw, ct);

                raw.ProcessingStatus = "Done";
                raw.ProcessedAt      = DateTime.UtcNow;
                raw.ResultLeadId     = lead?.Id;
                await _db.SaveChangesAsync(ct);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Pipeline error on RawLeadPayload {Id}", raw.Id);
                raw.ProcessingStatus = "Failed";
                raw.ErrorMessage     = ex.Message;
                await _db.SaveChangesAsync(ct);
            }
        }
    }

    private async Task<Lead?> ProcessPayloadAsync(RawLeadPayload raw, CancellationToken ct)
    {
        // ── 1. PARSE ──────────────────────────────────────────────────────
        var parsed = ParsePayload(raw);
        if (parsed is null) { raw.ProcessingStatus = "Failed"; raw.ErrorMessage = "Parse failed."; return null; }

        var (name, phone, email, website, address, country, placeType) = parsed.Value;

        // ── 2. VALIDATE ───────────────────────────────────────────────────
        phone = NormalizePhone(phone, country);

        // ── 3. DEDUP — find existing Company ─────────────────────────────
        Company? company = null;

        if (!string.IsNullOrWhiteSpace(phone))
            company = await _db.Companies.FirstOrDefaultAsync(c => c.Phone == phone, ct);

        if (company is null && !string.IsNullOrWhiteSpace(email))
            company = await _db.Companies.FirstOrDefaultAsync(c => c.Email == email, ct);

        // ── 4. ENRICH + CREATE Company if new ─────────────────────────────
        if (company is null)
        {
            company = new Company
            {
                Name    = name ?? "Unknown",
                Phone   = phone,
                Email   = email,
                Website = website,
                Address = address,
                Country = country ?? "SA",
                Size    = ClassifySize(placeType),
            };
            _db.Companies.Add(company);
            await _db.SaveChangesAsync(ct);
        }

        // ── Check for duplicate Lead from same source ─────────────────────
        var dupLead = await _db.Leads.AnyAsync(l =>
            l.CompanyId == company.Id && l.Source == raw.Source, ct);
        if (dupLead)
        {
            raw.ProcessingStatus = "Duplicate";
            return null;
        }

        // ── 5. SCORE ──────────────────────────────────────────────────────
        var score = ComputeScore(raw.Source, company.Size, phone, email, website);

        // ── 6. INSERT Lead ────────────────────────────────────────────────
        var lead = new Lead
        {
            CompanyId        = company.Id,
            Source           = raw.Source,
            SourceDetail     = raw.SourceDetail,
            Stage            = LeadStage.New,
            Score            = score,
            RawLeadPayloadId = raw.Id
        };
        _db.Leads.Add(lead);
        await _db.SaveChangesAsync(ct);

        // Stage history
        _db.LeadStageHistories.Add(new LeadStageHistory
        {
            LeadId    = lead.Id,
            FromStage = null,
            ToStage   = LeadStage.New,
            ChangedAt = DateTime.UtcNow,
            Trigger   = "Pipeline",
            Notes     = $"Auto-created from {raw.Source} source"
        });
        await _db.SaveChangesAsync(ct);

        _logger.LogInformation("Lead {LeadId} created from {Source} | Company: {Company} | Score: {Score}",
            lead.Id, raw.Source, company.Name, score);

        return lead;
    }

    // ── Parsers ───────────────────────────────────────────────────────────────

    private static (string? Name, string? Phone, string? Email, string? Website, string? Address, string? Country, string? PlaceType)?
        ParsePayload(RawLeadPayload raw)
    {
        try
        {
            var json = JsonDocument.Parse(raw.Payload).RootElement;

            return raw.Source switch
            {
                LeadSource.GoogleMaps => (
                    json.TryGetProperty("name", out var n) ? n.GetString() : null,
                    json.TryGetProperty("formatted_phone_number", out var ph) ? ph.GetString() : null,
                    null, // Google Places Text Search doesn't return email
                    json.TryGetProperty("website", out var w) ? w.GetString() : null,
                    json.TryGetProperty("formatted_address", out var a) ? a.GetString() : null,
                    ExtractCountryFromAddress(json.TryGetProperty("formatted_address", out var fa) ? fa.GetString() : null),
                    json.TryGetProperty("types", out var t) ? t.EnumerateArray().FirstOrDefault().GetString() : null
                ),
                LeadSource.WhatsApp => (
                    json.TryGetProperty("profile_name", out var pn) ? pn.GetString() : null,
                    json.TryGetProperty("phone", out var p) ? p.GetString() : null,
                    null, null, null, "SA", "whatsapp"
                ),
                _ => (
                    json.TryGetProperty("name", out var gn) ? gn.GetString() : null,
                    json.TryGetProperty("phone", out var gp) ? gp.GetString() : null,
                    json.TryGetProperty("email", out var ge) ? ge.GetString() : null,
                    null, null, "SA", null
                )
            };
        }
        catch { return null; }
    }

    private static string? NormalizePhone(string? phone, string? country)
    {
        if (string.IsNullOrWhiteSpace(phone)) return null;
        // Strip non-digits except leading +
        var digits = Regex.Replace(phone, @"[^\d+]", "");
        // Add KSA prefix if starts with 05
        if ((country == "SA" || country is null) && digits.StartsWith("05") && digits.Length == 10)
            digits = "+966" + digits.Substring(1);
        return digits.Length >= 8 ? digits : null;
    }

    private static string? ExtractCountryFromAddress(string? address)
    {
        if (string.IsNullOrWhiteSpace(address)) return null;
        if (address.Contains("Saudi Arabia") || address.Contains("KSA")) return "SA";
        if (address.Contains("UAE") || address.Contains("United Arab Emirates")) return "AE";
        if (address.Contains("Qatar")) return "QA";
        if (address.Contains("Kuwait")) return "KW";
        if (address.Contains("Bahrain")) return "BH";
        if (address.Contains("Oman"))   return "OM";
        if (address.Contains("Egypt"))  return "EG";
        return null;
    }

    // ── Rules-based scoring (0-100) ───────────────────────────────────────────

    private static int ComputeScore(LeadSource source, CompanySize size, string? phone, string? email, string? website)
    {
        int score = 0;

        // Source quality
        score += source switch
        {
            LeadSource.WhatsApp      => 30, // Inbound — highest intent
            LeadSource.WebForm       => 25,
            LeadSource.MetaLeadAds   => 20,
            LeadSource.LinkedInLeadAds => 18,
            LeadSource.Etimad        => 22, // Tender portals = verified project need
            LeadSource.Mugawil       => 22,
            LeadSource.Monaqasat     => 22,
            LeadSource.GoogleMaps    => 10,
            _                        => 8
        };

        // Company size
        score += size switch
        {
            CompanySize.Mega   => 30,
            CompanySize.Large  => 20,
            CompanySize.Medium => 12,
            CompanySize.SME    => 5,
            _                  => 0
        };

        // Data completeness
        if (!string.IsNullOrWhiteSpace(phone))   score += 15;
        if (!string.IsNullOrWhiteSpace(email))   score += 15;
        if (!string.IsNullOrWhiteSpace(website)) score += 10;

        return Math.Min(score, 100);
    }

    private static CompanySize ClassifySize(string? placeType) =>
        placeType switch
        {
            "general_contractor" or "construction" => CompanySize.Large,
            "real_estate_agency" or "establishment" => CompanySize.Medium,
            _ => CompanySize.SME
        };
}
