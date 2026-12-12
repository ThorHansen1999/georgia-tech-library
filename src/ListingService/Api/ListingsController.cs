using BuildingBlocks.Outbox;
using Contracts;
using ListingService.Data;
using ListingService.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ListingService.Api;

[ApiController]
[Route("api/listings")]
[Authorize]
public sealed class ListingsController(ListingDbContext db, TimeProvider clock) : ControllerBase
{
    /// <summary>The logged-in user. Taken from the token - never from the request body.</summary>
    private string SellerId => User.Identity?.Name ?? throw new InvalidOperationException("Authenticated user has no name claim.");

    /// <summary>
    /// Put one or more books up for sale. Synchronous for the caller; the rest of the system
    /// (warehouse → search) is notified asynchronously via the outbox and RabbitMQ.
    /// </summary>
    [HttpPost]
    [ProducesResponseType<IEnumerable<ListingResponse>>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IEnumerable<ListingResponse>>> Create(CreateListingsRequest request, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var listings = request.Books.Select(book => new Listing
        {
            Id = Guid.NewGuid(),
            SellerId = SellerId,
            Isbn = Isbn.Normalize(book.Isbn),
            Title = book.Title.Trim(),
            Author = book.Author.Trim(),
            Condition = book.Condition!.Value,
            Price = book.Price,
            Quantity = book.Quantity,
            CreatedAt = now
        }).ToList();

        db.Listings.AddRange(listings);
        foreach (var l in listings)
        {
            db.AddToOutbox(RoutingKeys.BookListed,
                new BookListed(l.Id, l.SellerId, l.Isbn, l.Title, l.Author, l.Condition, l.Price, l.Quantity, l.CreatedAt));
        }

        // One SaveChanges = one transaction: the listings and their events are stored together, or not at all.
        await db.SaveChangesAsync(ct);

        return StatusCode(StatusCodes.Status201Created, listings.Select(ListingResponse.From));
    }

    /// <summary>The logged-in seller's own listings.</summary>
    [HttpGet("mine")]
    public async Task<IEnumerable<ListingResponse>> GetMine(CancellationToken ct)
    {
        var listings = await db.Listings.AsNoTracking()
            .Where(l => l.SellerId == SellerId)
            .OrderByDescending(l => l.CreatedAt)
            .ToListAsync(ct);
        return listings.Select(ListingResponse.From);
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType<ListingResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ListingResponse>> Get(Guid id, CancellationToken ct)
    {
        var listing = await db.Listings.AsNoTracking().FirstOrDefaultAsync(l => l.Id == id && l.SellerId == SellerId, ct);
        return listing is null ? NotFound() : ListingResponse.From(listing);
    }

    /// <summary>Withdraw a listing. Idempotent: withdrawing an already withdrawn listing also returns 204.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Withdraw(Guid id, CancellationToken ct)
    {
        // Other sellers' listings give 404 as well, so you cannot probe which ids exist.
        var listing = await db.Listings.FirstOrDefaultAsync(l => l.Id == id && l.SellerId == SellerId, ct);
        if (listing is null) return NotFound();
        if (listing.WithdrawnAt is not null) return NoContent();

        listing.WithdrawnAt = clock.GetUtcNow();
        db.AddToOutbox(RoutingKeys.BookListingWithdrawn, new BookListingWithdrawn(listing.Id, listing.SellerId, listing.WithdrawnAt.Value));
        await db.SaveChangesAsync(ct);

        return NoContent();
    }
}
