using System.Text.Encodings.Web;
using Api.Contracts;
using Api.Endpoints;
using Api.Errors;
using Api.Validation;
using Core;
using Core.Abstractions;
using Core.Configuration;
using Core.Storage;
using FluentValidation;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// ---------- OpenAPI: документ /openapi/v1.json ----------
builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer((document, context, ct) =>
    {
        document.Info.Title = "CrossApp Orders API";
        document.Info.Version = "v1";
        document.Info.Description = "ЛР 10: CRUD над Core для домену «Замовлення».";
        return Task.CompletedTask;
    });
});

// ---------- Помилки: формат RFC 9457 + окремий обробник DomainException -> 409 ----------
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();

// Кирилиця у відповідях без \uXXXX (як у файлах ЛР 9)
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping);

// ---------- Валідація (FluentValidation): валідатор без стану -> Singleton ----------
builder.Services.AddSingleton<IValidator<SaveOrderRequest>, SaveOrderRequestValidator>();

// ---------- Сховище: Singleton, бо дані мають жити між запитами ----------
// InMemoryOrderStore і FileOrderStore потокобезпечні (lock).
// На ЛР 11 тут з'явиться EF Core + SQLite (Scoped), маршрути й DTO не зміняться.
builder.Services.AddSingleton<IOrderStore>(sp =>
{
    var config = sp.GetRequiredService<IConfiguration>();
    string provider = config["Storage:Provider"] ?? "Memory";

    if (provider.Equals("File", StringComparison.OrdinalIgnoreCase))
    {
        var storage = config.GetSection("Storage").Get<StorageOptions>() ?? new StorageOptions();
        return new FileOrderStore(storage.ResolveFullPath(AppContext.BaseDirectory));
    }

    return new InMemoryOrderStore(SampleData.Orders());
});

var app = builder.Build();

app.UseExceptionHandler();   // виняток -> ProblemDetails без stack trace
app.UseStatusCodePages();    // порожні 404/405/415 -> теж ProblemDetails

// OpenAPI і Scalar лише в Development: у Production не відкриваємо опис усіх маршрутів
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();                 // /openapi/v1.json
    app.MapScalarApiReference();      // /scalar/v1
}

app.MapGet("/health", () => TypedResults.Ok(new { status = "ok" }))
    .WithTags("Health");

app.MapOrders();

app.Run();

// Для WebApplicationFactory<Program> у tests/Api.Tests
public partial class Program;