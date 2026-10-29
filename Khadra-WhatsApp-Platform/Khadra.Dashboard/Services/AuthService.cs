using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Dapper;
using Khadra.Dashboard.Models;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Khadra.Dashboard.Services;

public class AuthService
{
    private readonly string _connectionString;
    private readonly ILogger<AuthService> _logger;

    // Per-circuit / per-user state (Strictly NOT static to ensure session isolation)
    public DashboardUser? CurrentUser { get; private set; }
    public HashSet<string> AllowedPages { get; private set; } = new(StringComparer.OrdinalIgnoreCase);

    public bool IsAuthenticated => CurrentUser != null;
    public bool IsAdmin => CurrentUser != null && string.Equals(CurrentUser.Role, "Admin", StringComparison.OrdinalIgnoreCase);
    public bool CanBypass24hWindow => IsAdmin || (CurrentUser != null && CurrentUser.CanBypass24hWindow);

    public string DisplayName => CurrentUser?.FullName ?? CurrentUser?.Username ?? "Guest";
    public string DisplayRole => CurrentUser?.Role ?? string.Empty;
    public string DisplayEmail => CurrentUser?.Email ?? CurrentUser?.Username ?? string.Empty;
    public string UserDepartment => CurrentUser?.Department ?? (IsAdmin ? "All" : "Sales");

    public bool CanAccessAllDepartments => IsAdmin || string.Equals(UserDepartment, "All", StringComparison.OrdinalIgnoreCase);
    public bool IsSalesAgent => string.Equals(UserDepartment, "Sales", StringComparison.OrdinalIgnoreCase);
    public bool IsOperationsAgent => string.Equals(UserDepartment, "Operations", StringComparison.OrdinalIgnoreCase);
    public bool IsHelpdeskAgent => string.Equals(UserDepartment, "Helpdesk", StringComparison.OrdinalIgnoreCase);

    public string Initials
    {
        get
        {
            if (CurrentUser == null) return "WA";
            if (!string.IsNullOrWhiteSpace(CurrentUser.FullName))
            {
                var parts = CurrentUser.FullName.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2) return $"{parts[0][0]}{parts[1][0]}".ToUpper();
                if (CurrentUser.FullName.Length >= 2) return CurrentUser.FullName.Substring(0, 2).ToUpper();
            }
            if (!string.IsNullOrWhiteSpace(CurrentUser.Username) && CurrentUser.Username.Length >= 2)
            {
                return CurrentUser.Username.Substring(0, 2).ToUpper();
            }
            return "WA";
        }
    }

    public event Action? OnChange;

    public AuthService(IConfiguration config, ILogger<AuthService> logger)
    {
        _connectionString = config.GetConnectionString("DefaultConnection") 
            ?? throw new InvalidOperationException("DefaultConnection string not found.");
        _logger = logger;
    }

    public static string ComputeSha256Hash(string rawData)
    {
        using var sha256 = SHA256.Create();
        var bytes = sha256.ComputeHash(Encoding.UTF8.GetBytes(rawData));
        var builder = new StringBuilder();
        foreach (var b in bytes)
        {
            builder.Append(b.ToString("x2"));
        }
        return builder.ToString();
    }

    public static string ComputeSessionToken(DashboardUser user)
    {
        return ComputeSha256Hash($"{user.Id}:{user.Username}:{user.PasswordHash}:KhadraSecureSalt2026");
    }

    public void SetUser(DashboardUser user)
    {
        CurrentUser = user;
        AllowedPages.Clear();
        try
        {
            var pages = JsonSerializer.Deserialize<List<string>>(user.AllowedPages);
            if (pages != null)
            {
                foreach (var p in pages) AllowedPages.Add(p.Trim().ToLowerInvariant());
            }
        }
        catch
        {
            AllowedPages.Add("dashboard");
            AllowedPages.Add("queries");
        }

        if (IsAdmin)
        {
            AllowedPages.Add("dashboard");
            AllowedPages.Add("queries");
            AllowedPages.Add("users");
            AllowedPages.Add("billing");
        }

        OnChange?.Invoke();
    }

    public async Task<(bool Success, string Message)> LoginAsync(string usernameOrEmail, string password)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(usernameOrEmail) || string.IsNullOrWhiteSpace(password))
            {
                return (false, "Username and password are required.");
            }

            using var conn = new SqlConnection(_connectionString);
            await conn.OpenAsync();

            const string sql = @"
                SELECT TOP 1 *
                FROM DashboardUsers
                WHERE (LOWER(Username) = LOWER(@Identifier) OR LOWER(Email) = LOWER(@Identifier))
            ";

            var user = await conn.QueryFirstOrDefaultAsync<DashboardUser>(sql, new { Identifier = usernameOrEmail.Trim() });
            if (user == null)
            {
                return (false, "Invalid username or password.");
            }

            if (!user.IsActive)
            {
                return (false, "This user account is inactive. Please contact the administrator.");
            }

            var hash = ComputeSha256Hash(password);
            if (!string.Equals(user.PasswordHash, hash, StringComparison.OrdinalIgnoreCase))
            {
                return (false, "Invalid username or password.");
            }

            // Update LastLoginAt
            await conn.ExecuteAsync("UPDATE DashboardUsers SET LastLoginAt = GETUTCDATE() WHERE Id = @Id", new { Id = user.Id });

            SetUser(user);
            return (true, "Login successful.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Login error for {Identifier}", usernameOrEmail);
            return (false, $"Login failed: {ex.Message}");
        }
    }

    public async Task<bool> RestoreSessionAsync(int userId, string token)
    {
        try
        {
            if (userId <= 0 || string.IsNullOrWhiteSpace(token)) return false;

            using var conn = new SqlConnection(_connectionString);
            await conn.OpenAsync();

            const string sql = "SELECT TOP 1 * FROM DashboardUsers WHERE Id = @Id AND IsActive = 1";
            var user = await conn.QueryFirstOrDefaultAsync<DashboardUser>(sql, new { Id = userId });
            if (user == null) return false;

            var expectedToken = ComputeSessionToken(user);
            if (!string.Equals(expectedToken, token, StringComparison.Ordinal)) return false;

            SetUser(user);
            _logger.LogInformation("Successfully restored isolated session for user {Username} (#{Id})", user.Username, user.Id);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to restore session for user {Id}", userId);
            return false;
        }
    }

    public bool HasPageAccess(string pageKey)
    {
        if (IsAdmin) return true;
        if (!IsAuthenticated) return false;
        var clean = pageKey.Trim().ToLowerInvariant();
        return AllowedPages.Contains(clean);
    }

    public void Logout()
    {
        CurrentUser = null;
        AllowedPages.Clear();
        OnChange?.Invoke();
    }
}
