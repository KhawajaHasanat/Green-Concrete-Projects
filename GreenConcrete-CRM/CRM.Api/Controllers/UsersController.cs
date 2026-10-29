using CRM.Api.Services;
using CRM.Shared.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CRM.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class UsersController : ControllerBase
{
    private readonly IUserService _userService;

    public UsersController(IUserService userService)
    {
        _userService = userService;
    }

    [HttpGet]
    public async Task<ActionResult<ApiResult<List<UserListDto>>>> GetAll()
    {
        var users = await _userService.GetAllUsersAsync();
        return Ok(ApiResult<List<UserListDto>>.Ok(users));
    }

    [HttpGet("stats")]
    public async Task<ActionResult<ApiResult<UserStatsDto>>> GetStats()
    {
        var stats = await _userService.GetUserStatsAsync();
        return Ok(ApiResult<UserStatsDto>.Ok(stats));
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ApiResult<UserListDto>>> GetById(int id)
    {
        var user = await _userService.GetUserByIdAsync(id);
        if (user == null)
            return NotFound(ApiResult<UserListDto>.Fail($"User with ID {id} not found."));

        return Ok(ApiResult<UserListDto>.Ok(user));
    }

    [HttpPost]
    public async Task<ActionResult<ApiResult<UserListDto>>> Create([FromBody] CreateUserRequest req)
    {
        var (success, user, error) = await _userService.CreateUserAsync(req);
        if (!success || user == null)
            return BadRequest(ApiResult<UserListDto>.Fail(error));

        return Ok(ApiResult<UserListDto>.Ok(user, "User created successfully."));
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<ApiResult<UserListDto>>> Update(int id, [FromBody] UpdateUserRequest req)
    {
        var (success, user, error) = await _userService.UpdateUserAsync(id, req);
        if (!success || user == null)
            return BadRequest(ApiResult<UserListDto>.Fail(error));

        return Ok(ApiResult<UserListDto>.Ok(user, "User updated successfully."));
    }

    [HttpPost("{id:int}/toggle-status")]
    public async Task<ActionResult<ApiResult<bool>>> ToggleStatus(int id)
    {
        var (success, error) = await _userService.ToggleActiveStatusAsync(id);
        if (!success)
            return BadRequest(ApiResult<bool>.Fail(error));

        return Ok(ApiResult<bool>.Ok(true, "User status updated successfully."));
    }

    [HttpDelete("{id:int}")]
    public async Task<ActionResult<ApiResult<bool>>> Delete(int id)
    {
        var (success, error) = await _userService.DeleteUserAsync(id);
        if (!success)
            return BadRequest(ApiResult<bool>.Fail(error));

        return Ok(ApiResult<bool>.Ok(true, "User deleted successfully."));
    }

    [HttpPost("{id:int}/change-password")]
    public async Task<ActionResult<ApiResult<bool>>> ChangePassword(int id, [FromBody] ChangePasswordRequest req)
    {
        var (success, error) = await _userService.ChangePasswordAsync(id, req.NewPassword);
        if (!success)
            return BadRequest(ApiResult<bool>.Fail(error));

        return Ok(ApiResult<bool>.Ok(true, "Password changed successfully."));
    }
}
