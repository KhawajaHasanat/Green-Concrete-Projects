using System;
using CRM.Data;
using CRM.Jobs.LeadAcquisition;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

var builder = Host.CreateDefaultBuilder(args);

builder.ConfigureLogging(logging =>
{
    logging.ClearProviders();
    logging.AddConsole();
    logging.SetMinimumLevel(LogLevel.Information);
});

builder.ConfigureAppConfiguration((hostingContext, config) =>
{
    config.AddJsonFile(@"d:\ERP\Multi Soruce Lead\CRM.Web\appsettings.json", optional: false, reloadOnChange: false);
});

builder.ConfigureServices((hostContext, services) =>
{
    var liveCrm = hostContext.Configuration.GetConnectionString("CrmDb")
        ?? "Server=192.168.42.227;User ID=sa;password=GCC@PP$@786;Database=CRMLeads;Integrated Security=false;TrustServerCertificate=True;MultipleActiveResultSets=true";

    services.AddDbContext<CrmDbContext>(options =>
        options.UseSqlServer(liveCrm));
    
    services.AddTransient<MeedDataSyncJob>();
});

var host = builder.Build();

var logger = host.Services.GetRequiredService<ILogger<Program>>();
var configuration = host.Services.GetRequiredService<IConfiguration>();

logger.LogInformation("================================================================================");
logger.LogInformation("🚀 [MEED RUNNER] STARTING CRM DATA INGESTION (DUAL SYNC: LIVE + LOCAL)");
logger.LogInformation("================================================================================");

// 1. LIVE SERVER SYNC (192.168.42.227)
try
{
    var liveMeed = configuration.GetConnectionString("MeedRunnerDb") 
        ?? configuration.GetConnectionString("MeedRunnerDb_Server")
        ?? "Server=192.168.42.227;User ID=sa;password=GCC@PP$@786;Database=MeedRunner;Integrated Security=false;TrustServerCertificate=True;MultipleActiveResultSets=true";
    var liveCrm = configuration.GetConnectionString("CrmDb") 
        ?? configuration.GetConnectionString("CrmDb_Server")
        ?? "Server=192.168.42.227;User ID=sa;password=GCC@PP$@786;Database=CRMLeads;Integrated Security=false;TrustServerCertificate=True;MultipleActiveResultSets=true";

    logger.LogInformation("📡 [LIVE SYNC] Ingesting MEED data into Live Server Database (192.168.42.227)...");
    using var scope = host.Services.CreateScope();
    var job = scope.ServiceProvider.GetRequiredService<MeedDataSyncJob>();
    await job.ExecuteAsync(liveMeed, liveCrm);
    logger.LogInformation("✅ [LIVE SYNC] Ingestion completed successfully for Live Server.");
}
catch (Exception ex)
{
    logger.LogError(ex, "⚠️ [LIVE SYNC] Failed to sync Live Server: {Msg}", ex.Message);
}

// 2. LOCAL DATABASE SYNC (MSSQLLocalDB)
try
{
    var localMeed = configuration.GetConnectionString("MeedRunnerDb_Local") 
        ?? "Server=(localdb)\\MSSQLLocalDB;Database=MeedRunner;Trusted_Connection=True;TrustServerCertificate=True;";
    var localCrm = "Server=(localdb)\\MSSQLLocalDB;Database=CRMLeads;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=true";

    logger.LogInformation("💻 [LOCAL SYNC] Ingesting MEED data into Local Database (MSSQLLocalDB)...");
    using var scope = host.Services.CreateScope();
    var job = scope.ServiceProvider.GetRequiredService<MeedDataSyncJob>();
    await job.ExecuteAsync(localMeed, localCrm);
    logger.LogInformation("✅ [LOCAL SYNC] Ingestion completed successfully for Local Database (MSSQLLocalDB).");
}
catch (Exception ex)
{
    logger.LogError(ex, "⚠️ [LOCAL SYNC] Failed to sync Local Database: {Msg}", ex.Message);
}

// 3. LOCALHOST CRM SYNC (if localhost instance exists)
try
{
    var localhostCrm = "Server=localhost;Database=CRMLeads;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=true";
    var localMeed = configuration.GetConnectionString("MeedRunnerDb_Local") 
        ?? "Server=(localdb)\\MSSQLLocalDB;Database=MeedRunner;Trusted_Connection=True;TrustServerCertificate=True;";

    logger.LogInformation("💻 [LOCALHOST SYNC] Ingesting MEED data into Localhost CRMLeads...");
    using var scope = host.Services.CreateScope();
    var job = scope.ServiceProvider.GetRequiredService<MeedDataSyncJob>();
    await job.ExecuteAsync(localMeed, localhostCrm);
    logger.LogInformation("✅ [LOCALHOST SYNC] Ingestion completed successfully for Localhost CRMLeads.");
}
catch (Exception ex)
{
    logger.LogDebug("Localhost sync skipped: {Msg}", ex.Message);
}

logger.LogInformation("================================================================================");
logger.LogInformation("🏁 [MEED RUNNER] DUAL CRM INGESTION COMPLETED!");
logger.LogInformation("================================================================================");
