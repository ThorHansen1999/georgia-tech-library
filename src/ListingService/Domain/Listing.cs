using Contracts;

namespace ListingService.Domain;

/// <summary>A seller's offer of one or more copies of a book.</summary>
public sealed class Listing
{
    public Guid Id { get; set; }
    public required string SellerId { get; set; }
    public required string Isbn { get; set; }
    public required string Title { get; set; }
    public required string Author { get; set; }
    public BookCondition Condition { get; set; }
    public decimal Price { get; set; }
    public int Quantity { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? WithdrawnAt { get; set; }
}
