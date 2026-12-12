using BuildingBlocks.Messaging;
using Contracts;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using WarehouseService.Data;
using WarehouseService.Domain;

namespace Marketplace.Tests.Warehouse;

/// <summary>
/// Tests the warehouse's idempotency and ordering rules against a real (in-memory SQLite) database.
/// </summary>
public sealed class StockServiceTests : IDisposable
{
    private const string Isbn = "9780131103627";
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly WarehouseDbContext _db;
    private readonly StockService _stock;

    public StockServiceTests()
    {
        _connection.Open();
        _db = new WarehouseDbContext(new DbContextOptionsBuilder<WarehouseDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();
        _stock = new StockService(_db, TimeProvider.System, NullLogger<StockService>.Instance);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private static BookListed Listed(Guid? id = null, BookCondition condition = BookCondition.Used, int quantity = 2, string title = "The C Programming Language") =>
        new(id ?? Guid.NewGuid(), "alice", Isbn, title, "Kernighan & Ritchie", condition, 100m, quantity, DateTimeOffset.UtcNow);

    private static BookListingWithdrawn Withdrawn(Guid id) => new(id, "alice", DateTimeOffset.UtcNow);

    private List<StockChanged> PublishedEvents() =>
        _db.OutboxMessages.AsNoTracking().AsEnumerable()
            .Where(m => m.RoutingKey == RoutingKeys.StockChanged)
            .Select(m => MessageJson.Deserialize<StockChanged>(System.Text.Encoding.UTF8.GetBytes(m.Payload)))
            .OrderBy(e => e.Version)
            .ToList();

    [Fact]
    public async Task New_listing_adds_stock_and_publishes_StockChanged_version_1()
    {
        await _stock.ApplyListedAsync(Listed(quantity: 3), default);

        var evt = Assert.Single(PublishedEvents());
        Assert.Equal(new StockChanged(Isbn, "The C Programming Language", "Kernighan & Ritchie", 0, 3, 1), evt);
    }

    [Fact]
    public async Task Duplicate_BookListed_is_ignored()
    {
        var message = Listed(quantity: 3);
        Assert.True(await _stock.ApplyListedAsync(message, default));
        Assert.False(await _stock.ApplyListedAsync(message, default));

        Assert.Single(PublishedEvents());
        Assert.Equal(3, (await _stock.GetBookStockAsync(Isbn, default))!.UsedCount);
    }

    [Fact]
    public async Task New_and_used_copies_are_counted_separately()
    {
        await _stock.ApplyListedAsync(Listed(condition: BookCondition.New, quantity: 10), default);
        await _stock.ApplyListedAsync(Listed(condition: BookCondition.Used, quantity: 2), default);

        var latest = PublishedEvents().Last();
        Assert.Equal((10, 2, 2L), (latest.NewCount, latest.UsedCount, latest.Version));
    }

    [Fact]
    public async Task Withdrawal_removes_the_copies_and_bumps_the_version()
    {
        var keep = Listed(quantity: 1);
        var remove = Listed(quantity: 4);
        await _stock.ApplyListedAsync(keep, default);
        await _stock.ApplyListedAsync(remove, default);

        await _stock.ApplyWithdrawnAsync(Withdrawn(remove.ListingId), default);

        var latest = PublishedEvents().Last();
        Assert.Equal((1, 3L), (latest.UsedCount, latest.Version));
    }

    [Fact]
    public async Task Duplicate_withdrawal_is_ignored()
    {
        var listing = Listed();
        await _stock.ApplyListedAsync(listing, default);
        await _stock.ApplyWithdrawnAsync(Withdrawn(listing.ListingId), default);
        Assert.False(await _stock.ApplyWithdrawnAsync(Withdrawn(listing.ListingId), default));

        Assert.Equal(2, PublishedEvents().Count);
    }

    [Fact]
    public async Task Withdrawal_arriving_before_the_listing_leaves_a_tombstone_so_the_listing_is_ignored()
    {
        var listing = Listed(quantity: 5);

        await _stock.ApplyWithdrawnAsync(Withdrawn(listing.ListingId), default);
        var applied = await _stock.ApplyListedAsync(listing, default);

        Assert.False(applied);
        Assert.Empty(PublishedEvents());
        Assert.Null(await _stock.GetBookStockAsync(Isbn, default));
    }

    [Fact]
    public async Task The_first_title_for_an_isbn_wins()
    {
        await _stock.ApplyListedAsync(Listed(title: "The C Programming Language"), default);
        await _stock.ApplyListedAsync(Listed(title: "C programing languag (typo)"), default);

        Assert.All(PublishedEvents(), e => Assert.Equal("The C Programming Language", e.Title));
    }

    [Fact]
    public async Task Librarian_adjustment_sets_the_quantity()
    {
        var listing = Listed(condition: BookCondition.New, quantity: 10);
        await _stock.ApplyListedAsync(listing, default);

        var result = await _stock.AdjustQuantityAsync(listing.ListingId, 25, default);

        Assert.Equal(AdjustStockResult.Updated, result);
        Assert.Equal((25, 2L), (PublishedEvents().Last().NewCount, PublishedEvents().Last().Version));
    }

    [Fact]
    public async Task Adjusting_an_unknown_or_withdrawn_listing_is_rejected()
    {
        Assert.Equal(AdjustStockResult.NotFound, await _stock.AdjustQuantityAsync(Guid.NewGuid(), 5, default));

        var listing = Listed();
        await _stock.ApplyListedAsync(listing, default);
        await _stock.ApplyWithdrawnAsync(Withdrawn(listing.ListingId), default);
        Assert.Equal(AdjustStockResult.Withdrawn, await _stock.AdjustQuantityAsync(listing.ListingId, 5, default));
    }
}
