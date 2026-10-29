using CRM.Api.Services;
using CRM.Shared.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CRM.Api.Controllers;

[ApiController]
[Route("api/contracts")]
[Authorize]
public class ContractsController : ControllerBase
{
    private readonly IContractService _contracts;
    public ContractsController(IContractService contracts) => _contracts = contracts;

    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] string? search, [FromQuery] string? status, [FromQuery] int page = 1, [FromQuery] int pageSize = 25)
        => Ok(ApiResult<PagedResult<ContractListDto>>.Ok(await _contracts.GetPagedAsync(search, status, page, pageSize)));

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
    {
        var c = await _contracts.GetByIdAsync(id);
        return c is null ? NotFound(ApiResult.Fail($"Contract {id} not found.")) : Ok(ApiResult<ContractDetailDto>.Ok(c));
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateContractRequest req)
    {
        var c = await _contracts.CreateAsync(req);
        return CreatedAtAction(nameof(GetById), new { id = c.Id }, ApiResult<ContractDetailDto>.Ok(c));
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateContractRequest req)
    {
        var c = await _contracts.UpdateAsync(id, req);
        return c is null ? NotFound(ApiResult.Fail($"Contract {id} not found.")) : Ok(ApiResult<ContractDetailDto>.Ok(c));
    }

    [HttpDelete("{id:int}")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> Delete(int id)
    {
        var ok = await _contracts.DeleteAsync(id);
        return ok ? Ok(ApiResult.Ok("Contract deleted.")) : NotFound(ApiResult.Fail($"Contract {id} not found."));
    }
}
