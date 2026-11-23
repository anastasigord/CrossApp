using System.Security.Cryptography;
using Api.Contracts;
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
            .WithSummary("Список замовлень (пагінація, пошук, фільтр за статусом)");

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
    private static Results<Ok<PagedResponse<OrderResponse>>, ValidationProblem> GetList(
        IOrderStore store,
        int page = 1,
        int pageSize = 20,
        string? search = null,
        string? status = null)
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

        if (errors.Count > 0)
            return TypedResults.ValidationProblem(errors);

        IEnumerable<Order> query = store.List();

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

        var filtered = query
            .OrderByDescending(o => o.CreatedAt)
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
    private static Results<Ok<OrderResponse>, NotFound> GetById(string id, IOrderStore store) =>
        store.GetById(id) is { } found
            ? TypedResults.Ok(found.ToResponse())
            : TypedResults.NotFound();

    // GET /api/orders/{id}/total (додатковий маршрут варіанту «Замовлення»)
    private static Results<Ok<OrderTotalResponse>, NotFound> GetTotal(
        string id, IOrderStore store, IConfiguration config) =>
        store.GetById(id) is { } found
            ? TypedResults.Ok(new OrderTotalResponse(
                found.Id, found.Lines.Count, found.Total, config["Orders:Currency"] ?? "UAH"))
            : TypedResults.NotFound();

    // POST /api/orders -> 201 Created + Location
    private static Created<OrderResponse> Create(SaveOrderRequest request, IOrderStore store)
    {
        string id = NewId(store);
        var created = request.ToDomain(id);
        store.Add(created);
        return TypedResults.Created($"/api/orders/{created.Id}", created.ToResponse());
    }

    // PUT /api/orders/{id}: повна заміна стану. Get-only поля не мутуємо —
    // створюємо новий валідний Order з тим самим id. Ідемпотентний: повтор дає той самий стан.
    private static Results<Ok<OrderResponse>, NotFound> Replace(
        string id, SaveOrderRequest request, IOrderStore store)
    {
        if (store.GetById(id) is not { } existing)
            return TypedResults.NotFound();

        existing.EnsureEditable();   // підтверджене/скасоване -> DomainException -> 409

        var replacement = request.ToDomain(existing.Id);
        store.Update(replacement);
        return TypedResults.Ok(replacement.ToResponse());
    }

    // DELETE /api/orders/{id} -> 204 або 404
    private static Results<NoContent, NotFound> Delete(string id, IOrderStore store) =>
        store.Remove(id)
            ? TypedResults.NoContent()
            : TypedResults.NotFound();

    // POST /api/orders/{id}/confirm. Повторне підтвердження -> DomainException -> 409.
    private static Results<Ok<OrderResponse>, NotFound> Confirm(string id, IOrderStore store) =>
        ChangeStatus(id, store, o => o.Confirm());

    // POST /api/orders/{id}/cancel. Повторне скасування -> 409.
    private static Results<Ok<OrderResponse>, NotFound> Cancel(string id, IOrderStore store) =>
        ChangeStatus(id, store, o => o.Cancel());

    // Змінюємо копію, а не спільний екземпляр зі Singleton-сховища
    private static Results<Ok<OrderResponse>, NotFound> ChangeStatus(
        string id, IOrderStore store, Action<Order> change)
    {
        if (store.GetById(id) is not { } existing)
            return TypedResults.NotFound();

        var copy = existing.Clone();
        change(copy);
        store.Update(copy);
        return TypedResults.Ok(copy.ToResponse());
    }

    // Короткий id з 8 hex-символів, як у методичці (наприклад, 8f1c0e2a)
    private static string NewId(IOrderStore store)
    {
        string id;
        do
        {
            id = Convert.ToHexString(RandomNumberGenerator.GetBytes(4)).ToLowerInvariant();
        } while (store.GetById(id) is not null);
        return id;
    }
}