using Hangfire;
using CRM.Jobs.LeadAcquisition;
using CRM.Jobs.Workflow;

namespace CRM.Jobs;

/// <summary>
/// Central registry for all Hangfire recurring jobs.
/// Called once at startup from Program.cs.
/// </summary>
public static class JobScheduler
{
    public static void RegisterRecurringJobs()
    {
        // ── Phase 2: Lead Acquisition ──────────────────────────────────────

        // Google Maps / Places scrape — every 6 hours
        RecurringJob.AddOrUpdate<GooglePlacesLeadJob>(
            "google-places-lead-scrape",
            j => j.ExecuteAsync(CancellationToken.None),
            "0 */6 * * *");

        // Raw payload processing pipeline — every 5 minutes
        RecurringJob.AddOrUpdate<LeadProcessingPipelineJob>(
            "lead-processing-pipeline",
            j => j.ExecuteAsync(CancellationToken.None),
            "*/5 * * * *");

        // MEED Projects Data Sync — every 10 minutes
        RecurringJob.AddOrUpdate<MeedDataSyncJob>(
            "meed-data-sync",
            j => j.ExecuteAsync(),
            "*/10 * * * *");

        // ── Phase 3: Workflow Engine ───────────────────────────────────────

        // SLA escalation — hourly
        RecurringJob.AddOrUpdate<LeadSlaEscalationJob>(
            "lead-sla-escalation",
            j => j.ExecuteAsync(CancellationToken.None),
            "0 * * * *");

        // Round-robin auto-assignment for unassigned leads — every 15 minutes
        RecurringJob.AddOrUpdate<LeadAutoAssignJob>(
            "lead-auto-assign",
            j => j.ExecuteAsync(CancellationToken.None),
            "*/15 * * * *");
    }
}
