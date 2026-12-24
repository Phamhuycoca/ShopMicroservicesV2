namespace Ordering.Domain;

public enum OrderStatus { Placed, Cancelled }

public sealed record ResolvedItem(Guid ProductId, string ProductName, decimal UnitPrice, int Quantity);

public sealed class Order
{
    private Order() { } // EF Core

    public Guid Id { get; private set; }
    public Guid CustomerId { get; private set; }
    public int Version { get; private set; }
    public DateTime CreatedUtc { get; private set; }
    public OrderStatus Status { get; private set; }
    public decimal Total { get; private set; }
    public List<OrderLine> Lines { get; private set; } = [];

    public static Order Place(Guid customerId, IReadOnlyCollection<ResolvedItem> items)
    {
        if (customerId == Guid.Empty) throw new ArgumentException("Customer ID required.", nameof(customerId));
        if (items.Count is < 1 or > 20)
            throw new ArgumentException("An order must contain 1 to 20 distinct products.", nameof(items));
        if (items.Select(i => i.ProductId).Distinct().Count() != items.Count)
            throw new ArgumentException("Duplicate products are not allowed.", nameof(items));

        foreach (var item in items)
        {
            if (item.ProductId == Guid.Empty || string.IsNullOrWhiteSpace(item.ProductName) ||
                item.ProductName.Length > 120 || item.Quantity is < 1 or > 99 ||
                item.UnitPrice is < 1 or > 1_000_000_000 || decimal.Truncate(item.UnitPrice) != item.UnitPrice)
                throw new ArgumentException("Invalid resolved order item.", nameof(items));
        }

        var order = new Order
        {
            Id = Guid.NewGuid(),
            CreatedUtc = DateTime.UtcNow,
            Status = OrderStatus.Placed,
            CustomerId = customerId, Version = 1
        };
        order.Lines = items.Select(item => new OrderLine(order.Id, item)).ToList();
        order.Total = order.Lines.Sum(line => line.UnitPrice * line.Quantity);
        return order;
    }

    // No payment or stock side effects in this starter. Repeated cancellation is safe.
    public bool Cancel()
    {
        if (Status == OrderStatus.Cancelled) return false;
        Status = OrderStatus.Cancelled;
        Version++;
        return true;
    }
}

public sealed class OrderLine
{
    private OrderLine() { } // EF Core

    internal OrderLine(Guid orderId, ResolvedItem item)
    {
        Id = Guid.NewGuid();
        OrderId = orderId;
        ProductId = item.ProductId;
        ProductName = item.ProductName;
        UnitPrice = item.UnitPrice;
        Quantity = item.Quantity;
    }

    public Guid Id { get; private set; }
    public Guid OrderId { get; private set; }
    public Guid ProductId { get; private set; }
    public string ProductName { get; private set; } = string.Empty;
    public decimal UnitPrice { get; private set; }
    public int Quantity { get; private set; }
}
