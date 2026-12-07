using System.Net;
using System.Net.Http.Json;
using System.Text;
using CrossApp.Contracts;
using Microsoft.AspNetCore.Http;

namespace Api.Tests;

// Додаткове завдання 4: інтеграційні тести через WebApplicationFactory.
// Сервер піднімається в пам'яті (без порту), середовище Development, тимчасовий файл SQLite (ApiFactory).
public class OrdersApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    private static SaveOrderRequest ValidRequest(string customerId = "C-001") =>
        new(customerId, null,
        [
            new SaveOrderLineRequest("P-101", "Ноутбук Lenovo IdeaPad", 18500m, 1),
            new SaveOrderLineRequest("P-103", "Бездротова миша", 850m, 2)
        ]);

    private async Task<OrderResponse> CreateAsync(SaveOrderRequest? request = null)
    {
        var response = await _client.PostAsJsonAsync("/api/v1/orders", request ?? ValidRequest());
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<OrderResponse>())!;
    }

    [Fact] // POST дає 201, GET за отриманим Location — 200
    public async Task Post_ReturnsCreated_AndLocationReturnsOk()
    {
        var post = await _client.PostAsJsonAsync("/api/v1/orders", ValidRequest());

        Assert.Equal(HttpStatusCode.Created, post.StatusCode);
        Assert.NotNull(post.Headers.Location);

        var created = await post.Content.ReadFromJsonAsync<OrderResponse>();
        Assert.Equal("Draft", created!.Status);
        Assert.Equal(20200m, created.Total);

        var get = await _client.GetAsync(post.Headers.Location);
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);

        var loaded = await get.Content.ReadFromJsonAsync<OrderResponse>();
        Assert.Equal(created.Id, loaded!.Id);
        Assert.Equal(2, loaded.Lines.Count);
    }

    [Fact] // цикл create-read-update-delete: після DELETE GET дає 404
    public async Task Crud_FullCycle_AfterDeleteGetReturns404()
    {
        var created = await CreateAsync();
        string url = $"/api/v1/orders/{created.Id}";

        var put = await _client.PutAsJsonAsync(url, new SaveOrderRequest("C-002", null,
            [new SaveOrderLineRequest("P-104", "USB-C хаб", 320m, 3)]));
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);

        var updated = await _client.GetFromJsonAsync<OrderResponse>(url);
        Assert.Equal("C-002", updated!.CustomerId);
        Assert.Equal(960m, updated.Total);

        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.DeleteAsync(url)).StatusCode);
    }

    [Fact] // невалідні поля: 400 і словник помилок за назвами полів
    public async Task Post_InvalidFields_Returns400WithErrors()
    {
        var bad = new SaveOrderRequest("", null, [new SaveOrderLineRequest("", "", -5m, 0)]);

        var response = await _client.PostAsJsonAsync("/api/v1/orders", bad);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>();
        Assert.Contains("CustomerId", problem!.Errors.Keys);
        Assert.Contains("Lines[0].ProductId", problem.Errors.Keys);
        Assert.Contains("Lines[0].Name", problem.Errors.Keys);
        Assert.Contains("Lines[0].Price", problem.Errors.Keys);
        Assert.Contains("Lines[0].Quantity", problem.Errors.Keys);
    }

    [Fact] // варіант «Замовлення»: lines не може бути порожнім
    public async Task Post_EmptyLines_Returns400()
    {
        var response = await _client.PostAsJsonAsync("/api/v1/orders", new SaveOrderRequest("C-001", null, []));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>();
        Assert.Contains("Lines", problem!.Errors.Keys);
    }

    [Theory] // порожнє тіло і "quantity":"abc" дають 400, а не 500; без stack trace
    [InlineData("")]
    [InlineData("{\"customerId\":\"C-1\",\"lines\":[{\"productId\":\"P\",\"name\":\"X\",\"price\":1,\"quantity\":\"abc\"}]}")]
    [InlineData("{ це не json")]
    public async Task Post_UnreadableBody_Returns400_WithoutExceptionDetails(string body)
    {
        var content = new StringContent(body, Encoding.UTF8, "application/json");

        var response = await _client.PostAsync("/api/v1/orders", content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        string text = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Exception", text);
        Assert.DoesNotContain(" at ", text);
    }

    [Fact] // повторне підтвердження — порушення бізнес-правила: 409
    public async Task Confirm_Twice_Returns409()
    {
        var created = await CreateAsync();
        string url = $"/api/v1/orders/{created.Id}/confirm";

        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsync(url, null)).StatusCode);

        var second = await _client.PostAsync(url, null);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    [Fact] // підтверджене замовлення не можна замінити через PUT: 409
    public async Task Put_ConfirmedOrder_Returns409()
    {
        var created = await CreateAsync();
        await _client.PostAsync($"/api/v1/orders/{created.Id}/confirm", null);

        var put = await _client.PutAsJsonAsync($"/api/v1/orders/{created.Id}", ValidRequest("C-777"));

        Assert.Equal(HttpStatusCode.Conflict, put.StatusCode);
    }

    [Fact] // GET /api/v1/orders/{id}/total
    public async Task Total_ReturnsSumOfLines()
    {
        var created = await CreateAsync();

        var total = await _client.GetFromJsonAsync<OrderTotalResponse>($"/api/v1/orders/{created.Id}/total");

        Assert.Equal(20200m, total!.Total);
        Assert.Equal(2, total.LinesCount);
        Assert.Equal("UAH", total.Currency);
    }

    [Fact] // неіснуючий id: 404
    public async Task Get_UnknownId_Returns404()
    {
        var response = await _client.GetAsync("/api/v1/orders/no-such-id");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact] // пагінація: { items, total, page, pageSize }
    public async Task List_Pagination_ReturnsPageAndTotal()
    {
        var page = await _client.GetFromJsonAsync<PagedResponse<OrderResponse>>("/api/v1/orders?page=1&pageSize=5");

        Assert.Equal(1, page!.Page);
        Assert.Equal(5, page.PageSize);
        Assert.True(page.Items.Count <= 5);
        Assert.True(page.Total >= page.Items.Count);
    }

    [Fact] // некоректні параметри пагінації: 400
    public async Task List_InvalidPageSize_Returns400()
    {
        var response = await _client.GetAsync("/api/v1/orders?page=0&pageSize=1000");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact] // у Development доступний документ OpenAPI
    public async Task OpenApiDocument_IsAvailable()
    {
        var response = await _client.GetAsync("/openapi/v1.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact] // 404 має тіло ProblemDetails того самого формату, що й 400/409
    public async Task Get_UnknownId_ReturnsProblemDetails()
    {
        var response = await _client.GetAsync("/api/v1/orders/no-such-id");

        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<Microsoft.AspNetCore.Mvc.ProblemDetails>();
        Assert.Equal(404, problem!.Status);
        Assert.Equal("Замовлення не знайдено.", problem.Title);
    }
}
