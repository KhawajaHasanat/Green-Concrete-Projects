using System.Text.Json;
using CRM.Data;
using CRM.Data.Entities;
using CRM.Shared.DTOs;
using CRM.Shared.Enums;
using Microsoft.EntityFrameworkCore;

namespace CRM.Api.Services;

public interface IUserService
{
    Task<List<UserListDto>> GetAllUsersAsync();
    Task<UserStatsDto> GetUserStatsAsync();
    Task<UserListDto?> GetUserByIdAsync(int id);
    Task<(bool Success, UserListDto? User, string Error)> CreateUserAsync(CreateUserRequest req);
    Task<(bool Success, UserListDto? User, string Error)> UpdateUserAsync(int id, UpdateUserRequest req);
    Task<(bool Success, string Error)> ToggleActiveStatusAsync(int id);
    Task<(bool Success, string Error)> DeleteUserAsync(int id);
    Task<(bool Success, string Error)> ChangePasswordAsync(int id, string newPassword);
}

public class UserService : IUserService
{
    private readonly CrmDbContext _db;

    public UserService(CrmDbContext db)
    {
        _db = db;
    }

    public async Task<List<UserListDto>> GetAllUsersAsync()
    {
        var users = await _db.AppUsers
            .AsNoTracking()
            .OrderByDescending(u => u.Id)
            .ToListAsync();

        return users.Select(MapToDto).ToList();
    }

    public async Task<UserStatsDto> GetUserStatsAsync()
    {
        var users = await _db.AppUsers.AsNoTracking().ToListAsync();

        return new UserStatsDto(
            TotalUsers: users.Count,
            ActiveUsers: users.Count(u => u.IsActive),
            InactiveUsers: users.Count(u => !u.IsActive),
            AdminCount: users.Count(u => u.Role == UserRole.Admin),
            SalesCount: users.Count(u => u.Role == UserRole.Sales)
        );
    }

    public async Task<UserListDto?> GetUserByIdAsync(int id)
    {
        var user = await _db.AppUsers.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id);
        return user != null ? MapToDto(user) : null;
    }

    public async Task<(bool Success, UserListDto? User, string Error)> CreateUserAsync(CreateUserRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Email))
            return (false, null, "Email address is required.");

        if (string.IsNullOrWhiteSpace(req.Password))
            return (false, null, "Password is required for new users.");

        var emailClean = req.Email.Trim().ToLowerInvariant();
        var exists = await _db.AppUsers.AnyAsync(u => u.Email.ToLower() == emailClean);
        if (exists)
            return (false, null, $"User with email '{req.Email}' already exists.");

        var passwordHash = BCrypt.Net.BCrypt.HashPassword(req.Password.Trim());
        var allowedPagesJson = req.AllowedPages != null && req.AllowedPages.Any()
            ? JsonSerializer.Serialize(req.AllowedPages)
            : null;

        var user = new AppUser
        {
            Email = emailClean,
            PasswordHash = passwordHash,
            FirstName = req.FirstName?.Trim() ?? string.Empty,
            LastName = req.LastName?.Trim() ?? string.Empty,
            Role = req.Role,
            IsActive = req.IsActive,
            AllowedPages = allowedPagesJson,
            CreatedAt = DateTime.UtcNow
        };

        _db.AppUsers.Add(user);
        await _db.SaveChangesAsync();

        return (true, MapToDto(user), string.Empty);
    }

    public async Task<(bool Success, UserListDto? User, string Error)> UpdateUserAsync(int id, UpdateUserRequest req)
    {
        var user = await _db.AppUsers.FirstOrDefaultAsync(u => u.Id == id);
        if (user == null)
            return (false, null, $"User with ID {id} not found.");

        var emailClean = req.Email.Trim().ToLowerInvariant();
        var emailTaken = await _db.AppUsers.AnyAsync(u => u.Email.ToLower() == emailClean && u.Id != id);
        if (emailTaken)
            return (false, null, $"Email '{req.Email}' is already in use by another user.");

        user.Email = emailClean;
        user.FirstName = req.FirstName?.Trim() ?? string.Empty;
        user.LastName = req.LastName?.Trim() ?? string.Empty;
        user.Role = req.Role;
        user.IsActive = req.IsActive;

        if (req.AllowedPages != null)
        {
            user.AllowedPages = req.AllowedPages.Any()
                ? JsonSerializer.Serialize(req.AllowedPages)
                : null;
        }

        if (!string.IsNullOrWhiteSpace(req.Password))
        {
            user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(req.Password.Trim());
        }

        await _db.SaveChangesAsync();

        return (true, MapToDto(user), string.Empty);
    }

    public async Task<(bool Success, string Error)> ToggleActiveStatusAsync(int id)
    {
        var user = await _db.AppUsers.FirstOrDefaultAsync(u => u.Id == id);
        if (user == null)
            return (false, $"User with ID {id} not found.");

        if (user.Role == UserRole.Admin && user.IsActive)
        {
            var adminCount = await _db.AppUsers.CountAsync(u => u.Role == UserRole.Admin && u.IsActive);
            if (adminCount <= 1)
                return (false, "Cannot deactivate the only active Administrator account.");
        }

        user.IsActive = !user.IsActive;
        await _db.SaveChangesAsync();

        return (true, string.Empty);
    }

    public async Task<(bool Success, string Error)> DeleteUserAsync(int id)
    {
        var user = await _db.AppUsers.FirstOrDefaultAsync(u => u.Id == id);
        if (user == null)
            return (false, $"User with ID {id} not found.");

        if (user.Role == UserRole.Admin)
        {
            var adminCount = await _db.AppUsers.CountAsync(u => u.Role == UserRole.Admin);
            if (adminCount <= 1)
                return (false, "Cannot delete the only Administrator account.");
        }

        _db.AppUsers.Remove(user);
        await _db.SaveChangesAsync();

        return (true, string.Empty);
    }

    public async Task<(bool Success, string Error)> ChangePasswordAsync(int id, string newPassword)
    {
        if (string.IsNullOrWhiteSpace(newPassword))
            return (false, "Password cannot be empty.");

        var user = await _db.AppUsers.FirstOrDefaultAsync(u => u.Id == id);
        if (user == null)
            return (false, $"User with ID {id} not found.");

        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(newPassword.Trim());
        await _db.SaveChangesAsync();

        return (true, string.Empty);
    }

    private static UserListDto MapToDto(AppUser u)
    {
        List<string> pages = [];
        if (!string.IsNullOrWhiteSpace(u.AllowedPages))
        {
            try
            {
                pages = JsonSerializer.Deserialize<List<string>>(u.AllowedPages) ?? [];
            }
            catch
            {
                pages = u.AllowedPages.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
            }
        }

        return new UserListDto(
            u.Id,
            u.Email,
            u.FirstName,
            u.LastName,
            u.FullName,
            u.Role,
            u.IsActive,
            u.CreatedAt,
            u.LastLoginAt,
            pages
        );
    }
}
