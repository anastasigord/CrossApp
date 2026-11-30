using Core.Abstractions;
using Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Infrastructure;

public static class DependencyInjection
{
    public const string DefaultConnectionString = "Data Source=data/app.db";

    // DbContext і сховище — Scoped: окремий екземпляр на кожен HTTP-запит
    public static IServiceCollection AddOrderPersistence(
        this IServiceCollection services, string? connectionString, string contentRoot)
    {
        string resolved = ResolveConnectionString(connectionString, contentRoot);
        services.AddDbContext<AppDbContext>(o => o.UseSqlite(resolved));
        services.AddScoped<IOrderStore, EfOrderStore>();
        return services;
    }

    // Відносний шлях до файлу БД відраховується від каталогу застосунку, а не від cwd
    public static string ResolveConnectionString(string? raw, string contentRoot)
    {
        var builder = new SqliteConnectionStringBuilder(
            string.IsNullOrWhiteSpace(raw) ? DefaultConnectionString : raw);

        string full = Path.GetFullPath(Path.Combine(contentRoot, builder.DataSource));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        builder.DataSource = full;

        return builder.ConnectionString;
    }

    public static void MigrateDatabase(this IServiceProvider services)
    {
        using var scope = services.CreateScope();
        scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.Migrate();
    }
}
