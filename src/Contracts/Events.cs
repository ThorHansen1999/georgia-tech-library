namespace Contracts;

/// <summary>Condition of a physical copy. New books come from the library, used books from students.</summary>
public enum BookCondition
{
    New,
    Used
}

/// <summary>
/// Published by ListingService when a seller puts copies of a book up for sale.
/// </summary>
public sealed record BookListed(
    Guid ListingId,
    string SellerId,
    string Isbn,
    string Title,
    string Author,
    BookCondition Condition,
    decimal Price,
    int Quantity,
    DateTimeOffset ListedAt);

/// <summary>
/// Published by ListingService when a seller withdraws a listing. The copies are no longer for sale.
/// </summary>
public sealed record BookListingWithdrawn(
    Guid ListingId,
    string SellerId,
    DateTimeOffset WithdrawnAt);

/// <summary>
/// Published by WarehouseService whenever the stock of a book (ISBN) changes.
/// Carries the complete, absolute state - not a delta - so consumers can apply it idempotently.
/// <see cref="Version"/> increases by one for every change to the same ISBN; consumers ignore
/// messages with a version they have already seen, which makes duplicates and out-of-order delivery harmless.
/// </summary>
public sealed record StockChanged(
    string Isbn,
    string Title,
    string Author,
    int NewCount,
    int UsedCount,
    long Version);

/// <summary>Routing keys used on the <c>bookstore.events</c> topic exchange.</summary>
public static class RoutingKeys
{
    public const string BookListed = "book.listed";
    public const string BookListingWithdrawn = "book.withdrawn";
    public const string StockChanged = "stock.changed";
}
