using CRM.Api.Services;
using CRM.Shared.DTOs;
using CRM.Shared.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CRM.Api.Controllers;

[ApiController]
[Route("api/projects")]
[Authorize]
public class ProjectsController : ControllerBase
{
    private readonly IProjectService _projects;
    public ProjectsController(IProjectService projects) => _projects = projects;

    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] string? search, [FromQuery] ProjectStage? stage, [FromQuery] string? country, [FromQuery] int page = 1, [FromQuery] int pageSize = 25)
        => Ok(ApiResult<PagedResult<ProjectListDto>>.Ok(await _projects.GetPagedAsync(search, stage, country, page, pageSize)));

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
    {
        var p = await _projects.GetByIdAsync(id);
        return p is null ? NotFound(ApiResult.Fail($"Project {id} not found.")) : Ok(ApiResult<ProjectDetailDto>.Ok(p));
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateProjectRequest req)
    {
        var p = await _projects.CreateAsync(req);
        return CreatedAtAction(nameof(GetById), new { id = p.Id }, ApiResult<ProjectDetailDto>.Ok(p));
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateProjectRequest req)
    {
        var p = await _projects.UpdateAsync(id, req);
        return p is null ? NotFound(ApiResult.Fail($"Project {id} not found.")) : Ok(ApiResult<ProjectDetailDto>.Ok(p));
    }

    [HttpDelete("{id:int}")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> Delete(int id)
    {
        var ok = await _projects.DeleteAsync(id);
        return ok ? Ok(ApiResult.Ok("Project deleted.")) : NotFound(ApiResult.Fail($"Project {id} not found."));
    }
}
