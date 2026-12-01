using Core.Abstractions;
using Core.Domain;
using Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure;

// Реалізація IOrderStore на EF Core. Читання — AsNoTracking, запис — SaveChangesAsync.
// CancellationToken доходить до бази: скасований HTTP-запит не виконується далі.
public sealed class EfOrderStore(AppDbContext db) : IOrderStore
{
    public async Task<IReadOnlyList<Order>> ListAsync(CancellationToken ct = default)
    {
        var rows = await WithLines().OrderBy(o => o.Id).ToListAsync(ct);
        return rows.Select(ToDomain).ToList();
    }

    public async Task<Order?> GetByIdAsync(string id, CancellationToken ct = default) =>
        await WithLines().SingleOrDefaultAsync(o => o.Id == id, ct) is { } row
            ? ToDomain(row)
            : null;

    public async Task AddAsync(Order item, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (await db.Orders.AnyAsync(o => o.Id == item.Id, ct))
            throw new InvalidOperationException($"Замовлення з id={item.Id} уже існує.");

        db.Orders.Add(new OrderRow
        {
            Id = item.Id,
            CustomerId = item.CustomerId,
            CreatedAt = item.CreatedAt,
            Status = item.Status,
            Lines = item.Lines.Select(ToRow).ToList()
        });
        await db.SaveChangesAsync(ct);
    }

    public async Task UpdateAsync(Order item, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        var row = await db.Orders.Include(o => o.Lines).SingleOrDefaultAsync(o => o.Id == item.Id, ct)
            ?? throw new InvalidOperationException($"Немає замовлення з id={item.Id}.");

        row.CustomerId = item.CustomerId;
        row.CreatedAt = item.CreatedAt;
        row.Status = item.Status;

        // Рядки замовлення — частина агрегату: замінюються цілком
        db.OrderLines.RemoveRange(row.Lines);
        row.Lines = item.Lines.Select(ToRow).ToList();

        await db.SaveChangesAsync(ct);
    }

    public async Task<bool> RemoveAsync(string id, CancellationToken ct = default)
    {
        var row = await db.Orders.SingleOrDefaultAsync(o => o.Id == id, ct);
        if (row is null)
            return false;

        db.Orders.Remove(row);   // рядки видаляються каскадно
        await db.SaveChangesAsync(ct);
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
