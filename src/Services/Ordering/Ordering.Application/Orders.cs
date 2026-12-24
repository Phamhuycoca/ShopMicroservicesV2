using Ordering.Domain;
using Shop.Contracts;
namespace Ordering.Application;

public sealed record OrderItemRequest(Guid ProductId, int Quantity);
public sealed record PlaceOrderRequest(List<OrderItemRequest?>? Items)
{
    public Dictionary<string,string[]> Validate()
    {
        var errors = new Dictionary<string,string[]>();
        if (Items is null || Items.Count is < 1 or > 20) errors["items"] = ["Provide 1..20 distinct products."];
        else if (Items.Any(i => i is null || i.ProductId == Guid.Empty || i.Quantity is < 1 or > 99))
            errors["items"] = ["Valid product ID and quantity 1..99 required."];
        else if (Items.Select(i => i!.ProductId).Distinct().Count() != Items.Count) errors["items"] = ["Duplicate products."];
        return errors;
    }
}
public sealed record OrderLineResponse(Guid ProductId, string ProductName, decimal UnitPrice, int Quantity, decimal Subtotal);
public sealed record OrderResponse(Guid Id, Guid CustomerId, DateTime CreatedUtc, string Status, string Currency, decimal Total, IReadOnlyList<OrderLineResponse> Items)
{
    public static OrderResponse From(Order o) => new(o.Id, o.CustomerId, o.CreatedUtc, o.Status.ToString(), "VND", o.Total,
        o.Lines.Select(l => new OrderLineResponse(l.ProductId,l.ProductName,l.UnitPrice,l.Quantity,l.UnitPrice*l.Quantity)).ToList());
}
public sealed record OrderPage(int Page, int PageSize, int Total, IReadOnlyList<OrderResponse> Items);
public sealed record CatalogProduct(Guid Id, string Name, decimal Price, string Currency, bool IsActive);
public interface ICatalogClient { Task<CatalogProduct?> GetProductAsync(Guid id, CancellationToken ct); }
public interface IOrderRepository
{
    Task<OrderPage> ListAsync(Guid customerId, int page, int size, CancellationToken ct);
    Task<Order?> FindAsync(Guid customerId, Guid id, CancellationToken ct);
    Task AddAsync(Order order, OrderEvent @event, CancellationToken ct);
    Task SaveCancellationAsync(Order order, OrderEvent @event, CancellationToken ct);
}
public sealed class CatalogUnavailableException(Exception inner) : Exception("Catalog unavailable.", inner) { }
public sealed class ProductUnavailableException(Guid productId) : Exception($"Product {productId} does not exist or is inactive.") { }
public sealed class OrderConflictException(Exception inner) : Exception("Order changed; reload and retry.", inner) { }
public sealed class OrderService(IOrderRepository repo, ICatalogClient catalog)
{
    public Task<OrderPage> ListAsync(Guid customerId, int p, int s, CancellationToken ct) => repo.ListAsync(customerId, p, s, ct);
    public async Task<OrderResponse?> GetAsync(Guid customerId, Guid id, CancellationToken ct)
    {
        var order = await repo.FindAsync(customerId, id, ct);
        return order is null ? null : OrderResponse.From(order);
    }
    public async Task<OrderResponse> PlaceAsync(Guid customerId, PlaceOrderRequest request, CancellationToken ct)
    {
        var items = request.Items!.Select(i => i!).ToArray();
        var products = await Task.WhenAll(items.Select(i => catalog.GetProductAsync(i.ProductId, ct)));
        var resolved = new List<ResolvedItem>();
        for (var index = 0; index < items.Length; index++)
        {
            var product = products[index];
            if (product is null || !product.IsActive) throw new ProductUnavailableException(items[index].ProductId);
            resolved.Add(new(product.Id, product.Name, product.Price, items[index].Quantity));
        }
        var order = Order.Place(customerId, resolved);
        await repo.AddAsync(order, NewEvent(order, OrderEvent.Placed), ct);
        return OrderResponse.From(order);
    }
    public async Task<OrderResponse?> CancelAsync(Guid customerId, Guid id, CancellationToken ct)
    {
        var order = await repo.FindAsync(customerId, id, ct);
        if (order is null) return null;
        if (order.Cancel()) await repo.SaveCancellationAsync(order, NewEvent(order, OrderEvent.Cancelled), ct);
        return OrderResponse.From(order);
    }
    private static OrderEvent NewEvent(Order order, string type) =>
        new(Guid.NewGuid(), type, order.Id, order.CustomerId, order.Total, "VND", DateTime.UtcNow);
}
