using Hangfire.Dashboard;

namespace CRM.Api.Infrastructure;

/// <summary>
/// Restricts the Hangfire dashboard to users with the Admin role (JWT-authenticated).
/// Falls back to allowing localhost in development.
/// </summary>
public class HangfireAuthFilter : IDashboardAuthorizationFilter
{
    public bool Authorize(DashboardContext context)
    {
        var httpContext = context.GetHttpContext();

        // Allow in development without auth
        if (httpContext.RequestServices
                .GetRequiredService<IWebHostEnvironment>()
                .IsDevelopment())
            return true;

        // Require authenticated Admin in production
        return httpContext.User.Identity?.IsAuthenticated == true
            && httpContext.User.IsInRole("Admin");
    }
}
