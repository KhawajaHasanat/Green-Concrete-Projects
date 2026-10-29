using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Dapper;
using Khadra.Dashboard.Models;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Khadra.Dashboard.Services;

public class UserService
{
    private readonly string _connectionString;
    private readonly ILogger<UserService> _logger;

    public UserService(IConfiguration config, ILogger<UserService> logger)
    {
        _connectionString = config.GetConnectionString("DefaultConnection") 
            ?? throw new InvalidOperationException("DefaultConnection string not found.");
        _logger = logger;
    }

    public async Task<List<DashboardUser>> GetUsersAsync()
    {
        try
        {
            using var conn = new SqlConnection(_connectionString);
            await conn.OpenAsync();

            const string sql = "SELECT * FROM DashboardUsers ORDER BY Id DESC";
            var users = await conn.QueryAsync<DashboardUser>(sql);
            return users.ToList();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting dashboard users");
            return new List<DashboardUser>();
        }
    }

    public async Task<(bool Success, string Message)> CreateUserAsync(UserFormModel model)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(model.Username))
                return (false, "Username is required.");
            if (string.IsNullOrWhiteSpace(model.FullName))
                return (false, "Full name is required.");
            if (string.IsNullOrWhiteSpace(model.Password))
                return (false, "Password is required for new users.");

            using var conn = new SqlConnection(_connectionString);
            await conn.OpenAsync();

            var exists = await conn.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM DashboardUsers WHERE LOWER(Username) = LOWER(@Username)", 
                new { Username = model.Username.Trim() });

            if (exists > 0)
                return (false, "A user with this username already exists.");

            var allowedPages = new List<string>();
            if (model.CanAccessDashboard) allowedPages.Add("dashboard");
            if (model.CanAccessQueries) allowedPages.Add("queries");
            if (model.CanAccessUsers) allowedPages.Add("users");

            var hash = AuthService.ComputeSha256Hash(model.Password);

            const string insertSql = @"
                INSERT INTO DashboardUsers 
                (Username, FullName, Email, PasswordHash, Role, Department, AllowedPages, IsActive, CanBypass24hWindow, CreatedAt)
                VALUES 
                (@Username, @FullName, @Email, @PasswordHash, @Role, @Department, @AllowedPages, @IsActive, @CanBypass24hWindow, GETUTCDATE());
            ";

            await conn.ExecuteAsync(insertSql, new
            {
                Username = model.Username.Trim(),
                FullName = model.FullName.Trim(),
                Email = string.IsNullOrWhiteSpace(model.Email) ? null : model.Email.Trim(),
                PasswordHash = hash,
                Role = model.Role,
                Department = string.IsNullOrWhiteSpace(model.Department) ? "All" : model.Department.Trim(),
                AllowedPages = JsonSerializer.Serialize(allowedPages),
                IsActive = model.IsActive,
                CanBypass24hWindow = model.CanBypass24hWindow
            });

            return (true, "User created successfully.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating user {Username}", model.Username);
            return (false, $"Error creating user: {ex.Message}");
        }
    }

    public async Task<(bool Success, string Message)> UpdateUserAsync(UserFormModel model)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(model.FullName))
                return (false, "Full name is required.");

            using var conn = new SqlConnection(_connectionString);
            await conn.OpenAsync();

            var allowedPages = new List<string>();
            if (model.CanAccessDashboard) allowedPages.Add("dashboard");
            if (model.CanAccessQueries) allowedPages.Add("queries");
            if (model.CanAccessUsers) allowedPages.Add("users");

            string updateSql;
            object parameters;

            if (!string.IsNullOrWhiteSpace(model.Password))
            {
                var hash = AuthService.ComputeSha256Hash(model.Password);
                updateSql = @"
                    UPDATE DashboardUsers 
                    SET FullName = @FullName,
                        Email = @Email,
                        Role = @Role,
                        Department = @Department,
                        AllowedPages = @AllowedPages,
                        IsActive = @IsActive,
                        PasswordHash = @PasswordHash
                    WHERE Id = @Id;
                ";
                parameters = new
                {
                    model.Id,
                    FullName = model.FullName.Trim(),
                    Email = string.IsNullOrWhiteSpace(model.Email) ? null : model.Email.Trim(),
                    model.Role,
                    Department = string.IsNullOrWhiteSpace(model.Department) ? "All" : model.Department.Trim(),
                    AllowedPages = JsonSerializer.Serialize(allowedPages),
                    model.IsActive,
                    model.CanBypass24hWindow,
                    PasswordHash = hash
                };
            }
            else
            {
                updateSql = @"
                    UPDATE DashboardUsers 
                    SET FullName = @FullName,
                        Email = @Email,
                        Role = @Role,
                        Department = @Department,
                        AllowedPages = @AllowedPages,
                        IsActive = @IsActive
                    WHERE Id = @Id;
                ";
                parameters = new
                {
                    model.Id,
                    FullName = model.FullName.Trim(),
                    Email = string.IsNullOrWhiteSpace(model.Email) ? null : model.Email.Trim(),
                    model.Role,
                    Department = string.IsNullOrWhiteSpace(model.Department) ? "All" : model.Department.Trim(),
                    AllowedPages = JsonSerializer.Serialize(allowedPages),
                    model.IsActive,
                    model.CanBypass24hWindow
                };
            }

            await conn.ExecuteAsync(updateSql, parameters);
            return (true, "User updated successfully.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating user {Id}", model.Id);
            return (false, $"Error updating user: {ex.Message}");
        }
    }

    public async Task<bool> ToggleUserStatusAsync(int id)
    {
        try
        {
            using var conn = new SqlConnection(_connectionString);
            await conn.OpenAsync();

            await conn.ExecuteAsync("UPDATE DashboardUsers SET IsActive = CASE WHEN IsActive = 1 THEN 0 ELSE 1 END WHERE Id = @Id", new { Id = id });
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error toggling status for user {Id}", id);
            return false;
        }
    }

    public async Task<bool> DeleteUserAsync(int id)
    {
        try
        {
            using var conn = new SqlConnection(_connectionString);
            await conn.OpenAsync();

            await conn.ExecuteAsync("DELETE FROM DashboardUsers WHERE Id = @Id", new { Id = id });
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error deleting user {Id}", id);
            return false;
        }
    }

    public async Task EnsureDepartmentUsersExistAsync()
    {
        try
        {
            using var conn = new SqlConnection(_connectionString);
            await conn.OpenAsync();

            // 1. Ensure Department & CanBypass24hWindow columns exist
            const string alterSql = @"
                IF NOT EXISTS (
                    SELECT * FROM INFORMATION_SCHEMA.COLUMNS 
                    WHERE TABLE_NAME = 'DashboardUsers' AND COLUMN_NAME = 'Department'
                )
                BEGIN
                    ALTER TABLE DashboardUsers ADD Department NVARCHAR(50) NULL CONSTRAINT DF_DashboardUsers_Department DEFAULT ('All');
                END;

                IF NOT EXISTS (
                    SELECT * FROM INFORMATION_SCHEMA.COLUMNS 
                    WHERE TABLE_NAME = 'DashboardUsers' AND COLUMN_NAME = 'CanBypass24hWindow'
                )
                BEGIN
                    ALTER TABLE DashboardUsers ADD CanBypass24hWindow BIT NOT NULL CONSTRAINT DF_DashboardUsers_CanBypass24h DEFAULT 0;
                    UPDATE DashboardUsers SET CanBypass24hWindow = 1 WHERE Role = 'Admin' OR Username = 'admin';
                END;
            ";
            await conn.ExecuteAsync(alterSql);

            // 2. Ensure admin user has Department = 'All'
            await conn.ExecuteAsync("UPDATE DashboardUsers SET Department = 'All' WHERE Role = 'Admin' AND (Department IS NULL OR Department = '')");

            // 3. Define the 3 dedicated department users
            var deptUsers = new[]
            {
                new {
                    Username = "sales.agent",
                    FullName = "Sales Coordinator",
                    Email = "sales@greenconcrete.sa",
                    Password = "User@123",
                    Role = "SupportAgent",
                    Department = "Sales",
                    AllowedPages = "[\"dashboard\",\"queries\"]"
                },
                new {
                    Username = "ops.agent",
                    FullName = "Operations Controller",
                    Email = "operations@greenconcrete.sa",
                    Password = "User@123",
                    Role = "SupportAgent",
                    Department = "Operations",
                    AllowedPages = "[\"dashboard\",\"queries\"]"
                },
                new {
                    Username = "helpdesk.agent",
                    FullName = "Helpdesk Specialist",
                    Email = "helpdesk@greenconcrete.sa",
                    Password = "User@123",
                    Role = "SupportAgent",
                    Department = "Helpdesk",
                    AllowedPages = "[\"dashboard\",\"queries\"]"
                }
            };

            foreach (var du in deptUsers)
            {
                var exists = await conn.ExecuteScalarAsync<int>(
                    "SELECT COUNT(*) FROM DashboardUsers WHERE LOWER(Username) = LOWER(@Username)",
                    new { du.Username });

                if (exists == 0)
                {
                    var passHash = AuthService.ComputeSha256Hash(du.Password);
                    const string insSql = @"
                        INSERT INTO DashboardUsers 
                        (Username, FullName, Email, PasswordHash, Role, Department, AllowedPages, IsActive, CreatedAt)
                        VALUES 
                        (@Username, @FullName, @Email, @PasswordHash, @Role, @Department, @AllowedPages, 1, GETUTCDATE());
                    ";
                    await conn.ExecuteAsync(insSql, new
                    {
                        du.Username,
                        du.FullName,
                        du.Email,
                        PasswordHash = passHash,
                        du.Role,
                        du.Department,
                        du.AllowedPages
                    });
                    _logger.LogInformation("✅ Seeded dedicated department user: {Username} ({Dept})", du.Username, du.Department);
                }
                else
                {
                    // Ensure department is set correctly if existing
                    await conn.ExecuteAsync(
                        "UPDATE DashboardUsers SET Department = @Department WHERE LOWER(Username) = LOWER(@Username) AND (Department IS NULL OR Department != @Department)",
                        new { du.Username, du.Department });
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error checking or seeding department users");
        }
    }
}
