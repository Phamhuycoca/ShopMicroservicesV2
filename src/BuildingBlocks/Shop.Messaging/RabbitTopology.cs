using Microsoft.Extensions.Configuration;
using RabbitMQ.Client;

namespace Shop.Messaging;

public static class RabbitTopology
{
    public const string Exchange = "shop.events";
    public const string Queue = "notifications.orders.v1";
    public const string DeadExchange = "shop.dead";
    public const string DeadQueue = "notifications.orders.dead";

    public static ConnectionFactory Factory(IConfiguration c) => new()
    {
        Uri = new Uri(c["Messaging:Uri"] ?? throw new InvalidOperationException("Messaging:Uri missing.")),
        AutomaticRecoveryEnabled = false,
        RequestedConnectionTimeout = TimeSpan.FromSeconds(5)
    };

    // Both publisher and consumer declare the durable binding so events can be routed
    // even if the consumer is temporarily offline.
    public static async Task DeclareAsync(IChannel channel, CancellationToken ct)
    {
        await channel.ExchangeDeclareAsync(Exchange, ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: ct);
        await channel.ExchangeDeclareAsync(DeadExchange, ExchangeType.Direct, durable: true, autoDelete: false, cancellationToken: ct);
        await channel.QueueDeclareAsync(DeadQueue, durable: true, exclusive: false, autoDelete: false, cancellationToken: ct);
        await channel.QueueBindAsync(DeadQueue, DeadExchange, DeadQueue, cancellationToken: ct);
        await channel.QueueDeclareAsync(Queue, durable: true, exclusive: false, autoDelete: false,
            arguments: new Dictionary<string, object?>
            {
                ["x-dead-letter-exchange"] = DeadExchange,
                ["x-dead-letter-routing-key"] = DeadQueue
            }, cancellationToken: ct);
        await channel.QueueBindAsync(Queue, Exchange, "order.*.v1", cancellationToken: ct);
    }
}
