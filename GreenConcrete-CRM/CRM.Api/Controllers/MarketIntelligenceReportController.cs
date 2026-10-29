using CRM.Api.Services;
using CRM.Shared.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CRM.Api.Controllers;

[ApiController]
[Route("api/reports/market-intelligence")]
public class MarketIntelligenceReportController : ControllerBase
{
    private readonly IMarketIntelligenceReportService _reportService;
    private readonly ILogger<MarketIntelligenceReportController> _logger;

    public MarketIntelligenceReportController(
        IMarketIntelligenceReportService reportService,
        ILogger<MarketIntelligenceReportController> logger)
    {
        _reportService = reportService;
        _logger = logger;
    }

    [HttpGet("pdf")]
    [HttpGet("{year:int}/pdf")]
    [AllowAnonymous]
    public async Task<IActionResult> DownloadPdf([FromRoute] int? year = null)
    {
        try
        {
            var targetYear = year ?? DateTime.UtcNow.Year;
            _logger.LogInformation("Generating Market Intelligence PDF report for year {Year}", targetYear);

            var pdfBytes = await _reportService.GeneratePdfAsync(targetYear);
            var fileName = $"Market_Intelligence_Report_{targetYear}.pdf";

            return File(pdfBytes, "application/pdf", fileName);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to generate Market Intelligence PDF report");
            return StatusCode(500, ApiResult.Fail("Failed to generate PDF report: " + ex.Message));
        }
    }

    [HttpGet("data")]
    [HttpGet("{year:int}/data")]
    [AllowAnonymous]
    public async Task<IActionResult> GetData([FromRoute] int? year = null)
    {
        try
        {
            var data = await _reportService.GetReportDataAsync(year);
            return Ok(ApiResult<MarketIntelligenceReportDto>.Ok(data));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to retrieve Market Intelligence report data");
            return StatusCode(500, ApiResult.Fail("Failed to retrieve report data: " + ex.Message));
        }
    }
}
