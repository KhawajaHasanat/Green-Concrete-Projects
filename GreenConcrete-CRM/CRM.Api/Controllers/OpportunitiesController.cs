using CRM.Api.Services;
using CRM.Shared.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CRM.Api.Controllers;

[ApiController]
[Route("api/opportunities")]
[Authorize]
public class OpportunitiesController : ControllerBase
{
    private readonly IOpportunityService _opps;
    public OpportunitiesController(IOpportunityService opps) => _opps = opps;

    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] string? search, [FromQuery] string? stage, [FromQuery] int page = 1, [FromQuery] int pageSize = 25)
        => Ok(ApiResult<PagedResult<OpportunityListDto>>.Ok(await _opps.GetPagedAsync(search, stage, page, pageSize)));

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
    {
        var o = await _opps.GetByIdAsync(id);
        return o is null ? NotFound(ApiResult.Fail($"Opportunity {id} not found.")) : Ok(ApiResult<OpportunityDetailDto>.Ok(o));
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateOpportunityRequest req)
    {
        var o = await _opps.CreateAsync(req);
        return CreatedAtAction(nameof(GetById), new { id = o.Id }, ApiResult<OpportunityDetailDto>.Ok(o));
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateOpportunityRequest req)
    {
        var o = await _opps.UpdateAsync(id, req);
        return o is null ? NotFound(ApiResult.Fail($"Opportunity {id} not found.")) : Ok(ApiResult<OpportunityDetailDto>.Ok(o));
    }

    [HttpDelete("{id:int}")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> Delete(int id)
    {
        var ok = await _opps.DeleteAsync(id);
        return ok ? Ok(ApiResult.Ok("Opportunity deleted.")) : NotFound(ApiResult.Fail($"Opportunity {id} not found."));
    }
}
