using System.Net;
using System.Text.Json;
using CrossApp.Contracts;
using Web.Contracts;

namespace Web.Services;

// Єдине місце, де Web знає маршрути Api й розбирає помилки
public sealed class OrdersApiClient(HttpClient http)
{
    private const string Unavailable = "Api недоступний. Перевірте, чи запущено src/Api.";

    public Task<ApiResponse<PagedResponse<OrderResponse>>> ListAsync(
        int page, int pageSize, string? search, string? status, string sort, string dir,
        CancellationToken ct = default)
    {
        var url = $"api/v1/orders?page={page}&pageSize={pageSize}&sort={sort}&dir={dir}";
        if (!string.IsNullOrWhiteSpace(search))
            url += $"&search={Uri.EscapeDataString(search)}";
        if (!string.IsNullOrWhiteSpace(status))
            url += $"&status={Uri.EscapeDataString(status)}";
        return GetAsync<PagedResponse<OrderResponse>>(url, ct);
    }

    public Task<ApiResponse<OrderResponse>> FindAsync(string id, CancellationToken ct = default) =>
        GetAsync<OrderResponse>($"api/v1/orders/{Uri.EscapeDataString(id)}", ct);

    public Task<ApiResult> CreateAsync(OrderModel model, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Post, "api/v1/orders", model, ct);

    public Task<ApiResult> UpdateAsync(string id, OrderModel model, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Put, $"api/v1/orders/{Uri.EscapeDataString(id)}", model, ct);

    public Task<ApiResult> ConfirmAsync(string id, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Post, $"api/v1/orders/{Uri.EscapeDataString(id)}/confirm", null, ct);

    public Task<ApiResult> CancelAsync(string id, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Post, $"api/v1/orders/{Uri.EscapeDataString(id)}/cancel", null, ct);

    public Task<ApiResult> DeleteAsync(string id, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Delete, $"api/v1/orders/{Uri.EscapeDataString(id)}", null, ct);

    private async Task<ApiResponse<T>> GetAsync<T>(string url, CancellationToken ct) where T : class
    {
        try
        {
            using var response = await http.GetAsync(url, ct);
            if (response.IsSuccessStatusCode)
                return new(await response.Content.ReadFromJsonAsync<T>(ct));
            if (response.StatusCode == HttpStatusCode.NotFound)
                return new(null, "Замовлення не знайдено — можливо, його вже видалили.");

            var problem = await ReadProblemAsync(response, ct);
            return new(null, problem?.Title ?? $"Сервер повернув {(int)response.StatusCode}.");
        }
        catch (Exception ex) when (IsUnavailable(ex, ct))
        {
            return new(null, Unavailable);
        }
    }

    private async Task<ApiResult> SendAsync(HttpMethod method, string url, OrderModel? model, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(method, url);
            if (model is not null)
                request.Content = JsonContent.Create(ToRequest(model));

            using var response = await http.SendAsync(request, ct);
            if (response.IsSuccessStatusCode)
                return new ApiResult(true);

            var problem = await ReadProblemAsync(response, ct);
            return response.StatusCode switch
            {
                HttpStatusCode.NotFound =>
                    new(false, problem?.Detail ?? "Замовлення не знайдено — можливо, його вже видалили."),
                HttpStatusCode.BadRequest =>
                    new(false, problem?.Title ?? "Дані не пройшли перевірку.", problem?.Errors),
                HttpStatusCode.Conflict =>
                    new(false, problem?.Detail ?? "Дію заборонено бізнес-правилом."),
                _ => new(false, $"Сервер повернув {(int)response.StatusCode}.")
            };
        }
        catch (Exception ex) when (IsUnavailable(ex, ct))
        {
            return new ApiResult(false, Unavailable);
        }
    }

    private static SaveOrderRequest ToRequest(OrderModel model) =>
        new(model.CustomerId, model.CreatedAt,
            model.Lines.Select(l => new SaveOrderLineRequest(l.ProductId, l.Name, l.Price, l.Quantity)).ToList());

    // Мережева помилка або таймаут (але не скасування самим викликачем)
    private static bool IsUnavailable(Exception ex, CancellationToken ct) =>
        ex is HttpRequestException || (ex is TaskCanceledException && !ct.IsCancellationRequested);

    private static async Task<ProblemResponse?> ReadProblemAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<ProblemResponse>(ct);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            return null;
        }
    }
}
