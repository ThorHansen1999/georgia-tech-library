using BuildingBlocks.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using WarehouseService.Domain;

namespace WarehouseService.Data;

public sealed class WarehouseDbContext(DbContextOptions<WarehouseDbContext> options) : DbContext(options), IHasOutbox
{
    public DbSet<Book> Books => Set<Book>();
    public DbSet<StockItem> StockItems => Set<StockItem>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Book>(e =>
        {
            e.ToTable("books");
            e.HasKey(b => b.Isbn);
            e.Property(b => b.Isbn).HasMaxLength(50);
            e.Property(b => b.Title).HasMaxLength(300);
            e.Property(b => b.Author).HasMaxLength(200);
            e.Property(b => b.Version).IsConcurrencyToken();
        });

        modelBuilder.Entity<StockItem>(e =>
        {
            e.ToTable("stock_items");
            e.HasKey(s => s.ListingId);
            e.Property(s => s.ListingId).ValueGeneratedNever();
            e.Property(s => s.Isbn).HasMaxLength(50);
            e.Property(s => s.SellerId).HasMaxLength(100);
            e.Property(s => s.Condition).HasConversion<string>().HasMaxLength(10);
            e.HasIndex(s => s.Isbn);
        });

        modelBuilder.AddOutbox();
    }
}

/// <summary>Used only by "dotnet ef migrations add" at design time.</summary>
public sealed class WarehouseDbContextFactory : IDesignTimeDbContextFactory<WarehouseDbContext>
{
    public WarehouseDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<WarehouseDbContext>()
            .UseNpgsql("Host=localhost;Database=warehouse;Username=warehouse;Password=warehouse")
            .Options);
}
