using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
namespace Identity.Infrastructure;

public static class IdentityData
{
    public static IServiceCollection AddIdentityData(this IServiceCollection services, IConfiguration config, IHostEnvironment env)
    {
        var connection = config.GetConnectionString("Database") ?? throw new InvalidOperationException("Database missing.");
        switch (config["Database:Provider"]?.ToLowerInvariant())
        {
            case "sqlite":
                var parsed = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(connection);
                if (!Path.IsPathRooted(parsed.DataSource))
                    parsed.DataSource = Path.Combine(env.ContentRootPath, parsed.DataSource);
                Directory.CreateDirectory(Path.GetDirectoryName(parsed.DataSource)!);
                services.AddDbContext<IdentityDbContext>(o => o.UseSqlite(parsed.ToString()));
                break;
            case "postgresql":
                services.AddDbContext<IdentityDbContext>(o => o.UseNpgsql(connection));
                break;
            default: throw new InvalidOperationException("Database:Provider must be Sqlite or PostgreSql.");
        }
        services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database", tags: ["ready"]);

        services.AddScoped<Identity.Application.IAccountRepository, AccountRepository>();
        services.AddSingleton<Identity.Application.IPasswordService, IdentityPasswordService>();
        services.AddSingleton<Identity.Application.ITokenIssuer, RsaTokenIssuer>();

        return services;
    }

    public static async Task InitializeIdentityAsync(this IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        await db.Database.EnsureCreatedAsync();

        var config = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        var passwords = scope.ServiceProvider.GetRequiredService<Identity.Application.IPasswordService>();
        var email = config["Admin:Email"];
        var password = config["Admin:Password"];
        if (!string.IsNullOrWhiteSpace(email) && !string.IsNullOrWhiteSpace(password))
        {
            var credentials = new Identity.Application.Credentials(email, password);
            if (credentials.Validate().Count > 0) throw new InvalidOperationException("Invalid demo admin configuration.");
            if (!await db.Accounts.AnyAsync(a => a.NormalizedEmail == Identity.Domain.Account.Normalize(email)))
            {
                var admin = new Identity.Domain.Account(email, "Admin");
                admin.SetPasswordHash(passwords.Hash(admin, password));
                db.Accounts.Add(admin);
                await db.SaveChangesAsync();
            }
        }

    }
}

public sealed class DatabaseHealthCheck(IServiceScopeFactory scopes) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        return await db.Database.CanConnectAsync(cancellationToken) ? HealthCheckResult.Healthy() :
            HealthCheckResult.Unhealthy("Identity database unavailable.");
    }
}
