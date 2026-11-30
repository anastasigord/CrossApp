using Core.Abstractions;
using Core.Domain;
using Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure;

// Реалізація IOrderStore на EF Core. Читання — AsNoTracking, запис — SaveChanges.
// Синхронні виклики — свідоме спрощення: контракт IOrderStore не змінюється.
public sealed class EfOrderStore(AppDbContext db) : IOrderStore
{
    public IReadOnlyList<Order> List() =>
        WithLines()
            .OrderBy(o => o.Id)
            .AsEnumerable()
            .Select(ToDomain)
            .ToList();

    public Order? GetById(string id) =>
        WithLines().SingleOrDefault(o => o.Id == id) is { } row
            ? ToDomain(row)
            : null;

    public void Add(Order item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (db.Orders.Any(o => o.Id == item.Id))
            throw new InvalidOperationException($"Замовлення з id={item.Id} уже існує.");

        db.Orders.Add(new OrderRow
        {
            Id = item.Id,
            CustomerId = item.CustomerId,
            CreatedAt = item.CreatedAt,
            Status = item.Status,
            Lines = item.Lines.Select(ToRow).ToList()
        });
        db.SaveChanges();
    }

    public void Update(Order item)
    {
        ArgumentNullException.ThrowIfNull(item);
        var row = db.Orders.Include(o => o.Lines).SingleOrDefault(o => o.Id == item.Id)
            ?? throw new InvalidOperationException($"Немає замовлення з id={item.Id}.");

        row.CustomerId = item.CustomerId;
        row.CreatedAt = item.CreatedAt;
        row.Status = item.Status;

        // Рядки замовлення — частина агрегату: замінюються цілком
        db.OrderLines.RemoveRange(row.Lines);
        row.Lines = item.Lines.Select(ToRow).ToList();

        db.SaveChanges();
    }

    public bool Remove(string id)
    {
        var row = db.Orders.SingleOrDefault(o => o.Id == id);
        if (row is null)
            return false;

        db.Orders.Remove(row);   // рядки видаляються каскадно
        db.SaveChanges();
        return true;
    }

    private IQueryable<OrderRow> WithLines() =>
        db.Orders.AsNoTracking().Include(o => o.Lines.OrderBy(l => l.Id));

    // Row -> домен лише через фабричний метод і доменні операції: інваріанти перевіряються знову
    private static Order ToDomain(OrderRow row)
    {
        var order = Order.Create(row.Id, row.CustomerId, row.CreatedAt);
        foreach (var line in row.Lines)
            order.AddLine(line.ProductId, line.Name, line.Price, line.Quantity);

        if (row.Status == OrderStatus.Confirmed)
            order.Confirm();
        else if (row.Status == OrderStatus.Cancelled)
            order.Cancel();

        return order;
    }

    private static OrderLineRow ToRow(OrderLine line) => new()
    {
        ProductId = line.ProductId,
        Name = line.Name,
        Price = line.Price,
        Quantity = line.Quantity
    };
}
