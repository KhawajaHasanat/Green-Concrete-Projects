using CRM.Shared.Enums;

namespace CRM.Shared.DTOs;

public record UserListDto(
    int Id,
    string Email,
    string FirstName,
    string LastName,
    string FullName,
    UserRole Role,
    bool IsActive,
    DateTime CreatedAt,
    DateTime? LastLoginAt,
    List<string> AllowedPages
);

public record CreateUserRequest(
    string Email,
    string Password,
    string FirstName,
    string LastName,
    UserRole Role,
    bool IsActive,
    List<string>? AllowedPages
);

public record UpdateUserRequest(
    int Id,
    string Email,
    string? Password,
    string FirstName,
    string LastName,
    UserRole Role,
    bool IsActive,
    List<string>? AllowedPages
);

public record ChangePasswordRequest(
    int UserId,
    string NewPassword
);

public record UserStatsDto(
    int TotalUsers,
    int ActiveUsers,
    int InactiveUsers,
    int AdminCount,
    int SalesCount
);

public record PagePermissionItem(
    string Key,
    string Title,
    string Category,
    string Description,
    string Icon
);
