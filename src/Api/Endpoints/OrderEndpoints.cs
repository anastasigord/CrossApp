using System.Security.Cryptography;
using Api.Contracts;
using Shared.Contracts;
using Api.Validation;
using Core.Abstractions;
using Core.Domain;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Api.Endpoints;

// Маршрути /api/orders. Сховище приходить параметром делегата з DI (IOrderStore),
// а не через статичне поле. Доменна сутність Order назовні не віддається — лише OrderResponse.
public static class OrderEndpoints
{
    public const int MaxPageSize = 100;

    public static IEndpointRouteBuilder MapOrders(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/orders").WithTags("Orders");

        group.MapGet("/", GetList)
            .WithName("ListOrders")
            .WithSummary("Список замовлень (пагінація, пошук, фільтр, сортування)");

        group.MapGet("/{id}", GetById)
            .WithName("GetOrder")
            .WithSummary("Замовлення за id");

        group.MapGet("/{id}/total", GetTotal)
            .WithName("GetOrderTotal")
            .WithSummary("Сума замовлення");

        group.MapPost("/", Create)
            .WithValidation<SaveOrderRequest>()
            .WithName("CreateOrder")
            .WithSummary("Створити замовлення (чернетку)");

        group.MapPut("/{id}", Replace)
            .WithValidation<SaveOrderRequest>()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("ReplaceOrder")
            .WithSummary("Повністю замінити замовлення-чернетку");

        group.MapDelete("/{id}", Delete)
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
            .WithName("ConfirmOrder")
            .WithSummary("Підтвердити замовлення");

        group.MapPost("/{id}/cancel", Cancel)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("CancelOrder")
            .WithSummary("Скасувати замовлення");

        return app;
    }

    // GET /api/orders?page=1&pageSize=20&search=...&status=Draft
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
            return TypedResults.ValidationProblem(errors);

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

    // GET /api/orders/{id}
    private static async Task<Results<Ok<OrderResponse>, NotFound>> GetById(string id, IOrderStore store, CancellationToken ct) =>
        await store.GetByIdAsync(id, ct) is { } found
            ? TypedResults.Ok(found.ToResponse())
            : TypedResults.NotFound();

    // GET /api/orders/{id}/total (додатковий маршрут варіанту «Замовлення»)
    private static async Task<Results<Ok<OrderTotalResponse>, NotFound>> GetTotal(
        string id, IOrderStore store, IConfiguration config, CancellationToken ct) =>
        await store.GetByIdAsync(id, ct) is { } found
            ? TypedResults.Ok(new OrderTotalResponse(
                found.Id, found.Lines.Count, found.Total, config["Orders:Currency"] ?? "UAH"))
            : TypedResults.NotFound();

    // POST /api/orders -> 201 Created + Location
    private static async Task<Created<OrderResponse>> Create(SaveOrderRequest request, IOrderStore store, CancellationToken ct)
    {
        string id = await NewIdAsync(store, ct);
        var created = request.ToDomain(id);
        await store.AddAsync(created, ct);
        return TypedResults.Created($"/api/orders/{created.Id}", created.ToResponse());
    }

    // PUT /api/orders/{id}: повна заміна стану. Get-only поля не мутуємо —
    // створюємо новий валідний Order з тим самим id. Ідемпотентний: повтор дає той самий стан.
    private static async Task<Results<Ok<OrderResponse>, NotFound>> Replace(
        string id, SaveOrderRequest request, IOrderStore store, CancellationToken ct)
    {
        if (await store.GetByIdAsync(id, ct) is not { } existing)
            return TypedResults.NotFound();

        existing.EnsureEditable();   // підтверджене/скасоване -> DomainException -> 409

        var replacement = request.ToDomain(existing.Id);
        await store.UpdateAsync(replacement, ct);
        return TypedResults.Ok(replacement.ToResponse());
    }

    // DELETE /api/orders/{id} -> 204 або 404
    private static async Task<Results<NoContent, NotFound>> Delete(string id, IOrderStore store, CancellationToken ct) =>
        await store.RemoveAsync(id, ct)
            ? TypedResults.NoContent()
            : TypedResults.NotFound();

    // POST /api/orders/{id}/confirm. Повторне підтвердження -> DomainException -> 409.
    private static Task<Results<Ok<OrderResponse>, NotFound>> Confirm(string id, IOrderStore store, CancellationToken ct) =>
        ChangeStatus(id, store, o => o.Confirm(), ct);

    // POST /api/orders/{id}/cancel. Повторне скасування -> 409.
    private static Task<Results<Ok<OrderResponse>, NotFound>> Cancel(string id, IOrderStore store, CancellationToken ct) =>
        ChangeStatus(id, store, o => o.Cancel(), ct);

    // Змінюємо копію, а не спільний екземпляр зі Singleton-сховища
    private static async Task<Results<Ok<OrderResponse>, NotFound>> ChangeStatus(
        string id, IOrderStore store, Action<Order> change, CancellationToken ct)
    {
        if (await store.GetByIdAsync(id, ct) is not { } existing)
            return TypedResults.NotFound();

        var copy = existing.Clone();
        change(copy);
        await store.UpdateAsync(copy, ct);
        return TypedResults.Ok(copy.ToResponse());
    }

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