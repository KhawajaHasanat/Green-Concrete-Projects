using WhatsAppWebhook.Data;
using WhatsAppWebhook.Services;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// ── Services ──────────────────────────────────────────────────────────────────
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new()
    {
        Title       = "WhatsApp Webhook API",
        Version     = "v1",
        Description = "Backend API for receiving and sending WhatsApp messages via Meta Cloud API"
    });
});

// ── Database (SQL Server LocalDB — No Migrations) ─────────────────────────────
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

// ── WhatsApp Service (uses typed HttpClient) ──────────────────────────────────
builder.Services.AddHttpClient<IWhatsAppService, WhatsAppService>();

// ── Conversation Timer Service (singleton — keeps timers alive across requests) ─
builder.Services.AddSingleton<IConversationTimerService, ConversationTimerService>();

// ── Conversation State Service (singleton — tracks per-user multi-step flow) ───
builder.Services.AddSingleton<IConversationStateService, ConversationStateService>();

// ── Green Concrete API Service (typed HttpClient) ─────────────────────────────
builder.Services.AddHttpClient<IGreenConcreteApiService, GreenConcreteApiService>();

// ── Ticket Service (singleton — sequential references & ticket persistence) ──
builder.Services.AddSingleton<ITicketService, TicketService>();


// ── Logging ───────────────────────────────────────────────────────────────────
builder.Logging.ClearProviders();
builder.Logging.AddConsole();

var app = builder.Build();

// ── Middleware ────────────────────────────────────────────────────────────────
app.UseSwagger();
app.UseSwaggerUI(c =>
{
    c.SwaggerEndpoint("./v1/swagger.json", "WhatsApp Webhook API v1");
    c.RoutePrefix = "swagger";
});

app.UseStaticFiles();   // serves wwwroot/ files (e.g. /images/mascot.png)
app.UseAuthorization();
app.MapControllers();

// ── Startup Banner ────────────────────────────────────────────────────────────
var logger = app.Services.GetRequiredService<ILogger<Program>>();
logger.LogInformation("🚀 WhatsApp Webhook API started on http://localhost:5050");
logger.LogInformation("🔗 Webhook URL: {WebhookUrl}", builder.Configuration["WhatsApp:WebhookUrl"]);

app.Run();
