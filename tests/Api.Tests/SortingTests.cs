using System.Net;
using System.Net.Http.Json;
using CrossApp.Contracts;

namespace Api.Tests;

public class SortingTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact] // сортування виконує сервер
    public async Task List_SortsByTotal_InBothDirections()
    {
        foreach (var price in new[] { 20m, 10m, 30m })
            await _client.PostAsJsonAsync("/api/v1/orders",
                new SaveOrderRequest("C-SORT", null, [new SaveOrderLineRequest("P-1", "Товар", price, 1)]));

        var asc = await _client.GetFromJsonAsync<PagedResponse<OrderResponse>>("/api/v1/orders?search=C-SORT&sort=total&dir=asc");
        var desc = await _client.GetFromJsonAsync<PagedResponse<OrderResponse>>("/api/v1/orders?search=C-SORT&sort=total&dir=desc");

        Assert.Equal([10m, 20m, 30m], asc!.Items.Select(o => o.Total));
        Assert.Equal([30m, 20m, 10m], desc!.Items.Select(o => o.Total));
    }

    [Theory]
    [InlineData("sort=price")]
    [InlineData("dir=up")]
    public async Task List_UnknownSortParameters_Return400(string query)
    {
        var response = await _client.GetAsync("/api/v1/orders?" + query);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
