using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
namespace Catalog.Infrastructure;

public static class CatalogData
{
    public static IServiceCollection AddCatalogData(this IServiceCollection services, IConfiguration config, IHostEnvironment env)
    {
        var connection = config.GetConnectionString("Database") ?? throw new InvalidOperationException("Database missing.");
        switch (config["Database:Provider"]?.ToLowerInvariant())
        {
            case "sqlite":
                var parsed = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(connection);
                if (!Path.IsPathRooted(parsed.DataSource))
                    parsed.DataSource = Path.Combine(env.ContentRootPath, parsed.DataSource);
                Directory.CreateDirectory(Path.GetDirectoryName(parsed.DataSource)!);
                services.AddDbContext<CatalogDbContext>(o => o.UseSqlite(parsed.ToString()));
                break;
            case "postgresql":
                services.AddDbContext<CatalogDbContext>(o => o.UseNpgsql(connection));
                break;
            default: throw new InvalidOperationException("Database:Provider must be Sqlite or PostgreSql.");
        }
        services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database", tags: ["ready"]);

        services.AddScoped<Catalog.Application.IProductRepository, ProductRepository>();
        services.AddScoped<Catalog.Application.IProductCache, DistributedProductCache>();
        if (string.Equals(config["Cache:Provider"], "Redis", StringComparison.OrdinalIgnoreCase))
            services.AddStackExchangeRedisCache(o =>
            {
                o.Configuration = config["Cache:Connection"] ?? throw new InvalidOperationException("Cache:Connection missing.");
                o.InstanceName = "shop:catalog:";
            });
        else if (string.Equals(config["Cache:Provider"], "Memory", StringComparison.OrdinalIgnoreCase))
            services.AddDistributedMemoryCache();
        else throw new InvalidOperationException("Cache:Provider must be Redis or Memory.");

        return services;
    }

    public static async Task InitializeCatalogAsync(this IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
        await db.Database.EnsureCreatedAsync();

        if (!await db.Products.AnyAsync())
        {
            db.Products.AddRange(
                new Catalog.Domain.Product("Bàn phím cơ", "Bàn phím có dây", 890000m, id: Guid.Parse("11111111-1111-1111-1111-111111111111")),
                new Catalog.Domain.Product("Chuột không dây", "Chuột làm việc", 350000m, id: Guid.Parse("22222222-2222-2222-2222-222222222222")));
            await db.SaveChangesAsync();
        }

    }
}

public sealed class DatabaseHealthCheck(IServiceScopeFactory scopes) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
        return await db.Database.CanConnectAsync(cancellationToken) ? HealthCheckResult.Healthy() :
            HealthCheckResult.Unhealthy("Catalog database unavailable.");
    }
}
