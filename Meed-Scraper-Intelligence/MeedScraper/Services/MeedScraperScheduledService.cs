using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MeedScraper.Services;

public class MeedScraperScheduledService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<MeedScraperScheduledService> _logger;

    public MeedScraperScheduledService(
        IServiceScopeFactory scopeFactory,
        IConfiguration configuration,
        ILogger<MeedScraperScheduledService> logger)
    {
        _scopeFactory = scopeFactory;
        _configuration = configuration;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var enabled = _configuration.GetValue<bool>("ScheduleSettings:Enabled", true);
        if (!enabled)
        {
            _logger.LogInformation("[SCHEDULER] Automatic scheduling is disabled in appsettings.json.");
            return;
        }

        var hourlyWorkers     = _configuration.GetValue<int>("ScheduleSettings:HourlyWorkers",         2);
        var historicalWorkers = _configuration.GetValue<int>("ScheduleSettings:HistoricalWorkers",     2);
        var enrichmentWorkers = _configuration.GetValue<int>("ScheduleSettings:EnrichmentWorkers",     2);
        var intervalMinutes   = _configuration.GetValue<int>("ScheduleSettings:HourlyIntervalMinutes", 60);

        _logger.LogInformation("================================================================================");
        _logger.LogInformation("[SCHEDULER] MEED SCRAPER - SMART 6-WORKER ENGINE INITIALIZING");
        _logger.LogInformation("[SCHEDULER] Hourly Workers    : {H}x  (every {I} min | today + yesterday)", hourlyWorkers, intervalMinutes);
        _logger.LogInformation("[SCHEDULER] Historical Workers: {H}x  (continuous | PAUSES when hourly runs)", historicalWorkers);
        _logger.LogInformation("[SCHEDULER] Enrichment Workers: {H}x  (continuous | fills missing Phone/Email)", enrichmentWorkers);
        _logger.LogInformation("[SCHEDULER] Log file: Logs/scraper.log (single unified log)");
        _logger.LogInformation("================================================================================");

        using var scope = _scopeFactory.CreateScope();
        var engine = scope.ServiceProvider.GetRequiredService<MeedScraperEngine>();

        try
        {
            await engine.RunSmartScheduledCycleAsync(
                hourlyWorkers:     hourlyWorkers,
                historicalWorkers: historicalWorkers,
                enrichmentWorkers: enrichmentWorkers,
                hourlyIntervalMin: intervalMinutes,
                ct:                stoppingToken);
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("[SCHEDULER] Smart engine stopped (application shutting down).");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[SCHEDULER] Fatal error in smart engine: {Msg}", ex.Message);
        }

        _logger.LogInformation("[SCHEDULER] Scheduler service stopped.");
    }
}
