using System;
using System.IO;
using MeedScraper;
using MeedScraper.Data;
using MeedScraper.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

var builder = WebApplication.CreateBuilder(args);

// Configure Logging: Console + Single Unified FileLogger (Logs/scraper.log)
builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Logging.AddProvider(new FileLoggerProvider("Logs"));

// Add services
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddSingleton<DatabaseInitializer>();
builder.Services.AddScoped<MeedRepository>();
builder.Services.AddScoped<MeedScraperEngine>();

// Register native in-code scheduler background service (runs Morning 08:00 and Night 22:00)
builder.Services.AddHostedService<MeedScraperScheduledService>();

var app = builder.Build();

// Ensure Database & Tables on Startup
using (var scope = app.Services.CreateScope())
{
    var dbInit = scope.ServiceProvider.GetRequiredService<DatabaseInitializer>();
    await dbInit.InitializeAsync();
}

// Enable Swagger UI
app.UseSwagger();
app.UseSwaggerUI();

app.UseRouting();
app.UseAuthorization();
app.MapControllers();

// If run with '--inspect <id>' command line argument, run DomInspector
if (args.Contains("--inspect"))
{
    var idx = Array.IndexOf(args, "--inspect");
    var id = (idx + 1 < args.Length && long.TryParse(args[idx + 1], out var parsedId)) ? parsedId : 365576;
    var config = app.Services.GetRequiredService<IConfiguration>();
    var loggerFactory = app.Services.GetRequiredService<ILoggerFactory>();
    var inspector = new DomInspector(config, loggerFactory);
    await inspector.InspectProjectAsync(id);
    return;
}

if (args.Contains("--test-project") || args.Contains("--test-single"))
{
    var idx = Array.IndexOf(args, "--test-project");
    if (idx == -1) idx = Array.IndexOf(args, "--test-single");
    var id = (idx + 1 < args.Length && long.TryParse(args[idx + 1], out var parsedId)) ? parsedId : 379865;
    using var scope = app.Services.CreateScope();
    var engine = scope.ServiceProvider.GetRequiredService<MeedScraperEngine>();
    await engine.TestScrapeSingleProjectAsync(id);
    return;
}

if (args.Contains("--verify-5"))
{
    await CrossCheckVerifier.RunAsync();
    return;
}

if (args.Contains("--check-counts") || args.Contains("--stats"))
{
    await PlatformCountChecker.RunAsync();
    return;
}

if (args.Contains("--portal-count") || args.Contains("--audit-live"))
{
    await LivePortalAuditor.RunAsync();
    return;
}

if (args.Contains("--filter-inspector"))
{
    await FilterInspector.RunAsync();
    return;
}

if (args.Contains("--inspect-pages") || args.Contains("--diagnostic"))
{
    await PaginationDiagnostic.RunAsync();
    return;
}

if (args.Contains("--inspect-filters"))
{
    var config = app.Services.GetRequiredService<IConfiguration>();
    var loggerFactory = app.Services.GetRequiredService<ILoggerFactory>();
    var inspector = new DomInspector(config, loggerFactory);
    await inspector.InspectFiltersAsync();
    return;
}

// Auto-Healing CLI Trigger: Resolves all pending / incomplete / failed projects in DB
if (args.Contains("--heal") || args.Contains("--retry-failed"))
{
    Console.WriteLine("================================================================================");
    Console.WriteLine(" 🏥 RUNNING DEDICATED AUTO-HEALING PASS FOR INCOMPLETE / FAILED PROJECTS");
    Console.WriteLine("================================================================================");
    using var scope = app.Services.CreateScope();
    var engine = scope.ServiceProvider.GetRequiredService<MeedScraperEngine>();
    var config = app.Services.GetRequiredService<IConfiguration>();
    var loggerFactory = app.Services.GetRequiredService<ILoggerFactory>();
    
    var clientLogger = loggerFactory.CreateLogger<ChromeAutomationClient>();
    await using var client = new ChromeAutomationClient(clientLogger);
    var headless = config.GetValue<bool>("MeedSettings:Headless", true);
    var execPath = config["MeedSettings:ChromeExecutablePath"];
    await client.StartAsync(headless, execPath);

    var mainTab = await client.GetOrCreateMainTabAsync();
    await engine.PerformLoginAsync(mainTab);

    var workers = args.Contains("--single-worker") ? 1 : 5;
    if (args.Contains("--workers"))
    {
        var idx = Array.IndexOf(args, "--workers");
        if (idx + 1 < args.Length && int.TryParse(args[idx + 1], out var parsedWorkers))
            workers = parsedWorkers;
    }

    var healed = await engine.RunHealingPassAsync(client, workers, 5);
    Console.WriteLine($"\n✅ Finished Healing Pass. Successfully healed: {healed} projects.");
    return;
}

// Print log CLI trigger: displays the tail of the single unified log file
if (args.Contains("--view-log") || args.Contains("--log"))
{
    var logPath = Path.Combine(AppContext.BaseDirectory, "Logs", "scraper.log");
    if (!File.Exists(logPath))
        logPath = Path.Combine("d:\\ERP\\Multi Soruce Lead\\MeedScraper\\Logs\\scraper.log");

    if (File.Exists(logPath))
    {
        Console.WriteLine($"--- TAIL OF {logPath} ---");
        var lines = File.ReadAllLines(logPath);
        var start = Math.Max(0, lines.Length - 50);
        for (int i = start; i < lines.Length; i++)
        {
            Console.WriteLine(lines[i]);
        }
    }
    else
    {
        Console.WriteLine("No log file found yet at " + logPath);
    }
    return;
}

// Dedicated Contact Enrichment CLI Trigger: specifically re-visits projects in DB that lack contacts
if (args.Contains("--enrich-missing") || args.Contains("--enrich-contacts"))
{
    var limit = 50;
    var idx = Array.IndexOf(args, "--enrich-missing");
    if (idx == -1) idx = Array.IndexOf(args, "--enrich-contacts");
    if (idx + 1 < args.Length && int.TryParse(args[idx + 1], out var parsedLimit))
    {
        limit = parsedLimit;
    }

    using var scope = app.Services.CreateScope();
    var engine = scope.ServiceProvider.GetRequiredService<MeedScraperEngine>();
    await engine.RunEnrichmentPassForMissingContactsAsync(limit);
    return;
}

// Dedicated Single Specific Date Run (e.g. --date 10/09/2026)
if (args.Contains("--date") || args.Contains("--single-date") || args.Contains("--target-date"))
{
    var idx = Array.IndexOf(args, "--date");
    if (idx == -1) idx = Array.IndexOf(args, "--single-date");
    if (idx == -1) idx = Array.IndexOf(args, "--target-date");

    DateTime targetDate = DateTime.Today;
    if (idx + 1 < args.Length && MeedScraperEngine.TryParseMeedDate(args[idx + 1], out var parsed))
    {
        targetDate = parsed;
    }
    else
    {
        Console.WriteLine("⚠️ Invalid or missing date format. Usage: --date dd/MM/yyyy (e.g. --date 10/09/2026)");
        return;
    }

    bool? forceRevisit = null;
    if (args.Contains("--revisit-missing-contacts") || args.Contains("--revisit-contacts") || args.Contains("--fetch-missing-contacts"))
    {
        forceRevisit = true;
    }
    else if (args.Contains("--skip-existing") || args.Contains("--skip-all"))
    {
        forceRevisit = false;
    }

    var config = app.Services.GetRequiredService<IConfiguration>();
    var configToggle = config.GetValue<bool>("MeedSettings:RevisitProjectsMissingContacts", false);
    var activeToggle = forceRevisit ?? configToggle;

    Console.WriteLine("================================================================================");
    Console.WriteLine(" 🎯 MEED SCRAPER - SINGLE WORKER (SINGLE SPECIFIC DATE MODE)");
    Console.WriteLine("  • Worker Count   : 1 Dedicated Worker (Sequential)");
    Console.WriteLine("  • Target Date    : " + targetDate.ToString("dd/MM/yyyy") + " (" + targetDate.DayOfWeek + ")");
    Console.WriteLine("  • Missing Contacts Re-visit : " + (activeToggle ? "🟢 ON (Deep Re-visit & Collect Missing Phone/Email)" : "🔴 OFF (Skip if project exists in DB)"));
    Console.WriteLine("  • CRM Auto-Sync  : Enabled (Pushes new data to CRMLeads 192.168.42.227)");
    Console.WriteLine("================================================================================");

    using var scope = app.Services.CreateScope();
    var engine = scope.ServiceProvider.GetRequiredService<MeedScraperEngine>();
    await engine.RunSingleDateScrapeAsync(targetDate, forceRevisit);
    return;
}

if (args.Contains("--today") || args.Contains("--today-only") || args.Contains("--manual") || args.Contains("--single-worker"))
{
    bool? forceRevisit = null;
    if (args.Contains("--revisit-missing-contacts") || args.Contains("--revisit-contacts") || args.Contains("--fetch-missing-contacts"))
    {
        forceRevisit = true;
    }
    else if (args.Contains("--skip-existing") || args.Contains("--skip-all"))
    {
        forceRevisit = false;
    }

    int? customDays = null;
    if (args.Contains("--days"))
    {
        var idx = Array.IndexOf(args, "--days");
        if (idx + 1 < args.Length && int.TryParse(args[idx + 1], out var parsedDays))
        {
            customDays = parsedDays;
        }
    }
    else if (args.Contains("--include-friday") || args.Contains("--friday"))
    {
        var daysSinceFriday = ((int)DateTime.Today.DayOfWeek - (int)DayOfWeek.Friday + 7) % 7;
        if (daysSinceFriday == 0) daysSinceFriday = 7;
        customDays = daysSinceFriday;
    }

    var config = app.Services.GetRequiredService<IConfiguration>();
    var configToggle = config.GetValue<bool>("MeedSettings:RevisitProjectsMissingContacts", false);
    var activeToggle = forceRevisit ?? configToggle;

    var effectiveDays = customDays ?? (DateTime.Today.DayOfWeek == DayOfWeek.Sunday ? 2 : (DateTime.Today.DayOfWeek == DayOfWeek.Monday ? 3 : 1));
    var cutoff = DateTime.Today.AddDays(-effectiveDays);

    Console.WriteLine("================================================================================");
    Console.WriteLine(" 🎯 MEED SCRAPER - SINGLE WORKER (MANUAL TARGET SCOPE MODE)");
    Console.WriteLine("  • Worker Count   : 1 Dedicated Worker (Sequential)");
    Console.WriteLine("  • Date Scope     : Today (" + DateTime.Today.ToString("dd/MM/yyyy") + ") back to " + cutoff.ToString("dd/MM/yyyy") + " (" + effectiveDays + " days back)");
    Console.WriteLine("  • Missing Contacts Re-visit : " + (activeToggle ? "🟢 ON (Deep Re-visit & Collect Missing Phone/Email)" : "🔴 OFF (Skip if project exists in DB)"));
    Console.WriteLine("  • CRM Auto-Sync  : Enabled (Pushes new data to CRMLeads 192.168.42.227)");
    Console.WriteLine("================================================================================");

    using var scope = app.Services.CreateScope();
    var engine = scope.ServiceProvider.GetRequiredService<MeedScraperEngine>();
    await engine.RunManualTodayOnlyScrapeAsync(forceRevisit, customDays);
    return;
}

// Manual Exhaustive Run (default: 5 workers)
if (args.Contains("--run") || args.Contains("--scrape-all") || args.Contains("--master") || args.Contains("--date-prioritized"))
{
    var workers = args.Contains("--single-worker") ? 1 : 5;
    if (args.Contains("--workers"))
    {
        var idx = Array.IndexOf(args, "--workers");
        if (idx + 1 < args.Length && int.TryParse(args[idx + 1], out var parsedWorkers))
        {
            workers = parsedWorkers;
        }
    }

    using var scope = app.Services.CreateScope();
    var engine = scope.ServiceProvider.GetRequiredService<MeedScraperEngine>();
    await engine.RunExhaustiveScrapeWithHealingAsync(workers, "CLI_ManualRun");
    return;
}

// If run with '--legacy-partition', run the old partition-based scraper
if (args.Contains("--legacy-partition"))
{
    var workers = args.Contains("--single-worker") ? 1 : 5;
    if (args.Contains("--workers"))
    {
        var idx = Array.IndexOf(args, "--workers");
        if (idx + 1 < args.Length && int.TryParse(args[idx + 1], out var parsedWorkers))
        {
            workers = parsedWorkers;
        }
    }

    using var scope = app.Services.CreateScope();
    var engine = scope.ServiceProvider.GetRequiredService<MeedScraperEngine>();
    await engine.RunCountryAndSectorMasterScrapeAsync(workers);
    return;
}

// Smart 6-Worker Engine: Hourly (today+yesterday) + Historical (resume) + Enrichment (patch contacts)
if (args.Contains("--smart"))
{
    var hourlyWorkers     = 2;
    var historicalWorkers = 2;
    var enrichmentWorkers = 2;
    var intervalMinutes   = 60;

    if (args.Contains("--hourly-workers"))
    {
        var idx = Array.IndexOf(args, "--hourly-workers");
        if (idx + 1 < args.Length && int.TryParse(args[idx + 1], out var v)) hourlyWorkers = v;
    }
    if (args.Contains("--historical-workers"))
    {
        var idx = Array.IndexOf(args, "--historical-workers");
        if (idx + 1 < args.Length && int.TryParse(args[idx + 1], out var v)) historicalWorkers = v;
    }
    if (args.Contains("--enrichment-workers"))
    {
        var idx = Array.IndexOf(args, "--enrichment-workers");
        if (idx + 1 < args.Length && int.TryParse(args[idx + 1], out var v)) enrichmentWorkers = v;
    }
    if (args.Contains("--interval"))
    {
        var idx = Array.IndexOf(args, "--interval");
        if (idx + 1 < args.Length && int.TryParse(args[idx + 1], out var v)) intervalMinutes = v;
    }

    Console.WriteLine("================================================================================");
    Console.WriteLine(" MEED SCRAPER - SMART 6-WORKER ENGINE");
    Console.WriteLine($"  Hourly Workers    : {hourlyWorkers}x  (every {intervalMinutes} min | today + yesterday)");
    Console.WriteLine($"  Historical Workers: {historicalWorkers}x  (continuous | pauses for hourly)");
    Console.WriteLine($"  Enrichment Workers: {enrichmentWorkers}x  (continuous | fills missing contacts)");
    Console.WriteLine(" Log: Logs/scraper.log  |  Press Ctrl+C to stop");
    Console.WriteLine("================================================================================");

    using var scope  = app.Services.CreateScope();
    var engine = scope.ServiceProvider.GetRequiredService<MeedScraperEngine>();
    await engine.RunSmartScheduledCycleAsync(
        hourlyWorkers:     hourlyWorkers,
        historicalWorkers: historicalWorkers,
        enrichmentWorkers: enrichmentWorkers,
        hourlyIntervalMin: intervalMinutes);
    return;
}

// 24/7 Scheduled Daemon CLI Trigger (legacy - now runs smart engine internally)
if (args.Contains("--schedule") || args.Contains("--daemon") || args.Contains("--timer"))
{
    Console.WriteLine("================================================================================");
    Console.WriteLine(" MEED SCRAPER - SMART 6-WORKER SCHEDULED DAEMON MODE");
    Console.WriteLine("  Hourly Workers    : 2x  (every 60 min | today + yesterday)");
    Console.WriteLine("  Historical Workers: 2x  (continuous | pauses for hourly)");
    Console.WriteLine("  Enrichment Workers: 2x  (continuous | fills missing contacts)");
    Console.WriteLine(" Log: d:\\ERP\\Multi Soruce Lead\\MeedScraper\\Logs\\scraper.log");
    Console.WriteLine("================================================================================");
    await app.RunAsync();
    return;
}


// Default web host execution
app.Run();
