using BuildingBlocks.Messaging;
using Contracts;
using SearchService.Search;

namespace SearchService.Messaging;

/// <summary>
/// Keeps the search read model up to date from the warehouse's StockChanged events.
/// When several Search instances run, they share this queue (competing consumers): each message
/// is handled by one of them, and the version check makes the order they finish in irrelevant.
/// </summary>
public sealed class StockChangedConsumer(
    RabbitMqConnection connection,
    IServiceScopeFactory scopeFactory,
    ILogger<StockChangedConsumer> logger) : RabbitMqConsumer(connection, scopeFactory, logger)
{
    protected override string QueueName => "search.stock-events";
    protected override IReadOnlyCollection<string> RoutingKeys => [Contracts.RoutingKeys.StockChanged];

    protected override async Task HandleAsync(string routingKey, ReadOnlyMemory<byte> body, IServiceProvider services, CancellationToken ct)
    {
        var message = MessageJson.Deserialize<StockChanged>(body);
        var applied = await services.GetRequiredService<BookSearchRepository>().UpsertAsync(message);
        if (!applied)
        {
            logger.LogInformation("Ignored StockChanged for {Isbn} v{Version} (already have same or newer)", message.Isbn, message.Version);
        }
    }
}
