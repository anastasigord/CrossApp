namespace CrossApp.Contracts;

// Вхідний DTO для POST і PUT. Без Id і Status: id видає сервер,
// статус змінюють лише окремі дії /confirm і /cancel.
// createdAt необов'язковий: якщо не передано, береться поточний час (UTC).
// Lines nullable, щоб відсутнє поле давало 400 з нашим повідомленням, а не помилку розбору.
public sealed record SaveOrderRequest(
    string CustomerId,
    DateTimeOffset? CreatedAt,
    IReadOnlyList<SaveOrderLineRequest>? Lines);

public sealed record SaveOrderLineRequest(
    string ProductId,
    string Name,
    decimal Price,
    int Quantity);
