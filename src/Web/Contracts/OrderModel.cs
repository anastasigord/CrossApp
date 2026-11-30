using System.ComponentModel.DataAnnotations;

namespace Web.Contracts;

// Модель форми. Клієнтські перевірки — лише для зручності: остаточні правила в Api та Core.
// ValidatableType у .NET 10 позначений як експериментальний (ASP0029), але потрібен для перевірки вкладених рядків
#pragma warning disable ASP0029
[Microsoft.Extensions.Validation.ValidatableType]
#pragma warning restore ASP0029
public sealed class OrderModel
{
    [Required(ErrorMessage = "Вкажіть ідентифікатор клієнта.")]
    public string CustomerId { get; set; } = "";

    public DateTimeOffset? CreatedAt { get; set; }

    public List<OrderLineModel> Lines { get; set; } = [new()];
}

public sealed class OrderLineModel
{
    [Required(ErrorMessage = "Вкажіть код товару.")]
    public string ProductId { get; set; } = "";

    [Required(ErrorMessage = "Вкажіть назву товару.")]
    public string Name { get; set; } = "";

    [Range(typeof(decimal), "0", "1000000000", ParseLimitsInInvariantCulture = true,
        ErrorMessage = "Ціна не може бути від'ємною.")]
    public decimal Price { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Кількість має бути більшою за нуль.")]
    public int Quantity { get; set; } = 1;
}
