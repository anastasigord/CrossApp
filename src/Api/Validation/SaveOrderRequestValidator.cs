using CrossApp.Contracts;
using FluentValidation;

namespace Api.Validation;

// Додаткове завдання 2: валідація вхідного DTO на FluentValidation.
// Ключі помилок збігаються з назвами властивостей: CustomerId, Lines, Lines[0].Quantity ...
public sealed class SaveOrderRequestValidator : AbstractValidator<SaveOrderRequest>
{
    public const int MaxLines = 100;

    public SaveOrderRequestValidator()
    {
        RuleFor(x => x.CustomerId)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Ідентифікатор клієнта обов'язковий.")
            .MaximumLength(50).WithMessage("Ідентифікатор клієнта: до 50 символів.");

        RuleFor(x => x.CreatedAt)
            .Must(d => d is null || d <= DateTimeOffset.UtcNow.AddMinutes(5))
            .WithMessage("Дата створення не може бути в майбутньому.");

        // Варіант «Замовлення»: lines не може бути порожнім
        RuleFor(x => x.Lines)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Замовлення має містити хоча б один рядок.")
            .Must(l => l!.Count <= MaxLines).WithMessage($"Замовлення може містити до {MaxLines} рядків.");

        RuleForEach(x => x.Lines)
            .NotNull().WithMessage("Рядок замовлення не може бути порожнім (null).")
            .SetValidator(new SaveOrderLineRequestValidator());
    }
}

public sealed class SaveOrderLineRequestValidator : AbstractValidator<SaveOrderLineRequest>
{
    public SaveOrderLineRequestValidator()
    {
        RuleFor(x => x.ProductId)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Ідентифікатор товару обов'язковий.")
            .MaximumLength(50).WithMessage("Ідентифікатор товару: до 50 символів.");

        RuleFor(x => x.Name)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Назва товару обов'язкова.")
            .MaximumLength(200).WithMessage("Назва товару: до 200 символів.");

        RuleFor(x => x.Price)
            .GreaterThanOrEqualTo(0).WithMessage("Ціна не може бути від'ємною.");

        RuleFor(x => x.Quantity)
            .InclusiveBetween(1, 10_000).WithMessage("Кількість має бути від 1 до 10000.");
    }
}
