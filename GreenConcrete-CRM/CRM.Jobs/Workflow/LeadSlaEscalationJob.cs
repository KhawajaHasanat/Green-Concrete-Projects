using CRM.Data;
using CRM.Data.Entities;
using CRM.Shared.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CRM.Jobs.Workflow;

/// <summary>
/// Hangfire job (hourly): scans for leads with no activity in the last 48 hours
/// and escalates them — marks IsEscalated = true and logs a stage history entry.
/// Future: send notification to manager via email/WhatsApp.
/// </summary>
public class LeadSlaEscalationJob
{
    private readonly CrmDbContext _db;
    private readonly ILogger<LeadSlaEscalationJob> _logger;

    private static readonly LeadStage[] ActiveStages =
    [
        LeadStage.New, LeadStage.Qualifying, LeadStage.Assigned, LeadStage.Engaging
    ];

    public LeadSlaEscalationJob(CrmDbContext db, ILogger<LeadSlaEscalationJob> logger)
    {
        _db     = db;
        _logger = logger;
    }

    public async Task ExecuteAsync(CancellationToken ct)
    {
        var threshold = DateTime.UtcNow.AddHours(-48);

        var staleLeads = await _db.Leads
            .Where(l =>
                ActiveStages.Contains(l.Stage) &&
                !l.IsEscalated &&
                (l.LastActivityAt == null ? l.CreatedAt < threshold : l.LastActivityAt < threshold))
            .ToListAsync(ct);

        if (staleLeads.Count == 0)
        {
            _logger.LogDebug("LeadSlaEscalation: no stale leads found.");
            return;
        }

        _logger.LogWarning("LeadSlaEscalation: escalating {Count} stale leads", staleLeads.Count);

        foreach (var lead in staleLeads)
        {
            lead.IsEscalated = true;
            lead.UpdatedAt   = DateTime.UtcNow;

            _db.LeadStageHistories.Add(new LeadStageHistory
            {
                LeadId    = lead.Id,
                FromStage = lead.Stage,
                ToStage   = lead.Stage, // Stage doesn't change — just flagged
                ChangedAt = DateTime.UtcNow,
                Trigger   = "Hangfire",
                Notes     = "Auto-escalated: no activity for 48+ hours"
            });
        }

        await _db.SaveChangesAsync(ct);
        _logger.LogInformation("LeadSlaEscalation: {Count} leads escalated.", staleLeads.Count);
    }
}
