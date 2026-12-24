using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Notifications.Application;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Shop.Contracts;
using Shop.Messaging;
namespace Notifications.Infrastructure;

public sealed class OrderEventConsumer(IServiceScopeFactory scopes, IConfiguration config, ILogger<OrderEventConsumer> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var connection = await RabbitTopology.Factory(config).CreateConnectionAsync(ct);
                await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
                await RabbitTopology.DeclareAsync(channel, ct);
                await channel.BasicQosAsync(0, 1, false, ct);
                var consumer = new AsyncEventingBasicConsumer(channel);
                var cancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                consumer.UnregisteredAsync += (_, _) => { cancelled.TrySetResult(true); return Task.CompletedTask; };
                consumer.ReceivedAsync += async (_, args) =>
                {
                    OrderEvent? e;
                    try { e = JsonSerializer.Deserialize<OrderEvent>(args.Body.Span); }
                    catch (JsonException)
                    { await channel.BasicNackAsync(args.DeliveryTag, false, false, ct); return; }
                    if (e is null || !e.IsValid() || e.Type != args.RoutingKey)
                    {
                        // Invalid contract goes to durable dead-letter queue.
                        await channel.BasicNackAsync(args.DeliveryTag, false, false, ct);
                        return;
                    }
                    try
                    {
                        await using var scope = scopes.CreateAsyncScope();
                        var service = scope.ServiceProvider.GetRequiredService<NotificationService>();
                        await service.ReceiveAsync(e, ct);
                    }
                    catch (Exception ex) when (!ct.IsCancellationRequested)
                    {
                        logger.LogWarning(ex, "Notification could not be persisted; retrying delivery.");
                        await Task.Delay(TimeSpan.FromSeconds(2), ct);
                        await channel.BasicNackAsync(args.DeliveryTag, false, true, ct);
                        return;
                    }
                    // Only ack after durable commit or duplicate detection.
                    await channel.BasicAckAsync(args.DeliveryTag, false, ct);
                };
                await channel.BasicConsumeAsync(RabbitTopology.Queue, autoAck: false, consumer: consumer, cancellationToken: ct);
                while (connection.IsOpen && channel.IsOpen && !cancelled.Task.IsCompleted && !ct.IsCancellationRequested)
                    await Task.Delay(TimeSpan.FromSeconds(1), ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogWarning(ex, "RabbitMQ consumer disconnected; reconnecting."); }
            await Task.Delay(TimeSpan.FromSeconds(3), ct);
        }
    }
}
