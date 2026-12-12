using BuildingBlocks.Outbox;
using ListingService.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ListingService.Data;

public sealed class ListingDbContext(DbContextOptions<ListingDbContext> options) : DbContext(options), IHasOutbox
{
    public DbSet<Listing> Listings => Set<Listing>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Listing>(e =>
        {
            e.ToTable("listings");
            e.HasKey(l => l.Id);
            e.Property(l => l.SellerId).HasMaxLength(100);
            e.Property(l => l.Isbn).HasMaxLength(13);
            e.Property(l => l.Title).HasMaxLength(300);
            e.Property(l => l.Author).HasMaxLength(200);
            e.Property(l => l.Condition).HasConversion<string>().HasMaxLength(10);
            e.Property(l => l.Price).HasPrecision(10, 2);
            e.HasIndex(l => l.SellerId);
        });

        modelBuilder.AddOutbox();
    }
}

/// <summary>Used only by "dotnet ef migrations add" at design time.</summary>
public sealed class ListingDbContextFactory : IDesignTimeDbContextFactory<ListingDbContext>
{
    public ListingDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<ListingDbContext>()
            .UseNpgsql("Host=localhost;Database=listing;Username=listing;Password=listing")
            .Options);
}
