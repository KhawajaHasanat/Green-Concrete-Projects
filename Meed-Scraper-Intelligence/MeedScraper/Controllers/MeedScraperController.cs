using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using MeedScraper.Data;
using MeedScraper.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;

namespace MeedScraper.Controllers;

[ApiController]
[Route("api/[controller]")]
public class MeedScraperController : ControllerBase
{
    private readonly MeedScraperEngine _engine;
    private readonly MeedRepository _repository;
    private readonly IConfiguration _configuration;

    public MeedScraperController(
        MeedScraperEngine engine, 
        MeedRepository repository,
        IConfiguration configuration)
    {
        _engine = engine;
        _repository = repository;
        _configuration = configuration;
    }

    [HttpGet("health")]
    public IActionResult HealthCheck()
    {
        return Ok(new { status = "Healthy", timestamp = DateTime.UtcNow, service = "MeedRunner Scraper API" });
    }

    private static string GetLogFilePath()
    {
        var localLog = Path.Combine(AppContext.BaseDirectory, "Logs", "scraper.log");
        if (System.IO.File.Exists(localLog)) return localLog;
        var devLog = Path.Combine(@"d:\ERP\Multi Soruce Lead\MeedScraper\Logs", "scraper.log");
        if (System.IO.File.Exists(devLog)) return devLog;
        return localLog;
    }

    [HttpGet("schedule-status")]
    public async Task<IActionResult> GetScheduleStatus()
    {
        var morning = _configuration["ScheduleSettings:MorningTime"] ?? "08:00";
        var afternoon = _configuration["ScheduleSettings:AfternoonTime"] ?? "15:00";
        var night = _configuration["ScheduleSettings:NightTime"] ?? "22:00";
        var workers = _configuration.GetValue<int>("ScheduleSettings:DefaultWorkers", 5);
        var enabled = _configuration.GetValue<bool>("ScheduleSettings:Enabled", true);
        var dbStats = await _repository.GetDatabaseStatsAsync();

        return Ok(new
        {
            schedulerEnabled = enabled,
            activeWorkers = workers,
            morningSchedule = $"{morning} (08:00 AM)",
            afternoonSchedule = $"{afternoon} (03:00 PM)",
            nightSchedule = $"{night} (10:00 PM)",
            singleLogFilePath = GetLogFilePath(),
            database = new
            {
                totalProjectsInDb = dbStats.Total,
                doneProjects = dbStats.Done,
                failedProjects = dbStats.Failed,
                inProcess = dbStats.InProcess
            }
        });
    }

    [HttpGet("logs/latest")]
    public IActionResult GetLatestLogs([FromQuery] int lines = 100)
    {
        var logPath = GetLogFilePath();
        if (!System.IO.File.Exists(logPath))
        {
            return NotFound(new { message = "Log file not created yet.", path = logPath });
        }

        try
        {
            using var fs = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(fs);
            var allLines = reader.ReadToEnd().Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
            var recentLines = allLines.Where(l => !string.IsNullOrWhiteSpace(l)).TakeLast(lines).ToList();
            return Ok(new
            {
                logFile = logPath,
                returnedLines = recentLines.Count,
                content = recentLines
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { error = ex.Message });
        }
    }

    [HttpGet("runs")]
    public async Task<IActionResult> GetRecentRuns([FromQuery] int count = 10)
    {
        var runs = await _repository.GetRecentRunLogsAsync(count);
        return Ok(runs);
    }

    [HttpPost("trigger-today")]
    public IActionResult TriggerToday()
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await _engine.RunManualTodayOnlyScrapeAsync();
            }
            catch { }
        });

        return Accepted(new
        {
            message = "Single-Worker Today-Only scrape initiated in background.",
            targetDate = DateTime.Today.ToString("dd/MM/yyyy"),
            workerCount = 1,
            checkLogAt = "api/meedscraper/logs/latest",
            singleLogFile = GetLogFilePath()
        });
    }

    [HttpPost("trigger-date")]
    public IActionResult TriggerDate([FromQuery] string date, [FromQuery] bool? revisitMissingContacts = null)
    {
        if (string.IsNullOrWhiteSpace(date) || !MeedScraperEngine.TryParseMeedDate(date, out var targetDate))
        {
            return BadRequest(new { error = "Invalid date format. Expected dd/MM/yyyy or yyyy-MM-dd (e.g. 10/09/2026)" });
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await _engine.RunSingleDateScrapeAsync(targetDate, revisitMissingContacts);
            }
            catch { }
        });

        return Accepted(new
        {
            message = $"Single-Worker scrape for date {targetDate:dd/MM/yyyy} initiated in background.",
            targetDate = targetDate.ToString("dd/MM/yyyy"),
            workerCount = 1,
            checkLogAt = "api/meedscraper/logs/latest",
            singleLogFile = GetLogFilePath()
        });
    }

    [HttpPost("trigger-now")]
    public IActionResult TriggerNow([FromQuery] int workers = 5)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await _engine.RunExhaustiveScrapeWithHealingAsync(workers, "API_Triggered");
            }
            catch { }
        });

        return Accepted(new
        {
            message = $"Exhaustive scrape cycle triggered in background with {workers} workers.",
            checkLogAt = "api/meedscraper/logs/latest",
            singleLogFile = GetLogFilePath()
        });
    }

    [HttpPost("scrape-test-5")]
    public async Task<IActionResult> ScrapeFiveProjects([FromQuery] int count = 5, [FromQuery] int startPage = 1)
    {
        var scraped = await _engine.RunBatchScrapeAsync(count, startPage);
        var recent = await _repository.GetRecentScrapedProjectsAsync(count);
        return Ok(new
        {
            success = true,
            scrapedCount = scraped,
            projects = recent
        });
    }

    [HttpGet("recent-projects")]
    public async Task<IActionResult> GetRecentProjects([FromQuery] int count = 10)
    {
        var projects = await _repository.GetRecentScrapedProjectsAsync(count);
        return Ok(projects);
    }
}
