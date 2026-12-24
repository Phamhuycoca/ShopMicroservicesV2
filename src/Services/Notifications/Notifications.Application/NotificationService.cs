using Notifications.Domain;
using Shop.Contracts;
namespace Notifications.Application;
public sealed record NotificationResponse(Guid EventId, Guid OrderId, string Type, decimal Total, string Currency, DateTime OccurredUtc);
public interface INotificationRepository
{
    Task<bool> TryAddAsync(Notification notification, CancellationToken ct);
    Task<IReadOnlyList<NotificationResponse>> ListAsync(Guid customerId, int page, int size, CancellationToken ct);
}
public sealed class NotificationService(INotificationRepository repo)
{
    public async Task<bool> ReceiveAsync(OrderEvent e, CancellationToken ct)
    {
        if (!e.IsValid()) throw new ArgumentException("Invalid event.");
        // EventId primary key is an inbox deduplication key.
        return await repo.TryAddAsync(new(e.EventId, e.CustomerId, e.OrderId, e.Type, e.Total, e.Currency, e.OccurredUtc), ct);
    }
    public Task<IReadOnlyList<NotificationResponse>> ListAsync(Guid customerId, int page, int size, CancellationToken ct)
        => repo.ListAsync(customerId, page, size, ct);
}
