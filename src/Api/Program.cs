using System.Text.Encodings.Web;
using System.Text.Json;
using Api.Endpoints;
using Api.Errors;
using Api.Validation;
using CrossApp.Contracts;
using FluentValidation;
using Infrastructure;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// ---------- OpenAPI: документ /openapi/v1.json ----------
builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer((document, context, ct) =>
    {
        document.Info.Title = "CrossApp Orders API";
        document.Info.Version = "v1";
        document.Info.Description = "CRUD для домену «Замовлення» (SQLite).";
        return Task.CompletedTask;
    });
});

// ---------- Помилки: формат RFC 9457 + окремий обробник DomainException -> 409 ----------
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();

// Кирилиця у відповідях без \uXXXX (як у файлах ЛР 9)
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    options.SerializerOptions.Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping;
});

// ---------- Валідація (FluentValidation): валідатор без стану -> Singleton ----------
builder.Services.AddSingleton<IValidator<SaveOrderRequest>, SaveOrderRequestValidator>();

// ---------- CORS: потрібен браузерним клієнтам (WASM); InteractiveServer звертається server-to-server ----------
var webOrigin = builder.Configuration["Cors:WebOrigin"] ?? "http://localhost:5090";
builder.Services.AddCors(o => o.AddPolicy("web", p => p.WithOrigins(webOrigin)
    .AllowAnyHeader().AllowAnyMethod()));

// ---------- Сховище: EF Core + SQLite (ЛР 11), DbContext і сховище — Scoped ----------
builder.Services.AddOrderPersistence(
    builder.Configuration.GetConnectionString("AppDb"),
    builder.Environment.ContentRootPath);

builder.Services.AddHealthChecks();

var app = builder.Build();

// Міграції застосовуються при старті (ЛР 14, спосіб «а»): достатньо для одного екземпляра з SQLite
app.Services.MigrateDatabase();

app.UseExceptionHandler();   // виняток -> ProblemDetails без stack trace
app.UseStatusCodePages();    // порожні 404/405/415 -> теж ProblemDetails
app.UseCors("web");          // до маршрутів

// OpenAPI і Scalar лише в Development: у Production не відкриваємо опис усіх маршрутів
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();                 // /openapi/v1.json
    app.MapScalarApiReference();      // /scalar/v1
}

app.MapHealthChecks("/health", new HealthCheckOptions
{
    ResponseWriter = (context, report) => context.Response.WriteAsJsonAsync(
        new { status = report.Status == HealthStatus.Healthy ? "ok" : "unhealthy" })
});

app.MapOrders();

app.Run();

// Для WebApplicationFactory<Program> у tests/Api.Tests
public partial class Program;
