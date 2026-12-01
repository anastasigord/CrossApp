using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Core.Abstractions;
using Core.Domain;
using Core.Events;

namespace Core.Services;

// sinks необов'язковий: старий виклик new OrderService(store) працює без змін
public sealed class OrderService(IOrderStore store, IEnumerable<INotificationSink>? sinks = null)
{
    private readonly IOrderStore _store = store ?? throw new ArgumentNullException(nameof(store));
    private readonly INotificationSink[] _sinks = sinks?.ToArray() ?? [];

    // event, а не публічне поле: ззовні лише += і -=
    public event EventHandler<OrderChangedEventArgs>? Changed;

    // Єдине місце сповіщення: і подія, і sink-и
    private void OnChanged(Order o, OrderChangeKind kind)
    {
        var args = new OrderChangedEventArgs(o.Id, kind, o.Lines.Count, o.Total);

        Changed?.Invoke(this, args);

        foreach (var sink in _sinks)
            sink.Notify(args);
    }

    public async Task<Order> CreateOrderAsync(string customerId, CancellationToken ct = default)
    {
        var order = Order.Create("NEW-" + Guid.NewGuid().ToString("N")[..8], customerId);
        await _store.AddAsync(order, ct);
        OnChanged(order, OrderChangeKind.OrderCreated); // після зміни, не до
        return order;
    }

    public async Task<Order> AddLineAsync(
        string orderId, string productId, string name, decimal price, int quantity, CancellationToken ct = default)
    {
        var order = await GetOrderAsync(orderId, ct);
        order.AddLine(productId, name, price, quantity); // інваріанти: при винятку сповіщення не буде
        await _store.UpdateAsync(order, ct);
        OnChanged(order, OrderChangeKind.LineAdded);
        return order;
    }

    public async Task<Order> ConfirmOrderAsync(string orderId, CancellationToken ct = default)
    {
        var order = await GetOrderAsync(orderId, ct);
        order.Confirm(); // інваріанти: при винятку сповіщення не буде
        await _store.UpdateAsync(order, ct);
        OnChanged(order, OrderChangeKind.OrderConfirmed);
        return order;
    }

    // Імпорт: токен передається в LoadAsync і перевіряється в циклі.
    // Ідемпотентність: замовлення, яке вже є в сховищі, пропускається.
    public async Task<int> ImportAsync(
        IOrderImporter importer, string path,
        CancellationToken ct = default, IProgress<int>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(importer);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var items = await importer.LoadAsync(path, ct);

        var added = 0;
        var processed = 0;
        foreach (var item in items)
        {
            ct.ThrowIfCancellationRequested();

            if (await _store.GetByIdAsync(item.Id, ct) is null)
            {
                await _store.AddAsync(item, ct);
                OnChanged(item, OrderChangeKind.OrderCreated); // подія для кожного доданого
                added++;
            }

            processed++;
            progress?.Report(processed * 100 / items.Count); // відсотки
        }
        return added;
    }

    // Потоковий імпорт: загальна кількість невідома, тому прогрес = кількість оброблених
    public async Task<int> ImportStreamAsync(
        IOrderImporter importer, string path,
        CancellationToken ct = default, IProgress<int>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(importer);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var added = 0;
        var processed = 0;
        await foreach (var item in importer.StreamAsync(path, ct).WithCancellation(ct))
        {
            if (await _store.GetByIdAsync(item.Id, ct) is null)
            {
                await _store.AddAsync(item, ct);
                OnChanged(item, OrderChangeKind.OrderCreated);
                added++;
            }

            processed++;
            progress?.Report(processed);
        }
        return added;
    }

    public Task<IReadOnlyList<Order>> AllAsync(CancellationToken ct = default) => _store.ListAsync(ct);

    // Нормальна відсутність запису: повертає null
    public Task<Order?> FindAsync(string id, CancellationToken ct = default) => _store.GetByIdAsync(id, ct);

    // Відсутність запису як порушення бізнес-правила
    public async Task<Order> GetOrderAsync(string id, CancellationToken ct = default) =>
        await _store.GetByIdAsync(id, ct) ?? throw new DomainException($"Немає замовлення з id={id}.");

    // Func: критерій пошуку задає той, хто викликає
    public async Task<IReadOnlyList<Order>> FindAllAsync(Func<Order, bool> predicate, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return (await _store.ListAsync(ct)).Where(predicate).ToList();
    }
}
