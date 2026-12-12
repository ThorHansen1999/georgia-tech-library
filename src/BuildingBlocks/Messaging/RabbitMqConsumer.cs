using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace BuildingBlocks.Messaging;

/// <summary>
/// Base class for a service's message consumer. It declares the queue, consumes with manual acks
/// and handles each message in its own DI scope (so it gets a fresh DbContext).
/// <list type="bullet">
/// <item>Handled OK → ack: the message is removed from the queue.</item>
/// <item>Handler throws → nack without requeue: the message goes to the dead-letter queue instead of
/// being redelivered forever (a "poison message" would otherwise block the queue).</item>
/// <item>Service crashes before ack → RabbitMQ redelivers the message. Delivery is therefore
/// at-least-once, and every handler must be idempotent.</item>
/// </list>
/// </summary>
public abstract class RabbitMqConsumer(
    RabbitMqConnection connection,
    IServiceScopeFactory scopeFactory,
    ILogger logger) : BackgroundService
{
    protected abstract string QueueName { get; }
    protected abstract IReadOnlyCollection<string> RoutingKeys { get; }

    /// <summary>How many unacknowledged messages RabbitMQ may hand this consumer at once.</summary>
    protected virtual ushort PrefetchCount => 20;

    protected abstract Task HandleAsync(string routingKey, ReadOnlyMemory<byte> body, IServiceProvider services, CancellationToken ct);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ConsumeAsync(stoppingToken);
                return;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Could not start consuming from {Queue}. Retrying in 5 seconds", QueueName);
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }

    private async Task ConsumeAsync(CancellationToken stoppingToken)
    {
        var conn = await connection.GetAsync(stoppingToken);
        var channel = await conn.CreateChannelAsync(cancellationToken: stoppingToken);
        try
        {
            await RabbitMqTopology.DeclareExchangesAsync(channel, stoppingToken);
            await RabbitMqTopology.DeclareQueueAsync(channel, QueueName, RoutingKeys, stoppingToken);
            await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: PrefetchCount, global: false, stoppingToken);

            var consumer = new AsyncEventingBasicConsumer(channel);
            consumer.ReceivedAsync += async (_, delivery) =>
            {
                try
                {
                    using var scope = scopeFactory.CreateScope();
                    await HandleAsync(delivery.RoutingKey, delivery.Body, scope.ServiceProvider, stoppingToken);
                    await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, CancellationToken.None);
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Failed to handle message {MessageId} ({RoutingKey}) - sending it to the dead-letter queue",
                        delivery.BasicProperties.MessageId, delivery.RoutingKey);
                    try
                    {
                        await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: false, CancellationToken.None);
                    }
                    catch (Exception nackError)
                    {
                        // Channel is gone; the broker will redeliver the message when we reconnect.
                        logger.LogWarning(nackError, "Could not nack message {MessageId}", delivery.BasicProperties.MessageId);
                    }
                }
            };

            await channel.BasicConsumeAsync(QueueName, autoAck: false, consumer, stoppingToken);
            logger.LogInformation("Consuming {RoutingKeys} from queue {Queue}", string.Join(", ", RoutingKeys), QueueName);

            // Keep the channel open until the service stops. Automatic recovery restores it after a broker restart.
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        finally
        {
            await channel.DisposeAsync();
        }
    }
}
