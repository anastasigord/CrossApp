using Core.Domain;

namespace Infrastructure.Persistence;

// Модель зберігання (не доменна сутність): публічні сетери та навігація потрібні EF Core.
public sealed class OrderRow
{
    public string Id { get; set; } = "";
    public string CustomerId { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public OrderStatus Status { get; set; }
    public List<OrderLineRow> Lines { get; set; } = [];
}
