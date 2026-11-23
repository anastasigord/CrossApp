using System;
using System.Collections.Generic;
using System.Linq;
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

    public IReadOnlyList<Order> List()
    {
        lock (_gate) return _items.Values.ToList();   // копія: перебір поза lock безпечний
    }

    public Order? GetById(string id)
    {
        lock (_gate) return _items.GetValueOrDefault(id);
    }

    public void Add(Order item)
    {
        ArgumentNullException.ThrowIfNull(item);
        lock (_gate)
        {
            if (_items.ContainsKey(item.Id))
                throw new InvalidOperationException($"Замовлення з id={item.Id} уже існує.");
            _items.Add(item.Id, item);
        }
    }

    public void Update(Order item)
    {
        ArgumentNullException.ThrowIfNull(item);
        lock (_gate)
        {
            if (!_items.ContainsKey(item.Id))
                throw new InvalidOperationException($"Немає замовлення з id={item.Id}.");
            _items[item.Id] = item;
        }
    }

    public bool Remove(string id)
    {
        lock (_gate) return _items.Remove(id);
    }
}