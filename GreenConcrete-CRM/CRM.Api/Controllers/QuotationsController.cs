using CRM.Api.Services;
using CRM.Shared.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CRM.Api.Controllers;

[ApiController]
[Route("api/quotations")]
[Authorize]
public class QuotationsController : ControllerBase
{
    private readonly IQuotationService _quotes;
    public QuotationsController(IQuotationService quotes) => _quotes = quotes;

    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] string? search, [FromQuery] string? status, [FromQuery] int page = 1, [FromQuery] int pageSize = 25)
        => Ok(ApiResult<PagedResult<QuotationListDto>>.Ok(await _quotes.GetPagedAsync(search, status, page, pageSize)));

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
    {
        var q = await _quotes.GetByIdAsync(id);
        return q is null ? NotFound(ApiResult.Fail($"Quotation {id} not found.")) : Ok(ApiResult<QuotationDetailDto>.Ok(q));
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateQuotationRequest req)
    {
        var q = await _quotes.CreateAsync(req);
        return CreatedAtAction(nameof(GetById), new { id = q.Id }, ApiResult<QuotationDetailDto>.Ok(q));
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateQuotationRequest req)
    {
        var q = await _quotes.UpdateAsync(id, req);
        return q is null ? NotFound(ApiResult.Fail($"Quotation {id} not found.")) : Ok(ApiResult<QuotationDetailDto>.Ok(q));
    }

    [HttpDelete("{id:int}")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> Delete(int id)
    {
        var ok = await _quotes.DeleteAsync(id);
        return ok ? Ok(ApiResult.Ok("Quotation deleted.")) : NotFound(ApiResult.Fail($"Quotation {id} not found."));
    }
}
