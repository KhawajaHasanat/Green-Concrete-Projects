using CRM.Jobs.LeadAcquisition;
using CRM.Jobs.Workflow;
using Microsoft.Extensions.DependencyInjection;

namespace CRM.Jobs;

public static class JobDependencyInjection
{
    /// <summary>Register all Hangfire job classes as transient services.</summary>
    public static IServiceCollection AddCrmJobs(this IServiceCollection services)
    {
        services.AddTransient<GooglePlacesLeadJob>();
        services.AddTransient<LeadProcessingPipelineJob>();
        services.AddTransient<LeadSlaEscalationJob>();
        services.AddTransient<LeadAutoAssignJob>();
        services.AddTransient<MeedDataSyncJob>();
        return services;
    }
}
