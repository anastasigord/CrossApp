using System.Security.Cryptography;
using Api.Contracts;
using Api.Validation;
using Core.Abstractions;
using Core.Domain;
using CrossApp.Contracts;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Api.Endpoints;

// Маршрути /api/v1/orders. Сховище приходить параметром делегата з DI (IOrderStore),
// а не через статичне поле. Доменна сутність Order назовні не віддається — лише OrderResponse.
public static class OrderEndpoints
{
    public const int MaxPageSize = 100;

    public static IEndpointRouteBuilder MapOrders(this IEndpointRouteBuilder app)
    {
        // ЛР 13, додаткове 3: версія контракту в маршруті. Несумісні зміни підуть у /api/v2,
        // а /api/v1 лишається незмінним, доки ним користуються клієнти (див. README).
        var group = app.MapGroup("/api/v1/orders").WithTags("Orders");

        group.MapGet("/", GetList)
            .WithName("ListOrders")
            .WithSummary("Список замовлень (пагінація, пошук, фільтр, сортування)");

        group.MapGet("/{id}", GetById)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("GetOrder")
            .WithSummary("Замовлення за id");

        group.MapGet("/{id}/total", GetTotal)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("GetOrderTotal")
            .WithSummary("Сума замовлення");

        group.MapPost("/", Create)
            .WithValidation<SaveOrderRequest>()
            .WithName("CreateOrder")
            .WithSummary("Створити замовлення (чернетку)");

        group.MapPut("/{id}", Replace)
            .WithValidation<SaveOrderRequest>()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("ReplaceOrder")
            .WithSummary("Повністю замінити замовлення-чернетку");

        group.MapDelete("/{id}", Delete)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("DeleteOrder")
            .WithSummary("Видалити замовлення")
            // .WithOpenApi() у .NET 10 застарілий (ASPDEPR002) — опис операції через трансформер
            .AddOpenApiOperationTransformer((operation, context, ct) =>
            {
                operation.Description = "Повертає 204 No Content. Після видалення GET того ж id дає 404.";
                return Task.CompletedTask;
            });

        group.MapPost("/{id}/confirm", Confirm)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("ConfirmOrder")
            .WithSummary("Підтвердити замовлення");

        group.MapPost("/{id}/cancel", Cancel)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("CancelOrder")
            .WithSummary("Скасувати замовлення");

        return app;
    }

    // GET /api/v1/orders?page=1&pageSize=20&search=...&status=Draft
    private static async Task<Results<Ok<PagedResponse<OrderResponse>>, ValidationProblem>> GetList(
        IOrderStore store,
        CancellationToken ct,
        int page = 1,
        int pageSize = 20,
        string? search = null,
        string? status = null,
        string? sort = null,
        string? dir = null)
    {
        var errors = new Dictionary<string, string[]>();
        if (page < 1)
            errors["page"] = ["Номер сторінки має бути не менший за 1."];
        if (pageSize is < 1 or > MaxPageSize)
            errors["pageSize"] = [$"Розмір сторінки має бути від 1 до {MaxPageSize}."];

        OrderStatus? statusFilter = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (Enum.TryParse(status, ignoreCase: true, out OrderStatus parsed) && Enum.IsDefined(parsed))
                statusFilter = parsed;
            else
                errors["status"] = ["Допустимі значення: Draft, Confirmed, Cancelled."];
        }

        // Сортування виконує Api: sort=createdAt|total|customer, dir=asc|desc
        Func<Order, IComparable>? sortKey = (sort ?? "createdAt").ToLowerInvariant() switch
        {
            "createdat" => o => o.CreatedAt,
            "total" => o => o.Total,
            "customer" => o => o.CustomerId,
            _ => null
        };
        if (sortKey is null)
            errors["sort"] = ["Допустимі значення: createdAt, total, customer."];

        string direction = (dir ?? "desc").ToLowerInvariant();
        if (direction is not ("asc" or "desc"))
            errors["dir"] = ["Допустимі значення: asc, desc."];

        if (errors.Count > 0)
            return TypedResults.ValidationProblem(errors, title: ValidationFilterExtensions.Title);

        IEnumerable<Order> query = await store.ListAsync(ct);

        if (statusFilter is { } s)
            query = query.Where(o => o.Status == s);

        if (!string.IsNullOrWhiteSpace(search))
        {
            string term = search.Trim();
            query = query.Where(o =>
                o.Id.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                o.CustomerId.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                o.Lines.Any(l => l.Name.Contains(term, StringComparison.OrdinalIgnoreCase)));
        }

        var ordered = direction == "asc" ? query.OrderBy(sortKey!) : query.OrderByDescending(sortKey!);
        var filtered = ordered
            .ThenBy(o => o.Id, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var items = filtered
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(o => o.ToResponse())
            .ToList();

        return TypedResults.Ok(new PagedResponse<OrderResponse>(items, filtered.Count, page, pageSize));
    }

    // GET /api/v1/orders/{id}
    private static async Task<Results<Ok<OrderResponse>, ProblemHttpResult>> GetById(string id, IOrderStore store, CancellationToken ct) =>
        await store.GetByIdAsync(id, ct) is { } found
            ? TypedResults.Ok(found.ToResponse())
            : OrderNotFound(id);

    // GET /api/v1/orders/{id}/total (додатковий маршрут варіанту «Замовлення»)
    private static async Task<Results<Ok<OrderTotalResponse>, ProblemHttpResult>> GetTotal(
        string id, IOrderStore store, IConfiguration config, CancellationToken ct) =>
        await store.GetByIdAsync(id, ct) is { } found
            ? TypedResults.Ok(new OrderTotalResponse(
                found.Id, found.Lines.Count, found.Total, config["Orders:Currency"] ?? "UAH"))
            : OrderNotFound(id);

    // POST /api/v1/orders -> 201 Created + Location
    private static async Task<Created<OrderResponse>> Create(SaveOrderRequest request, IOrderStore store, CancellationToken ct)
    {
        string id = await NewIdAsync(store, ct);
        var created = request.ToDomain(id);
        await store.AddAsync(created, ct);
        return TypedResults.Created($"/api/v1/orders/{created.Id}", created.ToResponse());
    }

    // PUT /api/v1/orders/{id}: повна заміна стану. Get-only поля не мутуємо —
    // створюємо новий валідний Order з тим самим id. Ідемпотентний: повтор дає той самий стан.
    private static async Task<Results<Ok<OrderResponse>, ProblemHttpResult>> Replace(
        string id, SaveOrderRequest request, IOrderStore store, CancellationToken ct)
    {
        if (await store.GetByIdAsync(id, ct) is not { } existing)
            return OrderNotFound(id);

        existing.EnsureEditable();   // підтверджене/скасоване -> DomainException -> 409

        var replacement = request.ToDomain(existing.Id);
        await store.UpdateAsync(replacement, ct);
        return TypedResults.Ok(replacement.ToResponse());
    }

    // DELETE /api/v1/orders/{id} -> 204 або 404
    private static async Task<Results<NoContent, ProblemHttpResult>> Delete(string id, IOrderStore store, CancellationToken ct) =>
        await store.RemoveAsync(id, ct)
            ? TypedResults.NoContent()
            : OrderNotFound(id);

    // POST /api/v1/orders/{id}/confirm. Повторне підтвердження -> DomainException -> 409.
    private static Task<Results<Ok<OrderResponse>, ProblemHttpResult>> Confirm(string id, IOrderStore store, CancellationToken ct) =>
        ChangeStatus(id, store, o => o.Confirm(), ct);

    // POST /api/v1/orders/{id}/cancel. Повторне скасування -> 409.
    private static Task<Results<Ok<OrderResponse>, ProblemHttpResult>> Cancel(string id, IOrderStore store, CancellationToken ct) =>
        ChangeStatus(id, store, o => o.Cancel(), ct);

    // Змінюємо копію, а не спільний екземпляр зі Singleton-сховища
    private static async Task<Results<Ok<OrderResponse>, ProblemHttpResult>> ChangeStatus(
        string id, IOrderStore store, Action<Order> change, CancellationToken ct)
    {
        if (await store.GetByIdAsync(id, ct) is not { } existing)
            return OrderNotFound(id);

        var copy = existing.Clone();
        change(copy);
        await store.UpdateAsync(copy, ct);
        return TypedResults.Ok(copy.ToResponse());
    }

    // 404 у тому самому форматі ProblemDetails, що й 400 та 409
    private static ProblemHttpResult OrderNotFound(string id) =>
        TypedResults.Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: "Замовлення не знайдено.",
            detail: $"Немає замовлення з id={id}.");

    // Короткий id з 8 hex-символів, як у методичці (наприклад, 8f1c0e2a)
    private static async Task<string> NewIdAsync(IOrderStore store, CancellationToken ct)
    {
        string id;
        do
        {
            id = Convert.ToHexString(RandomNumberGenerator.GetBytes(4)).ToLowerInvariant();
        } while (await store.GetByIdAsync(id, ct) is not null);
        return id;
    }
}
