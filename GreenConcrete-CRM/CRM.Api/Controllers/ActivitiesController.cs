using System.Security.Claims;
using CRM.Api.Services;
using CRM.Shared.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CRM.Api.Controllers;

[ApiController]
[Route("api/activities")]
[Authorize]
public class ActivitiesController : ControllerBase
{
    private readonly IActivityService _activities;
    public ActivitiesController(IActivityService activities) => _activities = activities;

    [HttpGet("my")]
    public async Task<IActionResult> GetMyActivities([FromQuery] int page = 1, [FromQuery] int pageSize = 25)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        return Ok(ApiResult<PagedResult<ActivityDto>>.Ok(await _activities.GetMyActivitiesAsync(userId, page, pageSize)));
    }

    [HttpGet("lead/{leadId:int}")]
    public async Task<IActionResult> GetForLead(int leadId, [FromQuery] int page = 1, [FromQuery] int pageSize = 25)
        => Ok(ApiResult<PagedResult<ActivityDto>>.Ok(await _activities.GetForLeadAsync(leadId, page, pageSize)));

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateActivityRequest req)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var a = await _activities.CreateAsync(req, userId);
        return Ok(ApiResult<ActivityDto>.Ok(a));
    }

    [HttpPost("{id:int}/complete")]
    public async Task<IActionResult> Complete(int id)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var a = await _activities.CompleteAsync(id, userId);
        return a is null ? NotFound(ApiResult.Fail($"Activity {id} not found.")) : Ok(ApiResult<ActivityDto>.Ok(a));
    }

    [HttpDelete("{id:int}")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> Delete(int id)
    {
        var ok = await _activities.DeleteAsync(id);
        return ok ? Ok(ApiResult.Ok("Activity deleted.")) : NotFound(ApiResult.Fail($"Activity {id} not found."));
    }
}
