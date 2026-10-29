using CRM.Api.Services;
using CRM.Shared.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CRM.Api.Controllers;

[ApiController]
[Route("api/companies")]
[Authorize]
public class CompaniesController : ControllerBase
{
    private readonly ICompanyService _companies;

    public CompaniesController(ICompanyService companies) => _companies = companies;

    [HttpGet]
    public async Task<ActionResult<ApiResult<PagedResult<CompanyListDto>>>> GetAll(
        [FromQuery] string? search, [FromQuery] string? country,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 25)
        => Ok(ApiResult<PagedResult<CompanyListDto>>.Ok(
            await _companies.GetPagedAsync(search, country, page, pageSize)));

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
    {
        var c = await _companies.GetDetailAsync(id);
        return c is null ? NotFound(ApiResult.Fail($"Company {id} not found."))
                         : Ok(ApiResult<CompanyDetailDto>.Ok(c));
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateCompanyRequest req)
    {
        var c = await _companies.CreateAsync(req);
        return CreatedAtAction(nameof(GetById), new { id = c.Id }, ApiResult<CompanyDetailDto>.Ok(c));
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateCompanyRequest req)
    {
        var c = await _companies.UpdateAsync(id, req);
        return c is null ? NotFound(ApiResult.Fail($"Company {id} not found."))
                         : Ok(ApiResult<CompanyDetailDto>.Ok(c));
    }

    [HttpDelete("{id:int}")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> Delete(int id)
    {
        var deleted = await _companies.DeleteAsync(id);
        return deleted ? Ok(ApiResult.Ok("Company deleted."))
                       : NotFound(ApiResult.Fail($"Company {id} not found."));
    }
}
