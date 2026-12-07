namespace CrossApp.Contracts;

// Вихідні DTO: HTTP-контракт, який з ЛР 12 читатиме Blazor-клієнт.
// Назви полів у JSON — camelCase (політика System.Text.Json за замовчуванням в ASP.NET Core).
public sealed record OrderResponse(
    string Id,
    string CustomerId,
    DateTimeOffset CreatedAt,
    string Status,
    decimal Total,
    IReadOnlyList<OrderLineResponse> Lines);

public sealed record OrderLineResponse(
    string ProductId,
    string Name,
    decimal Price,
    int Quantity,
    decimal Subtotal);

// GET /api/v1/orders/{id}/total
public sealed record OrderTotalResponse(
    string Id,
    int LinesCount,
    decimal Total,
    string Currency);

// GET /api/v1/orders?page=&pageSize=&search=&status= (додаткове завдання 1)
public sealed record PagedResponse<T>(
    IReadOnlyList<T> Items,
    int Total,
    int Page,
    int PageSize);
