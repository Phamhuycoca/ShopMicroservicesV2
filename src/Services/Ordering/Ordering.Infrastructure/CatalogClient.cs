using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Ordering.Application;
namespace Ordering.Infrastructure;
public sealed class CatalogClient(HttpClient http) : ICatalogClient
{
    public async Task<CatalogProduct?> GetProductAsync(Guid id, CancellationToken ct)
    {
        try
        {
            using var response = await http.GetAsync($"api/catalog/products/{id}?fresh=true", ct);
            if (response.StatusCode == HttpStatusCode.NotFound) return null;
            response.EnsureSuccessStatusCode();
            var p = await response.Content.ReadFromJsonAsync<CatalogProduct>(cancellationToken: ct);
            if (p is null || p.Id != id || string.IsNullOrWhiteSpace(p.Name) ||
                p.Name.Length > 120 || p.Currency != "VND" ||
                p.Price is < 1 or > 1_000_000_000 || decimal.Truncate(p.Price) != p.Price)
                throw new JsonException("Invalid Catalog response.");
            return p;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or NotSupportedException ||
                                   (ex is OperationCanceledException && !ct.IsCancellationRequested))
        { throw new CatalogUnavailableException(ex); }
    }
}
