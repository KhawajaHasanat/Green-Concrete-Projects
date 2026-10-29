using System.Collections.Concurrent;
using System.Net.Http.Json;
using CRM.Shared.DTOs;
using CRM.Shared.Utils;
using CRM.Web.Components.Dialogs;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using MudBlazor;

namespace CRM.Web.Services;

public class WhatsAppService
{
    private readonly HttpClient _http;
    private readonly IDialogService _dialogService;
    private readonly ISnackbar _snackbar;
    private readonly IJSRuntime _js;
    private readonly ConcurrentDictionary<string, WhatsAppValidationResult> _cache = new();

    public WhatsAppService(
        IHttpClientFactory factory,
        IDialogService dialogService,
        ISnackbar snackbar,
        IJSRuntime js)
    {
        _http = factory.CreateClient("CrmApi");
        _dialogService = dialogService;
        _snackbar = snackbar;
        _js = js;
    }

    /// <summary>
    /// Validates whether a phone number is compatible with WhatsApp (Cellular Mobile vs Landline).
    /// Uses client-side fallback if backend is unreachable, and caches results.
    /// </summary>
    public async Task<WhatsAppValidationResult> ValidateAsync(string? phone, string? country = null, int? contactId = null)
    {
        if (string.IsNullOrWhiteSpace(phone))
            return WhatsAppValidator.Validate(phone, country);

        var key = (country ?? "") + ":" + phone.Trim();
        if (_cache.TryGetValue(key, out var cached))
            return cached;

        WhatsAppValidationResult result;
        try
        {
            var url = $"api/whatsapp/validate?phone={Uri.EscapeDataString(phone.Trim())}";
            if (!string.IsNullOrWhiteSpace(country))
            {
                url += $"&country={Uri.EscapeDataString(country)}";
            }
            if (contactId.HasValue && contactId.Value > 0)
            {
                url += $"&contactId={contactId.Value}";
            }

            var resp = await _http.GetFromJsonAsync<ApiResult<WhatsAppValidationResult>>(url);
            result = resp?.Data ?? WhatsAppValidator.Validate(phone.Trim(), country);
        }
        catch
        {
            result = WhatsAppValidator.Validate(phone.Trim(), country);
        }

        _cache[key] = result;
        return result;
    }

    /// <summary>
    /// If phone is on WhatsApp: launches WhatsApp Web/App in a new tab.
    /// If phone is NOT on WhatsApp (e.g. Landline): pops up the interactive verification modal.
    /// </summary>
    public async Task OpenWhatsAppOrShowDialogAsync(
        string? phone,
        string? contactName = null,
        string? email = null,
        string? country = null,
        int? contactId = null,
        string? defaultMessage = null)
    {
        var val = await ValidateAsync(phone, country, contactId);

        if (val.IsOnWhatsApp)
        {
            _snackbar.Add($"Opening WhatsApp chat with {contactName ?? "contact"}...", Severity.Success);

            var url = $"https://wa.me/{val.CleanNumber}";
            if (!string.IsNullOrWhiteSpace(defaultMessage))
            {
                url += $"?text={Uri.EscapeDataString(defaultMessage)}";
            }

            try
            {
                await _js.InvokeVoidAsync("open", url, "_blank");
            }
            catch
            {
                // Fallback if popup blocked
                _snackbar.Add("Popup blocked by browser. Please allow popups.", Severity.Warning);
            }
        }
        else
        {
            var parameters = new DialogParameters
            {
                ["Result"] = val,
                ["ContactName"] = contactName,
                ["Email"] = email
            };

            var options = new DialogOptions
            {
                MaxWidth = MaxWidth.Small,
                FullWidth = true,
                CloseButton = true,
                BackdropClick = true
            };

            await _dialogService.ShowAsync<WhatsAppUnavailableDialog>("WhatsApp Verification", parameters, options);
        }
    }

    public Task OpenWhatsAppOrShowDialogAsync(
        string? phone,
        string? contactName,
        string? email,
        int? contactId,
        string? country = null,
        string? defaultMessage = null)
    {
        return OpenWhatsAppOrShowDialogAsync(phone, contactName, email, country, contactId, defaultMessage);
    }
}
