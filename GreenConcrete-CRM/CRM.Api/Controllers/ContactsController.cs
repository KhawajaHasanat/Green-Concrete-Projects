using CRM.Api.Services;
using CRM.Shared.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CRM.Api.Controllers;

[ApiController]
[Route("api/contacts")]
[Authorize]
public class ContactsController : ControllerBase
{
    private readonly IContactService _contacts;

    public ContactsController(IContactService contacts) => _contacts = contacts;

    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] int? companyId, [FromQuery] string? search, [FromQuery] string? country,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 25)
        => Ok(ApiResult<PagedResult<ContactListDto>>.Ok(
            await _contacts.GetPagedAsync(companyId, search, country, page, pageSize)));

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
    {
        var c = await _contacts.GetDetailAsync(id);
        return c is null ? NotFound(ApiResult.Fail($"Contact {id} not found."))
                         : Ok(ApiResult<ContactDetailDto>.Ok(c));
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateContactRequest req)
    {
        var c = await _contacts.CreateAsync(req);
        return CreatedAtAction(nameof(GetById), new { id = c.Id }, ApiResult<CRM.Data.Entities.Contact>.Ok(c));
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateContactRequest req)
    {
        var c = await _contacts.UpdateAsync(id, req);
        return c is null ? NotFound(ApiResult.Fail($"Contact {id} not found."))
                         : Ok(ApiResult<CRM.Data.Entities.Contact>.Ok(c));
    }

    [HttpDelete("{id:int}")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> Delete(int id)
    {
        var ok = await _contacts.DeleteAsync(id);
        return ok ? Ok(ApiResult.Ok("Contact deleted.")) : NotFound(ApiResult.Fail($"Contact {id} not found."));
    }
}
