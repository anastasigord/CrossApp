using System.Threading.Tasks;
using System;
using System.Collections.Generic;
using Core.Events;
using Core.Services;
using Core.Storage;
using Xunit;

namespace Core.Tests;

public class OrderServiceTests
{
    [Fact] // 1) інваріант: відмова і незмінний стан
    public async Task AddLine_WithNegativeQuantity_Throws_AndKeepsState()
    {
        var store = new InMemoryOrderStore();
        var service = new OrderService(store);
        var order = await service.CreateOrderAsync("C-1");
        await service.AddLineAsync(order.Id, "P-1", "Кабель", 10m, 2);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => service.AddLineAsync(order.Id, "P-2", "Гвинт", 5m, -5));

        Assert.Single((await store.GetByIdAsync(order.Id))!.Lines);
    }

    [Fact] // 2) подія як спосіб перевірки
    public async Task CreateOrder_RaisesChangedExactlyOnce()
    {
        var service = new OrderService(new InMemoryOrderStore());
        var events = new List<OrderChangedEventArgs>();
        service.Changed += (_, e) => events.Add(e);

        await service.CreateOrderAsync("C-1");

        Assert.Single(events);
        Assert.Equal(OrderChangeKind.OrderCreated, events[0].Kind);
    }

    [Fact] // 3) операція, що впала на інваріанті, події не створює
    public async Task FailedOperation_DoesNotRaiseChanged()
    {
        var service = new OrderService(new InMemoryOrderStore());
        var order = await service.CreateOrderAsync("C-1");
        var events = new List<OrderChangedEventArgs>();
        service.Changed += (_, e) => events.Add(e);

        await Assert.ThrowsAsync<DomainException>(() => service.ConfirmOrderAsync(order.Id));

        Assert.Empty(events);
    }

    [Fact] // 4) бізнес-правило: порожнє замовлення не підтверджується
    public async Task ConfirmOrder_WhenEmpty_ThrowsDomainException()
    {
        var service = new OrderService(new InMemoryOrderStore());
        var order = await service.CreateOrderAsync("C-1");

        await Assert.ThrowsAsync<DomainException>(() => service.ConfirmOrderAsync(order.Id));
    }

    [Fact] // 5) бізнес-правило: підтверджене замовлення не змінюється
    public async Task AddLine_ToConfirmedOrder_ThrowsDomainException()
    {
        var service = new OrderService(new InMemoryOrderStore());
        var order = await service.CreateOrderAsync("C-1");
        await service.AddLineAsync(order.Id, "P-1", "Кабель", 10m, 1);
        await service.ConfirmOrderAsync(order.Id);

        await Assert.ThrowsAsync<DomainException>(
            () => service.AddLineAsync(order.Id, "P-2", "Гвинт", 5m, 1));
    }

    [Fact] // 6) сума замовлення після додавання рядків
    public async Task Total_AfterAddingLines_IsSumOfSubtotals()
    {
        var service = new OrderService(new InMemoryOrderStore());
        var order = await service.CreateOrderAsync("C-1");

        await service.AddLineAsync(order.Id, "P-1", "Кабель", 10m, 3);    // 30
        await service.AddLineAsync(order.Id, "P-2", "Гвинт", 2.5m, 4);    // 10

        Assert.Equal(40m, (await service.GetOrderAsync(order.Id)).Total);
    }
}