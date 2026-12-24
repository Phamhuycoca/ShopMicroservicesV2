namespace Shop.Contracts;

// Versioned integration contract, not a domain entity.
public sealed record OrderEvent(Guid EventId, string Type, Guid OrderId,
    Guid CustomerId, decimal Total, string Currency, DateTime OccurredUtc)
{
    public const string Placed = "order.placed.v1";
    public const string Cancelled = "order.cancelled.v1";
    public bool IsValid() => EventId != Guid.Empty && OrderId != Guid.Empty &&
        CustomerId != Guid.Empty && Total > 0 && Currency == "VND" &&
        (Type == Placed || Type == Cancelled) && OccurredUtc.Kind == DateTimeKind.Utc;
}
