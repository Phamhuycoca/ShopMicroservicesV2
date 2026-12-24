namespace Notifications.Domain;
public sealed class Notification
{
    private Notification() { }
    public Notification(Guid eventId, Guid customerId, Guid orderId, string type, decimal total, string currency, DateTime occurredUtc)
    {
        EventId = eventId; CustomerId = customerId; OrderId = orderId; Type = type;
        Total = total; Currency = currency; OccurredUtc = occurredUtc;
    }
    public Guid EventId { get; private set; }
    public Guid CustomerId { get; private set; }
    public Guid OrderId { get; private set; }
    public string Type { get; private set; } = "";
    public decimal Total { get; private set; }
    public string Currency { get; private set; } = "";
    public DateTime OccurredUtc { get; private set; }
}
