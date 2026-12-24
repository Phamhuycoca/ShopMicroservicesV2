using Catalog.Domain;
namespace Catalog.Application;

public sealed record ProductRequest(string? Name, string? Description, decimal Price, bool IsActive = true)
{
    public Dictionary<string, string[]> Validate()
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(Name) || Name.Trim().Length > 120)
            errors["name"] = ["Name is required (max 120 characters)."];
        if (Description?.Trim().Length > 1000) errors["description"] = ["Max 1000 characters."];
        if (!Product.IsValidPrice(Price)) errors["price"] = ["Whole VND amount 1..1000000000 required."];
        return errors;
    }
}
public sealed record ProductResponse(Guid Id, string Name, string? Description, decimal Price, string Currency, bool IsActive)
{
    public static ProductResponse From(Product p) => new(p.Id, p.Name, p.Description, p.Price, "VND", p.IsActive);
}
public sealed record ProductPage(int Page, int PageSize, int Total, IReadOnlyList<ProductResponse> Items);
public interface IProductRepository
{
    Task<ProductPage> ListAsync(int page, int size, bool? active, CancellationToken ct);
    Task<Product?> GetAsync(Guid id, CancellationToken ct);
    Task AddAsync(Product product, CancellationToken ct);
    Task SaveAsync(CancellationToken ct);
    Task DeleteAsync(Product product, CancellationToken ct);
}
public interface IProductCache
{
    Task<ProductResponse?> GetAsync(Guid id, CancellationToken ct);
    Task PutAsync(ProductResponse product, CancellationToken ct);
    Task InvalidateAsync(Guid id, CancellationToken ct);
}
public sealed class ProductService(IProductRepository repo, IProductCache cache)
{
    public Task<ProductPage> ListAsync(int page, int size, bool? active, CancellationToken ct) =>
        repo.ListAsync(page, size, active, ct);
    public async Task<ProductResponse?> GetAsync(Guid id, bool fresh, CancellationToken ct)
    {
        if (!fresh && await cache.GetAsync(id, ct) is { } cached) return cached;
        var product = await repo.GetAsync(id, ct);
        if (product is null) return null;
        var result = ProductResponse.From(product);
        if (!fresh) await cache.PutAsync(result, ct);
        return result;
    }
    public async Task<ProductResponse> CreateAsync(ProductRequest request, CancellationToken ct)
    {
        var product = new Product(request.Name!, request.Description, request.Price, request.IsActive);
        await repo.AddAsync(product, ct);
        return ProductResponse.From(product);
    }
    public async Task<ProductResponse?> UpdateAsync(Guid id, ProductRequest request, CancellationToken ct)
    {
        var product = await repo.GetAsync(id, ct);
        if (product is null) return null;
        product.Update(request.Name!, request.Description, request.Price, request.IsActive);
        await repo.SaveAsync(ct);
        await cache.InvalidateAsync(id, ct);
        return ProductResponse.From(product);
    }
    public async Task<bool> DeleteAsync(Guid id, CancellationToken ct)
    {
        var product = await repo.GetAsync(id, ct);
        if (product is null) return false;
        await repo.DeleteAsync(product, ct);
        await cache.InvalidateAsync(id, ct);
        return true;
    }
}
