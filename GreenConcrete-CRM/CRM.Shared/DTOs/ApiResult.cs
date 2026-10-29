namespace CRM.Shared.DTOs;

/// <summary>Standard API response envelope used on all endpoints.</summary>
public class ApiResult<T>
{
    public bool Success { get; set; }
    public T? Data { get; set; }
    public string? Message { get; set; }
    public List<string> Errors { get; set; } = [];

    public static ApiResult<T> Ok(T data, string? message = null) =>
        new() { Success = true, Data = data, Message = message };

    public static ApiResult<T> Fail(string error) =>
        new() { Success = false, Errors = [error] };

    public static ApiResult<T> Fail(List<string> errors) =>
        new() { Success = false, Errors = errors };
}

public class ApiResult : ApiResult<object>
{
    public static ApiResult Ok(string? message = null) =>
        new() { Success = true, Message = message };

    public new static ApiResult Fail(string error) =>
        new() { Success = false, Errors = [error] };
}
