using BuildingBlocks.Messaging;
using Contracts;
using WarehouseService.Domain;

namespace WarehouseService.Messaging;

/// <summary>Listens for new and withdrawn listings from ListingService and updates stock.</summary>
public sealed class ListingEventsConsumer(
    RabbitMqConnection connection,
    IServiceScopeFactory scopeFactory,
    ILogger<ListingEventsConsumer> logger) : RabbitMqConsumer(connection, scopeFactory, logger)
{
    protected override string QueueName => "warehouse.listing-events";
    protected override IReadOnlyCollection<string> RoutingKeys => [Contracts.RoutingKeys.BookListed, Contracts.RoutingKeys.BookListingWithdrawn];

    protected override async Task HandleAsync(string routingKey, ReadOnlyMemory<byte> body, IServiceProvider services, CancellationToken ct)
    {
        var stock = services.GetRequiredService<StockService>();
        switch (routingKey)
        {
            case Contracts.RoutingKeys.BookListed:
                await stock.ApplyListedAsync(MessageJson.Deserialize<BookListed>(body), ct);
                break;
            case Contracts.RoutingKeys.BookListingWithdrawn:
                await stock.ApplyWithdrawnAsync(MessageJson.Deserialize<BookListingWithdrawn>(body), ct);
                break;
            default:
                throw new InvalidOperationException($"Unexpected routing key '{routingKey}'.");
        }
    }
}
