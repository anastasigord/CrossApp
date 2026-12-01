using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Core.Abstractions;
using Core.Domain;

namespace Core.Storage;

// ЛР 10: потокобезпечне. В Api сховище зареєстроване як Singleton,
// і кілька HTTP-запитів можуть звертатися до нього одночасно.
// Dictionary під lock (а не ConcurrentDictionary) зберігає порядок додавання,
// від якого залежать звіти й тести попередніх лабораторних.
public sealed class InMemoryOrderStore(IEnumerable<Order>? seed = null) : IOrderStore
{
    private readonly object _gate = new();

    private readonly Dictionary<string, Order> _items =
        (seed ?? Enumerable.Empty<Order>()).ToDictionary(o => o.Id, StringComparer.OrdinalIgnoreCase);

    public Task<IReadOnlyList<Order>> ListAsync(CancellationToken ct = default) => Task.FromResult(List());

    private IReadOnlyList<Order> List()
    {
        lock (_gate) return _items.Values.ToList();   // копія: перебір поза lock безпечний
    }

    public Task<Order?> GetByIdAsync(string id, CancellationToken ct = default) => Task.FromResult(GetById(id));

    private Order? GetById(string id)
    {
        lock (_gate) return _items.GetValueOrDefault(id);
    }

    public Task AddAsync(Order item, CancellationToken ct = default)
    {
        Add(item);
        return Task.CompletedTask;
    }

    private void Add(Order item)
    {
        ArgumentNullException.ThrowIfNull(item);
        lock (_gate)
        {
            if (_items.ContainsKey(item.Id))
                throw new InvalidOperationException($"Замовлення з id={item.Id} уже існує.");
            _items.Add(item.Id, item);
        }
    }

    public Task UpdateAsync(Order item, CancellationToken ct = default)
    {
        Update(item);
        return Task.CompletedTask;
    }

    private void Update(Order item)
    {
        ArgumentNullException.ThrowIfNull(item);
        lock (_gate)
        {
            if (!_items.ContainsKey(item.Id))
                throw new InvalidOperationException($"Немає замовлення з id={item.Id}.");
            _items[item.Id] = item;
        }
    }

    public Task<bool> RemoveAsync(string id, CancellationToken ct = default) => Task.FromResult(Remove(id));

    private bool Remove(string id)
    {
        lock (_gate) return _items.Remove(id);
    }
}