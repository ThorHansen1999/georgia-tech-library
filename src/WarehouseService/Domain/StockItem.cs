using Contracts;

namespace WarehouseService.Domain;

/// <summary>
/// Stock for one listing (one seller's copies of one book in one condition).
/// A "tombstone" is a StockItem with <see cref="Withdrawn"/> = true and no ISBN: it is created when a
/// withdrawal arrives before the listing itself, so the late BookListed message is ignored.
/// </summary>
public sealed class StockItem
{
    public Guid ListingId { get; set; }
    public string? Isbn { get; set; }
    public string? SellerId { get; set; }
    public BookCondition? Condition { get; set; }
    public int Quantity { get; set; }
    public bool Withdrawn { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
