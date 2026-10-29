using System.Text;
using CRM.Data;
using CRM.Jobs;
using Hangfire;
using Hangfire.SqlServer;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Serilog;

// ── Bootstrap Serilog safely (with fallback to console if file permissions are denied in IIS)
try
{
    Log.Logger = new LoggerConfiguration()
        .ReadFrom.Configuration(new ConfigurationBuilder()
            .AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
            .AddJsonFile($"appsettings.{Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? "Production"}.json", optional: true)
            .AddEnvironmentVariables()
            .Build())
        .CreateLogger();
}
catch (Exception ex)
{
    Log.Logger = new LoggerConfiguration()
        .WriteTo.Console()
        .CreateLogger();
    Log.Warning(ex, "Serilog failed to initialize from configuration (likely file permission). Defaulted to Console logger.");
}

try
{
    Log.Information("Starting CRM API...");

    var builder = WebApplication.CreateBuilder(args);

    // ── Serilog
    builder.Host.UseSerilog();

    // ── SQL Server / EF Core
    var connStr = builder.Configuration.GetConnectionString("CrmDb")
        ?? throw new InvalidOperationException("'CrmDb' connection string is missing.");

    builder.Services.AddDbContext<CrmDbContext>(opts =>
        opts.UseSqlServer(connStr, sql =>
        {
            sql.CommandTimeout(60);
            sql.EnableRetryOnFailure(maxRetryCount: 3);
        }));

    // ── Hangfire (Registered safely so missing DB doesn't crash IIS startup)
    var hangfireEnabled = true;
    try
    {
        builder.Services.AddHangfire(cfg => cfg
            .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
            .UseSimpleAssemblyNameTypeSerializer()
            .UseRecommendedSerializerSettings()
            .UseSqlServerStorage(connStr, new SqlServerStorageOptions
            {
                CommandBatchMaxTimeout      = TimeSpan.FromMinutes(5),
                SlidingInvisibilityTimeout  = TimeSpan.FromMinutes(5),
                QueuePollInterval           = TimeSpan.Zero,
                UseRecommendedIsolationLevel = true,
                DisableGlobalLocks          = true
            }));
        builder.Services.AddHangfireServer();
    }
    catch (Exception ex)
    {
        hangfireEnabled = false;
        Log.Error(ex, "Failed to initialize Hangfire SQL Server storage. Background jobs will be disabled until DB is online.");
    }

    // ── JWT Authentication
    var jwtKey    = builder.Configuration["Jwt:Key"]      ?? throw new InvalidOperationException("Jwt:Key missing.");
    var jwtIssuer = builder.Configuration["Jwt:Issuer"]   ?? "CrmApi";
    var jwtAud    = builder.Configuration["Jwt:Audience"] ?? "CrmWeb";

    builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
        .AddJwtBearer(opts =>
        {
            opts.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer           = true,
                ValidateAudience         = true,
                ValidateLifetime         = true,
                ValidateIssuerSigningKey = true,
                ValidIssuer              = jwtIssuer,
                ValidAudience            = jwtAud,
                IssuerSigningKey         = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
                ClockSkew                = TimeSpan.FromMinutes(5)
            };
        });

    builder.Services.AddAuthorization(opts =>
    {
        opts.AddPolicy("AdminOnly",   p => p.RequireRole("Admin"));
        opts.AddPolicy("SalesPlus",   p => p.RequireRole("Sales", "Manager", "Admin"));
        opts.AddPolicy("ManagerPlus", p => p.RequireRole("Manager", "Admin"));
    });

    // ── CORS
    var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
    builder.Services.AddCors(opts => opts.AddDefaultPolicy(policy =>
        policy.WithOrigins(allowedOrigins)
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials()));

    // ── Controllers + Swagger
    builder.Services.AddControllers();
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen(c =>
    {
        c.SwaggerDoc("v1", new OpenApiInfo
        {
            Title   = "Green Concrete CRM API",
            Version = "v1",
            Description = "Ready-Mix Concrete ERP CRM — Multi-Source Lead Acquisition & Management"
        });

        // Add JWT bearer to Swagger UI
        c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
        {
            Name         = "Authorization",
            Type         = SecuritySchemeType.Http,
            Scheme       = "Bearer",
            BearerFormat = "JWT",
            In           = ParameterLocation.Header,
            Description  = "Enter: Bearer {token}"
        });
        c.AddSecurityRequirement(new OpenApiSecurityRequirement
        {
            {
                new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" } },
                Array.Empty<string>()
            }
        });
    });

    // ── Health Checks
    builder.Services.AddHealthChecks()
        .AddSqlServer(connStr, name: "sqlserver", tags: ["db"]);

    // ── Application Services
    builder.Services.AddScoped<CRM.Api.Services.IAuthService, CRM.Api.Services.AuthService>();
    builder.Services.AddScoped<CRM.Api.Services.ILeadService, CRM.Api.Services.LeadService>();
    builder.Services.AddScoped<CRM.Api.Services.ICompanyService, CRM.Api.Services.CompanyService>();
    builder.Services.AddScoped<CRM.Api.Services.IContactService, CRM.Api.Services.ContactService>();
    builder.Services.AddScoped<CRM.Api.Services.IActivityService, CRM.Api.Services.ActivityService>();
    builder.Services.AddScoped<CRM.Api.Services.IProjectService, CRM.Api.Services.ProjectService>();
    builder.Services.AddScoped<CRM.Api.Services.IOpportunityService, CRM.Api.Services.OpportunityService>();
    builder.Services.AddScoped<CRM.Api.Services.IQuotationService, CRM.Api.Services.QuotationService>();
    builder.Services.AddScoped<CRM.Api.Services.IContractService, CRM.Api.Services.ContractService>();
    builder.Services.AddScoped<CRM.Api.Services.IUserService, CRM.Api.Services.UserService>();
    builder.Services.AddScoped<CRM.Api.Services.IMarketIntelligenceReportService, CRM.Api.Services.MarketIntelligenceReportService>();
    builder.Services.AddScoped<CRM.Api.Services.IEmailService, CRM.Api.Services.EmailService>();
    builder.Services.AddScoped<CRM.Api.Services.IWhatsAppInquiryService, CRM.Api.Services.WhatsAppInquiryService>();

    // ── QuestPDF License & Debugging
    try
    {
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
        QuestPDF.Settings.EnableDebugging = false;
    }
    catch (Exception ex)
    {
        Serilog.Log.Warning(ex, "QuestPDF settings initialization skipped or failed: {Message}", ex.Message);
    }

    // ── Hangfire Jobs
    builder.Services.AddCrmJobs();

    // ── HttpClient for external APIs
    builder.Services.AddHttpClient();
    builder.Services.AddHttpClient("GoogleMaps", c =>
        c.BaseAddress = new Uri("https://maps.googleapis.com/"));
    builder.Services.AddHttpClient("WhatsApp", c =>
        c.BaseAddress = new Uri("https://graph.facebook.com/"));

    var app = builder.Build();

    // ── Auto-migrate on startup (dev-friendly; use explicit migrations in production)
    using (var scope = app.Services.CreateScope())
    {
        var db = scope.ServiceProvider.GetRequiredService<CrmDbContext>();
        try
        {
            db.Database.Migrate();
            Log.Information("Database migration applied successfully.");
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Database migration failed. Ensure SQL Server is reachable and the connection string is correct.");
        }
    }

    // ── Middleware pipeline
    app.UseSerilogRequestLogging();

    // ── Swagger (Enabled for both Dev and IIS staging, with relative endpoint for sub-app compatibility)
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("v1/swagger.json", "CRM API v1");
        c.RoutePrefix = "swagger";
    });

    app.UseCors();
    app.UseAuthentication();
    app.UseAuthorization();

    // ── Hangfire Dashboard (Admin role only)
    if (hangfireEnabled)
    {
        try
        {
            app.UseHangfireDashboard("/hangfire", new DashboardOptions
            {
                Authorization = [new CRM.Api.Infrastructure.HangfireAuthFilter()]
            });

            // ── Route the Hangfire recurring jobs
            CRM.Jobs.JobScheduler.RegisterRecurringJobs();
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Hangfire dashboard / recurring jobs could not be initialized.");
        }
    }

    app.MapControllers();
    app.MapHealthChecks("/health");

    if (args.Contains("--sync-meed"))
    {
        Log.Information("Manual MEED Data Sync requested via CLI switch...");
        using var scope = app.Services.CreateScope();
        var syncJob = scope.ServiceProvider.GetRequiredService<CRM.Jobs.LeadAcquisition.MeedDataSyncJob>();
        await syncJob.ExecuteAsync();
        Log.Information("MEED Data Sync completed successfully!");
        return 0;
    }

    Log.Information("CRM API started. Swagger: /swagger | Hangfire: /hangfire | Health: /health");

    app.Run();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "CRM API terminated unexpectedly.");
    return 1;
}
finally
{
    Log.CloseAndFlush();
}

return 0;
