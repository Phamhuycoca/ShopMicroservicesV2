using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Gateway.Api.Infrastructure;

public sealed class DownstreamHealthCheck(IConfiguration configuration, IHttpClientFactory factory)
    : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var client = factory.CreateClient("readiness");
        foreach (var service in new[] { "identity", "catalog", "ordering", "notifications" })
        {
            var address = configuration[$"ReverseProxy:Clusters:{service}:Destinations:{service}-api:Address"];
            if (!Uri.TryCreate(address, UriKind.Absolute, out var baseUri))
                return HealthCheckResult.Unhealthy($"Missing configuration for {service}.");

            try
            {
                using var response = await client.GetAsync(new Uri(baseUri, "/health/ready"), cancellationToken);
                if (!response.IsSuccessStatusCode)
                    return HealthCheckResult.Unhealthy($"{service} is not ready.");
            }
            catch (HttpRequestException ex)
            {
                return HealthCheckResult.Unhealthy($"{service} is unavailable.", ex);
            }
            catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
            {
                return HealthCheckResult.Unhealthy($"{service} timed out.", ex);
            }
        }
        return HealthCheckResult.Healthy();
    }
}
