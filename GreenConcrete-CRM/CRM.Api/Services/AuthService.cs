using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using CRM.Data;
using CRM.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace CRM.Api.Services;

public interface IAuthService
{
    Task<(bool Success, string Token, List<string>? AllowedPages, string? FullName, string? Role, string? Email, string Error)> LoginAsync(string email, string password);
    Task<AppUser?> GetUserByEmailAsync(string email);
}

public class AuthService : IAuthService
{
    private readonly CrmDbContext _db;
    private readonly IConfiguration _config;

    public AuthService(CrmDbContext db, IConfiguration config)
    {
        _db     = db;
        _config = config;
    }

    public async Task<(bool Success, string Token, List<string>? AllowedPages, string? FullName, string? Role, string? Email, string Error)> LoginAsync(string email, string password)
    {
        var user = await _db.AppUsers
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Email == email && u.IsActive);

        if (user is null)
            return (false, string.Empty, null, null, null, null, "Invalid email or password.");

        if (!BCrypt.Net.BCrypt.Verify(password, user.PasswordHash))
            return (false, string.Empty, null, null, null, null, "Invalid email or password.");

        // Update last login
        await _db.AppUsers
            .Where(u => u.Id == user.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.LastLoginAt, DateTime.UtcNow));

        List<string>? allowedPages = null;
        if (!string.IsNullOrWhiteSpace(user.AllowedPages))
        {
            try
            {
                allowedPages = System.Text.Json.JsonSerializer.Deserialize<List<string>>(user.AllowedPages);
            }
            catch { }
        }

        var token = GenerateToken(user);
        return (true, token, allowedPages, user.FullName, user.Role.ToString(), user.Email, string.Empty);
    }

    public Task<AppUser?> GetUserByEmailAsync(string email) =>
        _db.AppUsers.AsNoTracking().FirstOrDefaultAsync(u => u.Email == email);

    private string GenerateToken(AppUser user)
    {
        var key     = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_config["Jwt:Key"]!));
        var creds   = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var expiry  = int.Parse(_config["Jwt:ExpiryMinutes"] ?? "480");

        var claims = new List<Claim>
        {
            new Claim(JwtRegisteredClaimNames.Sub,   user.Id.ToString()),
            new Claim(JwtRegisteredClaimNames.Email, user.Email),
            new Claim(JwtRegisteredClaimNames.Name,  user.FullName),
            new Claim(ClaimTypes.Role,               user.Role.ToString()),
            new Claim("userId",                      user.Id.ToString()),
            new Claim("role",                        user.Role.ToString())
        };

        if (!string.IsNullOrEmpty(user.AllowedPages))
        {
            claims.Add(new Claim("allowedPages", user.AllowedPages));
        }

        var token = new JwtSecurityToken(
            issuer:             _config["Jwt:Issuer"],
            audience:           _config["Jwt:Audience"],
            claims:             claims,
            expires:            DateTime.UtcNow.AddMinutes(expiry),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
