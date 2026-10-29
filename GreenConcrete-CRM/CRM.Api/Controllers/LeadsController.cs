using CRM.Api.Services;
using CRM.Data;
using CRM.Data.Entities;
using CRM.Shared.DTOs;
using CRM.Shared.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CRM.Api.Controllers;

[ApiController]
[Route("api/leads")]
[Authorize]
public class LeadsController : ControllerBase
{
    private readonly ILeadService _leads;
    private readonly ILogger<LeadsController> _logger;

    public LeadsController(ILeadService leads, ILogger<LeadsController> logger)
    {
        _leads  = leads;
        _logger = logger;
    }

    /// <summary>List leads with filtering and paging.</summary>
    [HttpGet]
    public async Task<ActionResult<ApiResult<PagedResult<LeadListDto>>>> GetAll(
        [FromQuery] LeadStage? stage,
        [FromQuery] LeadSource? source,
        [FromQuery] int? assignedToId,
        [FromQuery] string? country,
        [FromQuery] string? search,
        [FromQuery] DateTime? date,
        [FromQuery] DateTime? dateFrom,
        [FromQuery] DateTime? dateTo,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25)
    {
        var result = await _leads.GetPagedAsync(stage, source, assignedToId, country, search, date, dateFrom, dateTo, page, pageSize);
        return Ok(ApiResult<PagedResult<LeadListDto>>.Ok(result));
    }

    /// <summary>Get project counts per MEED update date with country breakdown.</summary>
    [HttpGet("calendar-counts")]
    public async Task<ActionResult<ApiResult<List<LeadCalendarDayDto>>>> GetCalendarCounts(
        [FromQuery] string? country,
        [FromQuery] int? year,
        [FromQuery] int? month)
    {
        var result = await _leads.GetCalendarCountsAsync(country, year, month);
        return Ok(ApiResult<List<LeadCalendarDayDto>>.Ok(result));
    }

    /// <summary>Get 12-month lead trends broken down by country.</summary>
    [HttpGet("trend")]
    public async Task<ActionResult<ApiResult<LeadTrendDataDto>>> GetLeadTrend()
    {
        var result = await _leads.GetLeadTrendAsync();
        return Ok(ApiResult<LeadTrendDataDto>.Ok(result));
    }

    /// <summary>Get live scraper data from MeedRunner database by country and date.</summary>
    [HttpGet("scraper-activity")]
    public async Task<ActionResult<ApiResult<ScraperActivitySummaryDto>>> GetScraperActivity([FromQuery] DateTime? date)
    {
        var result = await _leads.GetScraperActivityAsync(date);
        return Ok(ApiResult<ScraperActivitySummaryDto>.Ok(result));
    }

    /// <summary>Get a single lead with full detail.</summary>
    [HttpGet("{id:int}")]
    public async Task<ActionResult<ApiResult<LeadDetailDto>>> GetById(int id)
    {
        try
        {
            var lead = await _leads.GetDetailAsync(id);
            if (lead is null)
                return NotFound(ApiResult.Fail($"Lead {id} not found."));
            return Ok(ApiResult<LeadDetailDto>.Ok(lead));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting lead detail for id {Id}", id);
            return StatusCode(500, ApiResult.Fail(ex.ToString()));
        }
    }

    /// <summary>Create a manual lead entry.</summary>
    [HttpPost]
    public async Task<ActionResult<ApiResult<LeadDetailDto>>> Create([FromBody] CreateLeadRequest req)
    {
        var userId = GetCurrentUserId();
        var lead   = await _leads.CreateAsync(req, userId);
        return CreatedAtAction(nameof(GetById), new { id = lead.Id }, ApiResult<LeadDetailDto>.Ok(lead));
    }

    /// <summary>Update lead fields.</summary>
    [HttpPut("{id:int}")]
    public async Task<ActionResult<ApiResult<LeadDetailDto>>> Update(int id, [FromBody] UpdateLeadRequest req)
    {
        var lead = await _leads.UpdateAsync(id, req);
        if (lead is null)
            return NotFound(ApiResult.Fail($"Lead {id} not found."));
        return Ok(ApiResult<LeadDetailDto>.Ok(lead));
    }

    /// <summary>Transition a lead to a new stage (creates audit entry).</summary>
    [HttpPost("{id:int}/transition")]
    public async Task<ActionResult<ApiResult<LeadDetailDto>>> Transition(
        int id, [FromBody] TransitionRequest req)
    {
        var userId = GetCurrentUserId();
        var (success, lead, error) = await _leads.TransitionAsync(id, req.ToStage, userId, req.Notes);
        if (!success)
            return BadRequest(ApiResult.Fail(error!));
        return Ok(ApiResult<LeadDetailDto>.Ok(lead!));
    }

    /// <summary>Assign a lead to a sales rep.</summary>
    [HttpPost("{id:int}/assign")]
    [Authorize(Policy = "ManagerPlus")]
    public async Task<ActionResult<ApiResult<LeadDetailDto>>> Assign(
        int id, [FromBody] AssignRequest req)
    {
        var userId = GetCurrentUserId();
        var (success, lead, error) = await _leads.AssignAsync(id, req.AssignedToId, userId);
        if (!success)
            return BadRequest(ApiResult.Fail(error!));
        return Ok(ApiResult<LeadDetailDto>.Ok(lead!));
    }

    /// <summary>Delete a lead (Admin only).</summary>
    [HttpDelete("{id:int}")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<ActionResult<ApiResult>> Delete(int id)
    {
        var deleted = await _leads.DeleteAsync(id);
        if (!deleted)
            return NotFound(ApiResult.Fail($"Lead {id} not found."));
        return Ok(ApiResult.Ok("Lead deleted."));
    }

    private int GetCurrentUserId()
    {
        var claim = User.FindFirst("userId")?.Value ?? "0";
        return int.TryParse(claim, out var id) ? id : 0;
    }
}

public record TransitionRequest(LeadStage ToStage, string? Notes);
public record AssignRequest(int AssignedToId);
