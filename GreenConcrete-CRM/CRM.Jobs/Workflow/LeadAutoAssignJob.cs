using CRM.Data;
using CRM.Data.Entities;
using CRM.Shared.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CRM.Jobs.Workflow;

/// <summary>
/// Hangfire job (every 15 min): assigns unassigned New/Qualifying leads to active Sales reps
/// using a round-robin strategy based on current assigned lead count (least-loaded first).
/// </summary>
public class LeadAutoAssignJob
{
    private readonly CrmDbContext _db;
    private readonly ILogger<LeadAutoAssignJob> _logger;

    public LeadAutoAssignJob(CrmDbContext db, ILogger<LeadAutoAssignJob> logger)
    {
        _db     = db;
        _logger = logger;
    }

    public async Task ExecuteAsync(CancellationToken ct)
    {
        var unassigned = await _db.Leads
            .Where(l => l.AssignedToId == null &&
                        (l.Stage == LeadStage.New || l.Stage == LeadStage.Qualifying))
            .OrderBy(l => l.CreatedAt)
            .Take(20)   // Process 20 per run to spread load
            .ToListAsync(ct);

        if (unassigned.Count == 0) return;

        // Active sales reps — ordered by current open lead count (least loaded first)
        var salesReps = await _db.AppUsers
            .Where(u => u.IsActive && (u.Role == UserRole.Sales || u.Role == UserRole.Manager))
            .Select(u => new
            {
                u.Id,
                OpenLeads = _db.Leads.Count(l => l.AssignedToId == u.Id && l.Stage != LeadStage.Won && l.Stage != LeadStage.Lost)
            })
            .OrderBy(u => u.OpenLeads)
            .ToListAsync(ct);

        if (salesReps.Count == 0)
        {
            _logger.LogWarning("LeadAutoAssign: no active sales reps to assign to.");
            return;
        }

        int repIndex = 0;
        foreach (var lead in unassigned)
        {
            var rep = salesReps[repIndex % salesReps.Count];
            repIndex++;

            lead.AssignedToId = rep.Id;
            lead.Stage        = LeadStage.Assigned;
            lead.UpdatedAt    = DateTime.UtcNow;

            _db.LeadStageHistories.Add(new LeadStageHistory
            {
                LeadId    = lead.Id,
                FromStage = lead.Stage,
                ToStage   = LeadStage.Assigned,
                ChangedAt = DateTime.UtcNow,
                Trigger   = "Hangfire",
                Notes     = $"Auto-assigned to user {rep.Id} (round-robin)"
            });
        }

        await _db.SaveChangesAsync(ct);
        _logger.LogInformation("LeadAutoAssign: assigned {Count} leads to {Reps} reps.",
            unassigned.Count, Math.Min(unassigned.Count, salesReps.Count));
    }
}
