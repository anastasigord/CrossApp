using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Core.Abstractions;
using Core.Domain;

namespace Core.Storage;

// ЛР 10: усі операції під одним lock — і кеш, і запис файлу.
// Інакше два одночасні POST в Api могли б перезаписати файл один одного.
public sealed class FileOrderStore(string path) : IOrderStore
{
    private readonly object _gate = new();
    private readonly Dictionary<string, Order> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _path = Path.GetFullPath(path);
    private bool _loaded;

    private void EnsureLoaded()
    {
        if (_loaded) return;

        foreach (var order in JsonOrderFile.Load(_path))   // ті самі перевірки, що й у домені
            _cache[order.Id] = order;

        _loaded = true;   // лише після успішного читання
    }

    private void Flush() => JsonOrderFile.Save(_path, _cache.Values);

    public Task<IReadOnlyList<Order>> ListAsync(CancellationToken ct = default) => Task.FromResult(List());

    private IReadOnlyList<Order> List()
    {
        lock (_gate)
        {
            EnsureLoaded();
            return _cache.Values.ToList();
        }
    }

    public Task<Order?> GetByIdAsync(string id, CancellationToken ct = default) => Task.FromResult(GetById(id));

    private Order? GetById(string id)
    {
        lock (_gate)
        {
            EnsureLoaded();
            return _cache.GetValueOrDefault(id);
        }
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
            EnsureLoaded();
            if (_cache.ContainsKey(item.Id))
                throw new InvalidOperationException($"Замовлення з id={item.Id} уже існує.");
            _cache.Add(item.Id, item);
            Flush();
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
            EnsureLoaded();
            if (!_cache.ContainsKey(item.Id))
                throw new InvalidOperationException($"Немає замовлення з id={item.Id}.");
            _cache[item.Id] = item;
            Flush();
        }
    }

    public Task<bool> RemoveAsync(string id, CancellationToken ct = default) => Task.FromResult(Remove(id));

    private bool Remove(string id)
    {
        lock (_gate)
        {
            EnsureLoaded();
            if (!_cache.Remove(id)) return false;
            Flush();
            return true;
        }
    }
}