using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using Shop.Messaging;
namespace Ordering.Infrastructure;

// Single replica dispatcher for demo. Confirm each message before marking it published;
// a crash between confirm and SaveChanges may produce duplicates, handled by the subscriber.
public sealed class OutboxDispatcher(IServiceScopeFactory scopes, IConfiguration config,
    ILogger<OutboxDispatcher> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();
                var pending = await db.Outbox.Where(x => x.PublishedUtc == null)
                    .OrderBy(x => x.CreatedUtc).ThenBy(x => x.Id).Take(50).ToListAsync(stoppingToken);
                if (pending.Count > 0)
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                    timeout.CancelAfter(TimeSpan.FromSeconds(30));
                    var ct = timeout.Token;
                    await using var connection = await RabbitTopology.Factory(config).CreateConnectionAsync(ct);
                    await using var channel = await connection.CreateChannelAsync(new CreateChannelOptions(true, true), ct);
                    await RabbitTopology.DeclareAsync(channel, ct);
                    foreach (var message in pending)
                    {
                        var props = new BasicProperties
                        { ContentType = "application/json", Persistent = true, MessageId = message.Id.ToString(), Type = message.Type };
                        await channel.BasicPublishAsync(RabbitTopology.Exchange, message.Type, mandatory: true,
                            basicProperties: props, body: Encoding.UTF8.GetBytes(message.Payload), cancellationToken: ct);
                        message.MarkPublished();
                        await db.SaveChangesAsync(ct);
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogWarning(ex, "Outbox dispatch failed; pending rows will be retried."); }
            await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
        }
    }
}
