namespace WarehouseService.Domain;

/// <summary>Catalogue entry per ISBN. The first listing of an ISBN decides its title and author.</summary>
public sealed class Book
{
    public required string Isbn { get; set; }
    public required string Title { get; set; }
    public required string Author { get; set; }

    /// <summary>
    /// Increases by one each time the stock for this ISBN changes, and is sent in StockChanged.
    /// Also an optimistic concurrency token: two parallel updates of the same ISBN cannot both win.
    /// </summary>
    public long Version { get; set; }
}
