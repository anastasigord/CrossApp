using System.Net.Http.Json;
using CrossApp.Contracts;

namespace Api.Tests;

public class PersistenceTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact] // рядки та статус зберігаються в БД і відновлюються в тому самому порядку
    public async Task ConfirmedOrder_IsRestoredFromDatabase_WithLinesInOrder()
    {
        var client = factory.CreateClient();
        var post = await client.PostAsJsonAsync("/api/v1/orders", new SaveOrderRequest("C-001", null,
        [
            new SaveOrderLineRequest("P-2", "Перший у замовленні", 10.50m, 2),
            new SaveOrderLineRequest("P-1", "Другий у замовленні", 1m, 3)
        ]));
        var created = (await post.Content.ReadFromJsonAsync<OrderResponse>())!;
        await client.PostAsync($"/api/v1/orders/{created.Id}/confirm", null);

        var loaded = await client.GetFromJsonAsync<OrderResponse>($"/api/v1/orders/{created.Id}");

        Assert.Equal("Confirmed", loaded!.Status);
        Assert.Equal(24m, loaded.Total);
        Assert.Equal(["P-2", "P-1"], loaded.Lines.Select(l => l.ProductId));
    }
}
