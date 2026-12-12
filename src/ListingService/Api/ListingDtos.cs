using System.ComponentModel.DataAnnotations;
using Contracts;
using ListingService.Domain;

namespace ListingService.Api;

public sealed class CreateListingsRequest
{
    [Required, MinLength(1), MaxLength(50)]
    public List<NewListing> Books { get; set; } = [];
}

public sealed class NewListing
{
    /// <summary>Any text. A real ISBN-10/13 is normalised to ISBN-13, see <see cref="Domain.Isbn"/>.</summary>
    [Required, StringLength(50, MinimumLength = 1)]
    public string Isbn { get; set; } = "";

    [Required, StringLength(300, MinimumLength = 1)]
    public string Title { get; set; } = "";

    [Required, StringLength(200, MinimumLength = 1)]
    public string Author { get; set; } = "";

    /// <summary>"New" or "Used". Nullable only so a missing value gives a clear validation error.</summary>
    [Required]
    public BookCondition? Condition { get; set; }

    // Limits are parsed in invariant culture - otherwise "0.01" fails on a machine with Danish settings.
    [Range(typeof(decimal), "0.01", "100000", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)]
    public decimal Price { get; set; }

    [Range(1, 100)]
    public int Quantity { get; set; }
}

public sealed record ListingResponse(
    Guid Id,
    string SellerId,
    string Isbn,
    string Title,
    string Author,
    BookCondition Condition,
    decimal Price,
    int Quantity,
    DateTimeOffset CreatedAt,
    DateTimeOffset? WithdrawnAt)
{
    public static ListingResponse From(Listing l) =>
        new(l.Id, l.SellerId, l.Isbn, l.Title, l.Author, l.Condition, l.Price, l.Quantity, l.CreatedAt, l.WithdrawnAt);
}

