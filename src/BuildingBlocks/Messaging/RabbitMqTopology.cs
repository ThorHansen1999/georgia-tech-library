using RabbitMQ.Client;

namespace BuildingBlocks.Messaging;

/// <summary>
/// Declares exchanges and queues. Every declaration is idempotent, so each service can safely
/// declare the parts it needs at startup - no manual setup in RabbitMQ is required.
/// </summary>
public static class RabbitMqTopology
{
    /// <summary>Topic exchange that every domain event is published to.</summary>
    public const string EventsExchange = "bookstore.events";

    /// <summary>Messages that a consumer rejects end up here and are routed on to "&lt;queue&gt;.dlq".</summary>
    public const string DeadLetterExchange = "bookstore.dlx";

    public static async Task DeclareExchangesAsync(IChannel channel, CancellationToken ct)
    {
        await channel.ExchangeDeclareAsync(EventsExchange, ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: ct);
        await channel.ExchangeDeclareAsync(DeadLetterExchange, ExchangeType.Direct, durable: true, autoDelete: false, cancellationToken: ct);
    }

    /// <summary>Declares a durable queue bound to the given routing keys, plus its dead-letter queue.</summary>
    public static async Task DeclareQueueAsync(IChannel channel, string queue, IEnumerable<string> routingKeys, CancellationToken ct)
    {
        var deadLetterQueue = queue + ".dlq";
        await channel.QueueDeclareAsync(deadLetterQueue, durable: true, exclusive: false, autoDelete: false, cancellationToken: ct);
        await channel.QueueBindAsync(deadLetterQueue, DeadLetterExchange, deadLetterQueue, cancellationToken: ct);

        var arguments = new Dictionary<string, object?>
        {
            ["x-dead-letter-exchange"] = DeadLetterExchange,
            ["x-dead-letter-routing-key"] = deadLetterQueue
        };
        await channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false, arguments: arguments, cancellationToken: ct);

        foreach (var routingKey in routingKeys)
        {
            await channel.QueueBindAsync(queue, EventsExchange, routingKey, cancellationToken: ct);
        }
    }
}
