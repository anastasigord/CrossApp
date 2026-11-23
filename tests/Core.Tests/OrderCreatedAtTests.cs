using System;
using Core.Domain;
using Core.Dto;
using Xunit;

namespace Core.Tests;

// ЛР 10: дата створення замовлення і копія для API
public class OrderCreatedAtTests
{
    [Fact] // дата з запиту зберігається і переживає ToDto/FromDto
    public void CreatedAt_RoundTripsThroughDto()
    {
        var at = new DateTimeOffset(2026, 11, 20, 10, 0, 0, TimeSpan.FromHours(2));
        var order = Order.Create("T-100", "C-1", at);
        order.AddLine("P-1", "Кабель", 50m, 1);

        var restored = Order.FromDto(order.ToDto());

        Assert.Equal(at, restored.CreatedAt);
    }

    [Fact] // старий запис без createdAt читається, дата підставляється
    public void FromDto_WithoutCreatedAt_UsesCurrentTime()
    {
        var before = DateTimeOffset.UtcNow;
        var dto = new OrderDto("T-101", "C-1", false, [new OrderLineDto("P-1", "Кабель", 50m, 1)], "Draft");

        var order = Order.FromDto(dto);

        Assert.True(order.CreatedAt >= before);
    }

    [Fact] // копія незалежна: підтвердження копії не змінює оригінал
    public void Clone_IsIndependentCopy()
    {
        var original = Order.Create("T-102", "C-1");
        original.AddLine("P-1", "Кабель", 50m, 1);

        var copy = original.Clone();
        copy.Confirm();

        Assert.Equal(OrderStatus.Draft, original.Status);
        Assert.Equal(OrderStatus.Confirmed, copy.Status);
    }

    [Fact] // замінювати (PUT) можна лише чернетку
    public void EnsureEditable_OnConfirmed_ThrowsDomainException()
    {
        var order = Order.Create("T-103", "C-1");
        order.AddLine("P-1", "Кабель", 50m, 1);
        order.Confirm();

        Assert.Throws<DomainException>(() => order.EnsureEditable());
    }
}