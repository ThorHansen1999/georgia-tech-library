using BuildingBlocks.Outbox;
using Contracts;
using Microsoft.EntityFrameworkCore;
using WarehouseService.Data;

namespace WarehouseService.Domain;

public enum AdjustStockResult { Updated, NotFound, Withdrawn }

public sealed record BookStock(string Isbn, string Title, string Author, int NewCount, int UsedCount, long Version);

/// <summary>
/// All stock changes go through here. Each change runs in ONE transaction that
/// (1) updates stock, (2) bumps the book's version and (3) writes a StockChanged message to the outbox.
/// Handlers are idempotent, because RabbitMQ delivers at-least-once.
/// </summary>
public sealed class StockService(WarehouseDbContext db, TimeProvider clock, ILogger<StockService> logger)
{
    private const int MaxAttempts = 5;

    /// <summary>New listing → new stock. A repeated message (same ListingId) is ignored.</summary>
    public Task<bool> ApplyListedAsync(BookListed message, CancellationToken ct) =>
        InTransactionAsync(async () =>
        {
            if (await db.StockItems.AnyAsync(s => s.ListingId == message.ListingId, ct))
            {
                logger.LogInformation("Listing {ListingId} already known (duplicate or withdrawn) - ignoring", message.ListingId);
                return false;
            }

            // First title for an ISBN wins; later listings reuse the existing catalogue entry.
            if (await db.Books.FindAsync([message.Isbn], ct) is null)
            {
                db.Books.Add(new Book { Isbn = message.Isbn, Title = message.Title, Author = message.Author });
            }

            db.StockItems.Add(new StockItem
            {
                ListingId = message.ListingId,
                Isbn = message.Isbn,
                SellerId = message.SellerId,
                Condition = message.Condition,
                Quantity = message.Quantity,
                UpdatedAt = clock.GetUtcNow()
            });
            await db.SaveChangesAsync(ct);

            await PublishStockChangedAsync(message.Isbn, ct);
            return true;
        }, ct);

    /// <summary>
    /// Withdrawn listing → its copies are no longer in stock. If the listing is not known yet
    /// (messages arrived out of order), a tombstone is stored so the late BookListed is ignored.
    /// </summary>
    public Task<bool> ApplyWithdrawnAsync(BookListingWithdrawn message, CancellationToken ct) =>
        InTransactionAsync(async () =>
        {
            var item = await db.StockItems.FindAsync([message.ListingId], ct);
            if (item is null)
            {
                db.StockItems.Add(new StockItem { ListingId = message.ListingId, Withdrawn = true, UpdatedAt = clock.GetUtcNow() });
                await db.SaveChangesAsync(ct);
                logger.LogInformation("Withdrawal for unknown listing {ListingId} - stored tombstone", message.ListingId);
                return false;
            }

            if (item.Withdrawn) return false;

            item.Withdrawn = true;
            item.Quantity = 0;
            item.UpdatedAt = clock.GetUtcNow();
            await db.SaveChangesAsync(ct);

            if (item.Isbn is not null) await PublishStockChangedAsync(item.Isbn, ct);
            return true;
        }, ct);

    /// <summary>Manual adjustment by the library, e.g. a new shipment or a stock count.</summary>
    public Task<AdjustStockResult> AdjustQuantityAsync(Guid listingId, int quantity, CancellationToken ct) =>
        InTransactionAsync(async () =>
        {
            var item = await db.StockItems.FindAsync([listingId], ct);
            if (item?.Isbn is null) return AdjustStockResult.NotFound;
            if (item.Withdrawn) return AdjustStockResult.Withdrawn;
            if (item.Quantity == quantity) return AdjustStockResult.Updated;

            item.Quantity = quantity;
            item.UpdatedAt = clock.GetUtcNow();
            await db.SaveChangesAsync(ct);

            await PublishStockChangedAsync(item.Isbn, ct);
            return AdjustStockResult.Updated;
        }, ct);

    public async Task<BookStock?> GetBookStockAsync(string isbn, CancellationToken ct)
    {
        var book = await db.Books.AsNoTracking().FirstOrDefaultAsync(b => b.Isbn == isbn, ct);
        if (book is null) return null;
        var (newCount, usedCount) = await CountStockAsync(isbn, ct);
        return new BookStock(book.Isbn, book.Title, book.Author, newCount, usedCount, book.Version);
    }

    /// <summary>Recounts the ISBN's stock, bumps its version and puts the full state in the outbox.</summary>
    private async Task PublishStockChangedAsync(string isbn, CancellationToken ct)
    {
        var book = await db.Books.SingleAsync(b => b.Isbn == isbn, ct);
        var (newCount, usedCount) = await CountStockAsync(isbn, ct);

        book.Version++;
        db.AddToOutbox(RoutingKeys.StockChanged,
            new StockChanged(book.Isbn, book.Title, book.Author, newCount, usedCount, book.Version));

        // Throws DbUpdateConcurrencyException if another transaction changed this book's version meanwhile.
        await db.SaveChangesAsync(ct);
    }

    private async Task<(int NewCount, int UsedCount)> CountStockAsync(string isbn, CancellationToken ct)
    {
        var totals = await db.StockItems
            .Where(s => s.Isbn == isbn && !s.Withdrawn)
            .GroupBy(s => s.Condition)
            .Select(g => new { Condition = g.Key, Quantity = g.Sum(s => s.Quantity) })
            .ToListAsync(ct);

        return (totals.Where(t => t.Condition == BookCondition.New).Sum(t => t.Quantity),
                totals.Where(t => t.Condition == BookCondition.Used).Sum(t => t.Quantity));
    }

    /// <summary>
    /// Runs the work in a transaction. On a conflict (another transaction updated the same book, or created
    /// the same ISBN at the same moment) everything is rolled back and retried from scratch with fresh data.
    /// </summary>
    private async Task<T> InTransactionAsync<T>(Func<Task<T>> work, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            try
            {
                var result = await work();
                await transaction.CommitAsync(ct);
                return result;
            }
            catch (DbUpdateException ex) when (attempt < MaxAttempts)
            {
                await transaction.RollbackAsync(ct);
                db.ChangeTracker.Clear();
                logger.LogWarning(ex, "Concurrent stock update - retrying (attempt {Attempt}/{Max})", attempt, MaxAttempts);
            }
        }
    }
}
