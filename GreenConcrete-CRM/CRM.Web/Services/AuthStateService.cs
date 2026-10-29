using System.Net.Http.Headers;
using System.Net.Http.Json;
using CRM.Shared.DTOs;

namespace CRM.Web.Services;

/// <summary>Holds the JWT token and current user info for the Blazor session.</summary>
public class AuthStateService
{
    private static string? _persistedToken;
    private static string? _persistedEmail;
    private static string? _persistedName;
    private static string? _persistedRole;
    private static HashSet<string>? _persistedAllowedPages;

    public string? Token { get; private set; } = _persistedToken;
    public string? UserEmail { get; private set; } = _persistedEmail;
    public string? UserName { get; private set; } = _persistedName;
    public string? UserRole { get; private set; } = _persistedRole;
    public HashSet<string> AllowedPages { get; private set; } = _persistedAllowedPages ?? [];
    public bool IsAuthenticated => !string.IsNullOrWhiteSpace(Token);
    public bool IsAdmin => string.Equals(UserRole, "Admin", StringComparison.OrdinalIgnoreCase);

    public string DisplayName => !string.IsNullOrWhiteSpace(UserName) 
        ? UserName 
        : (!string.IsNullOrWhiteSpace(UserEmail) ? UserEmail.Split('@')[0] : "Guest");

    public string DisplayRole => !string.IsNullOrWhiteSpace(UserRole) ? UserRole : "";

    public string DisplayEmail => !string.IsNullOrWhiteSpace(UserEmail) ? UserEmail : "";

    public string Initials
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(UserName))
            {
                var parts = UserName.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2)
                    return $"{parts[0][0]}{parts[1][0]}".ToUpper();
                if (UserName.Length >= 2)
                    return UserName.Substring(0, 2).ToUpper();
                if (UserName.Length == 1)
                    return UserName.ToUpper();
            }
            if (!string.IsNullOrWhiteSpace(UserEmail))
            {
                var prefix = UserEmail.Split('@')[0];
                return prefix.Length >= 2 ? prefix.Substring(0, 2).ToUpper() : prefix.ToUpper();
            }
            return "AD";
        }
    }

    public event Action? OnChange;

    public bool HasPageAccess(string pageKey)
    {
        if (IsAdmin) return true;
        if (AllowedPages.Count == 0) return true;
        var clean = pageKey.Trim().ToLowerInvariant();
        return AllowedPages.Contains(clean);
    }

    public void SetToken(string token, string email, string role, string? name = null, IEnumerable<string>? allowedPages = null)
    {
        Token     = token;
        UserEmail = email;
        UserRole  = role;
        UserName  = !string.IsNullOrWhiteSpace(name) ? name : (email.Contains('@') ? email.Split('@')[0] : email);
        _persistedToken = token;
        _persistedEmail = email;
        _persistedRole  = role;
        _persistedName  = UserName;

        if (allowedPages != null)
        {
            AllowedPages = new HashSet<string>(allowedPages.Select(p => p.Trim().ToLowerInvariant()), StringComparer.OrdinalIgnoreCase);
            _persistedAllowedPages = AllowedPages;
        }

        OnChange?.Invoke();
    }

    public void SetAllowedPages(IEnumerable<string> pages)
    {
        AllowedPages = new HashSet<string>(pages.Select(p => p.Trim().ToLowerInvariant()), StringComparer.OrdinalIgnoreCase);
        _persistedAllowedPages = AllowedPages;
        OnChange?.Invoke();
    }

    public void Logout()
    {
        Token     = null;
        UserEmail = null;
        UserName  = null;
        UserRole  = null;
        AllowedPages.Clear();
        _persistedToken = null;
        _persistedEmail = null;
        _persistedName  = null;
        _persistedRole  = null;
        _persistedAllowedPages = null;
        OnChange?.Invoke();
    }
}

/// <summary>Base HTTP client that injects the JWT bearer token on every request.</summary>
public class ApiClient
{
    private readonly IHttpClientFactory _factory;
    private readonly AuthStateService _auth;

    public ApiClient(IHttpClientFactory factory, AuthStateService auth)
    {
        _factory = factory;
        _auth    = auth;
    }

    public HttpClient CreateAuthorized()
    {
        var client = _factory.CreateClient("CrmApi");
        if (_auth.IsAuthenticated)
            client.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", _auth.Token);
        return client;
    }

    public bool IsAuthenticated => _auth.IsAuthenticated;

    public Task<bool> EnsureAuthenticatedAsync()
    {
        return Task.FromResult(_auth.IsAuthenticated);
    }

    public async Task<ApiResult<LoginResponse>?> LoginAsync(string email, string password)
    {
        var client = _factory.CreateClient("CrmApi");
        var resp   = await client.PostAsJsonAsync("api/auth/login", new { Email = email, Password = password });
        try
        {
            return await resp.Content.ReadFromJsonAsync<ApiResult<LoginResponse>>();
        }
        catch
        {
            var raw = await resp.Content.ReadAsStringAsync();
            return ApiResult<LoginResponse>.Fail(!string.IsNullOrWhiteSpace(raw) ? raw : $"HTTP {(int)resp.StatusCode}: {resp.ReasonPhrase}");
        }
    }
}

public record LoginResponse(string Token, List<string>? AllowedPages = null, string? FullName = null, string? Role = null, string? Email = null);
