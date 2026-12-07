using Core.Domain;
using CrossApp.Contracts;

namespace Api.Contracts;

// Перетворення домен <-> контракт API. Назва ToResponse, а не ToDto:
// у Order уже є метод ToDto() (формат файлу з Core.Dto), і він має пріоритет над розширенням.
public static class OrderMapping
{
    public static OrderResponse ToResponse(this Order order) =>
        new(
            order.Id,
            order.CustomerId,
            order.CreatedAt,
            order.Status.ToString(),
            order.Total,
            order.Lines
                .Select(l => new OrderLineResponse(l.ProductId, l.Name, l.Price, l.Quantity, l.Subtotal))
                .ToList());

    // Нова чернетка з даних запиту. Інваріанти ще раз перевіряє сам домен
    // (Order.Create / AddLine), валідатор лише не пускає сюди некоректні дані.
    public static Order ToDomain(this SaveOrderRequest request, string id)
    {
        var order = Order.Create(id, request.CustomerId, request.CreatedAt);
        foreach (var line in request.Lines ?? [])
            order.AddLine(line.ProductId, line.Name, line.Price, line.Quantity);
        return order;
    }
}
