namespace CRM.Shared.DTOs;

public record MicrosoftOAuthStatusDto(
    bool IsConnected,
    string? AccountEmail,
    string? AccountName,
    string? ActiveDispatchMode,
    string? ClientId,
    string? TenantId,
    DateTime? ConnectedAt
);

public record MicrosoftDeviceCodeResponse(
    string DeviceCode,
    string UserCode,
    string VerificationUri,
    int ExpiresIn,
    int Interval,
    string Message
);

public record SaveMicrosoftOAuthSettingsRequest(
    string? ClientId,
    string? TenantId,
    string? ClientSecret,
    string? ActiveDispatchMode
);

public record MicrosoftAuthTokenResponse(
    string? AccessToken,
    string? RefreshToken,
    int? ExpiresIn,
    string? TokenType,
    string? Scope,
    string? Error,
    string? ErrorDescription
);
