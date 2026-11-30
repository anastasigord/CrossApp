namespace Web.Contracts;

// Відповіді Api (JSON camelCase). Суми обчислює сервер — клієнт їх не перераховує.
public sealed record OrderDto(
    string Id,
    string CustomerId,
    DateTimeOffset CreatedAt,
    string Status,
    decimal Total,
    List<OrderLineDto> Lines);

public sealed record OrderLineDto(string ProductId, string Name, decimal Price, int Quantity, decimal Subtotal);

public sealed record OrderPage(List<OrderDto> Items, int Total, int Page, int PageSize);

public static class OrderStatusText
{
    public static string Of(string status) => status switch
    {
        "Confirmed" => "Підтверджене",
        "Cancelled" => "Скасоване",
        _ => "Чернетка"
    };
}
