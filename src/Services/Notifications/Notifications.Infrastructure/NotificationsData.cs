using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
namespace Notifications.Infrastructure;

public static class NotificationsData
{
    public static IServiceCollection AddNotificationsData(this IServiceCollection services, IConfiguration config, IHostEnvironment env)
    {
        var connection = config.GetConnectionString("Database") ?? throw new InvalidOperationException("Database missing.");
        switch (config["Database:Provider"]?.ToLowerInvariant())
        {
            case "sqlite":
                var parsed = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(connection);
                if (!Path.IsPathRooted(parsed.DataSource))
                    parsed.DataSource = Path.Combine(env.ContentRootPath, parsed.DataSource);
                Directory.CreateDirectory(Path.GetDirectoryName(parsed.DataSource)!);
                services.AddDbContext<NotificationsDbContext>(o => o.UseSqlite(parsed.ToString()));
                break;
            case "postgresql":
                services.AddDbContext<NotificationsDbContext>(o => o.UseNpgsql(connection));
                break;
            default: throw new InvalidOperationException("Database:Provider must be Sqlite or PostgreSql.");
        }
        services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database", tags: ["ready"]);

        services.AddScoped<Notifications.Application.INotificationRepository, NotificationRepository>();
        if (config.GetValue<bool>("Messaging:Enabled")) services.AddHostedService<OrderEventConsumer>();

        return services;
    }

    public static async Task InitializeNotificationsAsync(this IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<NotificationsDbContext>();
        await db.Database.EnsureCreatedAsync();

    }
}

public sealed class DatabaseHealthCheck(IServiceScopeFactory scopes) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<NotificationsDbContext>();
        return await db.Database.CanConnectAsync(cancellationToken) ? HealthCheckResult.Healthy() :
            HealthCheckResult.Unhealthy("Notifications database unavailable.");
    }
}
