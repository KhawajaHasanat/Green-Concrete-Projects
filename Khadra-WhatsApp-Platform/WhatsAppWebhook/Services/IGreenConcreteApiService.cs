namespace WhatsAppWebhook.Services;

public enum VerifyResult
{
    UsernameNotFound,
    InvalidPassword,
    Valid
}

public interface IGreenConcreteApiService
{
    /// <summary>
    /// Step 1: verify the username exists.
    /// Pass password = null to check username-only.
    /// Step 2: verify username + password together.
    /// </summary>
    Task<VerifyResult> VerifyCustomerAsync(string username, string? password);

    /// <summary>
    /// Fetch project data for the given username and project code.
    /// Returns a formatted string if found, null if not found.
    /// </summary>
    Task<string?> GetCustomerProjectAsync(string username, string projectCode);
}
