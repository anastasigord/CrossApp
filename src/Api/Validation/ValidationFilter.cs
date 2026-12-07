using FluentValidation;

namespace Api.Validation;

// Endpoint filter: виконується до обробника маршруту.
// Помилки валідації -> 400 ValidationProblemDetails (RFC 9457) зі словником "поле -> повідомлення".
public sealed class ValidationFilter<T>(IValidator<T> validator) : IEndpointFilter where T : class
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var request = context.Arguments.OfType<T>().FirstOrDefault();
        if (request is null)
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["body"] = ["Тіло запиту обов'язкове."]
            }, title: ValidationFilterExtensions.Title);

        var result = await validator.ValidateAsync(request, context.HttpContext.RequestAborted);
        if (result.IsValid)
            return await next(context);

        var errors = result.Errors
            .GroupBy(e => e.PropertyName)
            .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).Distinct().ToArray());

        return TypedResults.ValidationProblem(errors, title: ValidationFilterExtensions.Title);
    }
}

public static class ValidationFilterExtensions
{
    public const string Title = "Дані не пройшли перевірку.";

    // Підключає фільтр і додає відповідь 400 у документ OpenAPI
    public static RouteHandlerBuilder WithValidation<T>(this RouteHandlerBuilder builder) where T : class =>
        builder
            .AddEndpointFilter<ValidationFilter<T>>()
            .ProducesValidationProblem();
}
