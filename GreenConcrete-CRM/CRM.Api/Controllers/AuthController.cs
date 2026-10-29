using CRM.Api.Services;
using CRM.Shared.DTOs;
using Microsoft.AspNetCore.Mvc;

namespace CRM.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly IAuthService _auth;
    private readonly ILogger<AuthController> _logger;

    public AuthController(IAuthService auth, ILogger<AuthController> logger)
    {
        _auth   = auth;
        _logger = logger;
    }

    /// <summary>Authenticate and receive a JWT token.</summary>
    [HttpPost("login")]
    [ProducesResponseType(typeof(ApiResult<LoginResponse>), 200)]
    [ProducesResponseType(typeof(ApiResult), 401)]
    public async Task<IActionResult> Login([FromBody] LoginRequest req)
    {
        if (!ModelState.IsValid)
            return BadRequest(ApiResult.Fail("Invalid request."));

        var (success, token, allowedPages, fullName, role, email, error) = await _auth.LoginAsync(req.Email, req.Password);

        if (!success)
        {
            _logger.LogWarning("Failed login attempt for {Email}", req.Email);
            return Unauthorized(ApiResult.Fail(error));
        }

        _logger.LogInformation("Successful login for {Email}", req.Email);
        return Ok(ApiResult<LoginResponse>.Ok(new LoginResponse(token, allowedPages, fullName, role, email)));
    }
}

public record LoginRequest(string Email, string Password);
public record LoginResponse(string Token, List<string>? AllowedPages = null, string? FullName = null, string? Role = null, string? Email = null);
