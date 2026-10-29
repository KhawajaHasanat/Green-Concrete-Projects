using System.Net.Http.Json;
using CRM.Shared.DTOs;
using CRM.Shared.Enums;

namespace CRM.Web.Services;

public class UserApiService
{
    private readonly ApiClient _api;

    public UserApiService(ApiClient api)
    {
        _api = api;
    }

    public async Task<List<UserListDto>> GetUsersAsync()
    {
        try
        {
            await _api.EnsureAuthenticatedAsync();
            var resp = await _api.CreateAuthorized().GetFromJsonAsync<ApiResult<List<UserListDto>>>("api/users");
            return resp?.Data ?? [];
        }
        catch
        {
            return [];
        }
    }

    public async Task<UserStatsDto?> GetStatsAsync()
    {
        try
        {
            await _api.EnsureAuthenticatedAsync();
            var resp = await _api.CreateAuthorized().GetFromJsonAsync<ApiResult<UserStatsDto>>("api/users/stats");
            return resp?.Data;
        }
        catch
        {
            return null;
        }
    }

    public async Task<UserListDto?> GetByIdAsync(int id)
    {
        try
        {
            await _api.EnsureAuthenticatedAsync();
            var resp = await _api.CreateAuthorized().GetFromJsonAsync<ApiResult<UserListDto>>($"api/users/{id}");
            return resp?.Data;
        }
        catch
        {
            return null;
        }
    }

    public async Task<ApiResult<UserListDto>?> CreateUserAsync(CreateUserRequest req)
    {
        try
        {
            await _api.EnsureAuthenticatedAsync();
            var client = _api.CreateAuthorized();
            var resp = await client.PostAsJsonAsync("api/users", req);
            return await resp.Content.ReadFromJsonAsync<ApiResult<UserListDto>>();
        }
        catch (Exception ex)
        {
            return ApiResult<UserListDto>.Fail(ex.Message);
        }
    }

    public async Task<ApiResult<UserListDto>?> UpdateUserAsync(int id, UpdateUserRequest req)
    {
        try
        {
            await _api.EnsureAuthenticatedAsync();
            var client = _api.CreateAuthorized();
            var resp = await client.PutAsJsonAsync($"api/users/{id}", req);
            return await resp.Content.ReadFromJsonAsync<ApiResult<UserListDto>>();
        }
        catch (Exception ex)
        {
            return ApiResult<UserListDto>.Fail(ex.Message);
        }
    }

    public async Task<ApiResult<bool>?> ToggleStatusAsync(int id)
    {
        try
        {
            await _api.EnsureAuthenticatedAsync();
            var client = _api.CreateAuthorized();
            var resp = await client.PostAsync($"api/users/{id}/toggle-status", null);
            return await resp.Content.ReadFromJsonAsync<ApiResult<bool>>();
        }
        catch (Exception ex)
        {
            return ApiResult<bool>.Fail(ex.Message);
        }
    }

    public async Task<ApiResult<bool>?> DeleteUserAsync(int id)
    {
        try
        {
            await _api.EnsureAuthenticatedAsync();
            var client = _api.CreateAuthorized();
            var resp = await client.DeleteAsync($"api/users/{id}");
            return await resp.Content.ReadFromJsonAsync<ApiResult<bool>>();
        }
        catch (Exception ex)
        {
            return ApiResult<bool>.Fail(ex.Message);
        }
    }

    public async Task<ApiResult<bool>?> ChangePasswordAsync(int id, string newPassword)
    {
        try
        {
            await _api.EnsureAuthenticatedAsync();
            var client = _api.CreateAuthorized();
            var resp = await client.PostAsJsonAsync($"api/users/{id}/change-password", new ChangePasswordRequest(id, newPassword));
            return await resp.Content.ReadFromJsonAsync<ApiResult<bool>>();
        }
        catch (Exception ex)
        {
            return ApiResult<bool>.Fail(ex.Message);
        }
    }

    public static List<PagePermissionItem> GetAllAvailablePages()
    {
        return new List<PagePermissionItem>
        {
            // Platform Core
            new("dashboard", "Executive Dashboard", "Platform Core", "Main KPI cards, revenue charts, market breakdown, and scraper overview.", "SpaceDashboard"),
            new("leads/pipeline", "Lead Pipeline Kanban", "Platform Core", "Interactive drag-and-drop lead stage progression pipeline.", "AutoGraph"),
            new("market-intelligence", "Market Intelligence", "Platform Core", "Live MEED contractor awards, project tracking, and regional analytics.", "TravelExplore"),
            new("calling-module", "Calling Module & AI Dialer", "Platform Core", "ExaCall WebRTC phone dialer and Gemini AI conversational assistant.", "Phone"),
            new("email-module", "Email Module & Outreach", "Platform Core", "Cold outreach campaigns, email templates, SMTP logs, and engagement analytics.", "Email"),
            new("whatsapp-support", "WhatsApp Support Hub", "Platform Core", "Live customer WhatsApp chats, lead intake alerts, and quote inquiries.", "Chat"),

            // Core Masters
            new("leads", "Leads Directory", "Core Masters", "Comprehensive lead catalog, multi-source filters, and lead details.", "PeopleOutline"),
            new("companies", "Companies & Contractors", "Core Masters", "Master database of general contractors, sub-contractors, and clients.", "Domain"),
            new("contacts", "Stakeholder Contacts", "Core Masters", "Key decision makers, project managers, and procurement contacts.", "ContactPage"),
            new("projects", "Projects Database", "Core Masters", "Full database of regional construction projects and tenders.", "AccountBalanceWallet"),
            new("opportunities", "Opportunities", "Core Masters", "Active qualified sales deals, pipeline value, and win-probability.", "Map"),
            new("quotations", "Quotations & RFQs", "Core Masters", "Ready-mix pricing quotes, concrete mix specs, and discount tracking.", "LocationCity"),
            new("contracts", "Contracts", "Core Masters", "Signed concrete supply agreements and contract milestones.", "LocationOn"),
            new("activities", "Activities & Actions", "Core Masters", "Sales call logs, scheduled meetings, notes, and task reminders.", "Gavel")
        };
    }
}
