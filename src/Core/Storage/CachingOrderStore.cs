using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Core.Abstractions;
using Core.Domain;

namespace Core.Storage;

public sealed class CachingOrderStore(IOrderStore inner) : IOrderStore
{
    private readonly IOrderStore _inner = inner ?? throw new ArgumentNullException(nameof(inner));
    private IReadOnlyList<Order>? _listCache;

    // Лічильник для демонстрації: скільки разів справді звертались до внутрішнього сховища
    public int InnerListCalls { get; private set; }

    public async Task<IReadOnlyList<Order>> ListAsync(CancellationToken ct = default)
    {
        if (_listCache is null)
        {
            _listCache = await _inner.ListAsync(ct);
            InnerListCalls++;
        }
        return _listCache;
    }

    public Task<Order?> GetByIdAsync(string id, CancellationToken ct = default) => _inner.GetByIdAsync(id, ct);

    public async Task AddAsync(Order item, CancellationToken ct = default)
    {
        await _inner.AddAsync(item, ct);
        _listCache = null; // скидання кешу після зміни
    }

    public async Task UpdateAsync(Order item, CancellationToken ct = default)
    {
        await _inner.UpdateAsync(item, ct);
        _listCache = null;
    }

    public async Task<bool> RemoveAsync(string id, CancellationToken ct = default)
    {
        bool removed = await _inner.RemoveAsync(id, ct);
        _listCache = null;
        return removed;
    }
}
