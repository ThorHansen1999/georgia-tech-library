using System.ComponentModel.DataAnnotations;
using BuildingBlocks.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WarehouseService.Domain;

namespace WarehouseService.Api;

public sealed record AdjustStockRequest([Range(0, 10_000)] int Quantity);

[ApiController]
[Route("api/stock")]
public sealed class StockController(StockService stock) : ControllerBase
{
    /// <summary>Current stock for a book (ISBN-13 without hyphens), straight from the warehouse database.</summary>
    [HttpGet("books/{isbn}")]
    [ProducesResponseType<BookStock>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<BookStock>> GetBook(string isbn, CancellationToken ct)
    {
        var result = await stock.GetBookStockAsync(isbn, ct);
        return result is null ? NotFound() : result;
    }

    /// <summary>Set the number of copies for a listing, e.g. after a new shipment. Librarians only.</summary>
    [HttpPut("{listingId:guid}")]
    [Authorize(Roles = Roles.Librarian)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Adjust(Guid listingId, AdjustStockRequest request, CancellationToken ct) =>
        await stock.AdjustQuantityAsync(listingId, request.Quantity, ct) switch
        {
            AdjustStockResult.Updated => NoContent(),
            AdjustStockResult.NotFound => NotFound(),
            _ => Problem(statusCode: StatusCodes.Status409Conflict, title: "The listing has been withdrawn")
        };
}
