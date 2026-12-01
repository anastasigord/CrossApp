namespace Web.Contracts;

public sealed record ApiResult(bool Ok, string? Message = null, Dictionary<string, string[]>? Errors = null);

// Результат читання: або значення, або повідомлення для користувача
public sealed record ApiResponse<T>(T? Value, string? Error = null) where T : class;

// ProblemDetails (RFC 9457) і ValidationProblemDetails
public sealed record ProblemResponse(string? Title, string? Detail, Dictionary<string, string[]>? Errors);
