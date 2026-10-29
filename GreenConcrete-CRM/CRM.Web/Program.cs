using CRM.Web.Components;
using MudBlazor.Services;

var builder = WebApplication.CreateBuilder(args);

// ── MudBlazor
builder.Services.AddMudServices();

// ── Razor Components + Interactive Server
builder.Services.AddHttpContextAccessor();
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents(options => options.DetailedErrors = true);
builder.Services.AddServerSideBlazor(options => options.DetailedErrors = true);

// ── HttpClient pointed at CRM.Api
var apiBase = builder.Configuration["ApiSettings:BaseUrl"] ?? "https://localhost:7100";
if (!apiBase.EndsWith("/")) apiBase += "/";

builder.Services.AddHttpClient("CrmApi", c =>
{
    c.BaseAddress = new Uri(apiBase);
    c.DefaultRequestHeaders.Add("Accept", "application/json");
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
{
    ServerCertificateCustomValidationCallback = (message, cert, chain, errors) => true
});

builder.Services.AddScoped<CRM.Web.Services.AuthStateService>();
builder.Services.AddScoped<CRM.Web.Services.CountryStateService>();
builder.Services.AddScoped<CRM.Web.Services.ApiClient>();
builder.Services.AddScoped<CRM.Web.Services.LeadApiService>();
builder.Services.AddScoped<CRM.Web.Services.CompanyApiService>();
builder.Services.AddScoped<CRM.Web.Services.ContactApiService>();
builder.Services.AddScoped<CRM.Web.Services.ProjectApiService>();
builder.Services.AddScoped<CRM.Web.Services.OpportunityApiService>();
builder.Services.AddScoped<CRM.Web.Services.ActivityApiService>();
builder.Services.AddScoped<CRM.Web.Services.QuotationApiService>();
builder.Services.AddScoped<CRM.Web.Services.ContractApiService>();
builder.Services.AddScoped<CRM.Web.Services.MarketIntelligenceService>();
builder.Services.AddScoped<CRM.Web.Services.WhatsAppService>();
builder.Services.AddScoped<CRM.Web.Services.WhatsAppInquiryApiClient>();
builder.Services.AddScoped<CRM.Web.Services.IAiChatService, CRM.Web.Services.AiChatService>();
builder.Services.AddScoped<CRM.Web.Modules.Telephony.TelephonyService>();
builder.Services.AddScoped<CRM.Web.Services.UserApiService>();
builder.Services.AddScoped<CRM.Web.Services.EmailApiService>();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}

app.UseStaticFiles();
app.UseAntiforgery();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
