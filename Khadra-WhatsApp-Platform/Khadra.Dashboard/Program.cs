using Khadra.Dashboard.Components;
using Khadra.Dashboard.Services;
using MudBlazor.Services;

var builder = WebApplication.CreateBuilder(args);

// MudBlazor Services
builder.Services.AddMudServices();

// HttpContext and HttpClient
builder.Services.AddHttpContextAccessor();
builder.Services.AddHttpClient();

// Standalone Application Services
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<UserService>();
builder.Services.AddScoped<WhatsAppInquiryService>();
builder.Services.AddScoped<DashboardStatsService>();
builder.Services.AddScoped<KhadraAgenticService>();
builder.Services.AddScoped<BillingService>();

// Razor Components + Interactive Server
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents(options => options.DetailedErrors = true);
builder.Services.AddServerSideBlazor(options => options.DetailedErrors = true);

var app = builder.Build();

var pathBase = app.Configuration.GetValue<string>("PathBase") ?? "/Khadra";
if (!string.IsNullOrWhiteSpace(pathBase) && pathBase != "/")
{
    app.UsePathBase(pathBase);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}

app.UseStaticFiles();
app.UseAntiforgery();

// Helper to serve uploaded files with remote production fallback
app.MapGet("/uploads/{fileName}", async (string fileName, IWebHostEnvironment env, IHttpClientFactory httpFactory, ILogger<Program> logger) =>
{
    var webRoot = env.WebRootPath ?? Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
    var cleanName = Path.GetFileName(fileName);
    var filePath = Path.Combine(webRoot, "uploads", cleanName);

    static string GetMimeType(string ext) => ext.ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" => "image/jpeg",
        ".png" => "image/png",
        ".webp" => "image/webp",
        ".gif" => "image/gif",
        ".pdf" => "application/pdf",
        ".doc" => "application/msword",
        ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        ".xls" => "application/vnd.ms-excel",
        ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        ".ogg" or ".opus" => "audio/ogg",
        ".mp3" => "audio/mpeg",
        ".wav" => "audio/wav",
        ".m4a" or ".mp4" => "audio/mp4",
        _ => "application/octet-stream"
    };

    if (File.Exists(filePath))
    {
        var mime = GetMimeType(Path.GetExtension(filePath));
        return Results.File(filePath, mime, enableRangeProcessing: true);
    }

    // Remote server fallback if file is on production server but not yet on local machine
    try
    {
        var client = httpFactory.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(8);
        var remoteUrls = new[]
        {
            $"http://192.168.42.227:8022/Khadra/uploads/{Uri.EscapeDataString(cleanName)}",
            $"https://erp.greenconcrete.sa:8022/Khadra/uploads/{Uri.EscapeDataString(cleanName)}"
        };

        foreach (var rUrl in remoteUrls)
        {
            try
            {
                var resp = await client.GetAsync(rUrl);
                if (resp.IsSuccessStatusCode)
                {
                    var bytes = await resp.Content.ReadAsByteArrayAsync();
                    var uploadsDir = Path.Combine(webRoot, "uploads");
                    if (!Directory.Exists(uploadsDir)) Directory.CreateDirectory(uploadsDir);
                    await File.WriteAllBytesAsync(filePath, bytes);

                    var mime = resp.Content.Headers.ContentType?.MediaType ?? GetMimeType(Path.GetExtension(filePath));
                    return Results.File(filePath, mime, enableRangeProcessing: true);
                }
            }
            catch { }
        }
    }
    catch (Exception ex)
    {
        logger.LogWarning(ex, "Could not fetch upload {FileName} from remote fallback", cleanName);
    }

    return Results.NotFound();
});

app.MapGet("/api/whatsapp/media/{mediaId}", async (string mediaId, string? download, string? filename, WhatsAppInquiryService inquirySvc) =>
{
    var (stream, mimeType) = await inquirySvc.GetMediaStreamAsync(mediaId);
    if (stream == null) return Results.NotFound();

    if (download == "1" || !string.IsNullOrWhiteSpace(filename))
    {
        var dlName = !string.IsNullOrWhiteSpace(filename) ? filename : $"whatsapp_media_{mediaId}";
        return Results.File(stream, mimeType, fileDownloadName: dlName, enableRangeProcessing: true);
    }

    return Results.File(stream, mimeType, enableRangeProcessing: true);
});

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

// Auto-migrate Department column and seed 3 dedicated department agents (Sales, Operations, Helpdesk)
using (var scope = app.Services.CreateScope())
{
    try
    {
        var userSvc = scope.ServiceProvider.GetRequiredService<UserService>();
        await userSvc.EnsureDepartmentUsersExistAsync();
        app.Logger.LogInformation("Department schema and department user accounts verified successfully.");
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "Failed to initialize department users at startup.");
    }
}

app.Run();
