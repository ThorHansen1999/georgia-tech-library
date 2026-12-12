using BuildingBlocks.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingBlocks.Outbox;

/// <summary>Implemented by a service's DbContext to get an outbox table.</summary>
public interface IHasOutbox
{
    DbSet<OutboxMessage> OutboxMessages { get; }
}

public static class OutboxExtensions
{
    public const string TableName = "outbox_messages";

    /// <summary>
    /// Adds a message to the outbox. Nothing is sent yet - the message is saved together with the
    /// other changes on the next SaveChanges, and <see cref="OutboxPublisher{TDbContext}"/> sends it afterwards.
    /// </summary>
    public static void AddToOutbox<T>(this IHasOutbox db, string routingKey, T message)
    {
        db.OutboxMessages.Add(new OutboxMessage
        {
            Id = Guid.NewGuid(),
            RoutingKey = routingKey,
            Payload = MessageJson.Serialize(message),
            OccurredAt = DateTimeOffset.UtcNow
        });
    }

    public static ModelBuilder AddOutbox(this ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<OutboxMessage>(e =>
        {
            e.ToTable(TableName);
            e.HasKey(m => m.Id);
            e.Property(m => m.RoutingKey).HasMaxLength(100);
            e.Property(m => m.LastError).HasMaxLength(1000);
            // Partial index: the publisher only ever looks for unsent messages.
            e.HasIndex(m => m.OccurredAt).HasFilter("\"ProcessedAt\" IS NULL");
        });
        return modelBuilder;
    }

    public static IServiceCollection AddOutboxPublisher<TDbContext>(this IServiceCollection services)
        where TDbContext : DbContext, IHasOutbox =>
        services.AddHostedService<OutboxPublisher<TDbContext>>();
}
