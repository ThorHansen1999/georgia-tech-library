namespace BuildingBlocks.Outbox;

/// <summary>
/// A message waiting to be published. It is written in the SAME database transaction as the
/// business change that caused it, so either both are saved or neither is.
/// </summary>
public sealed class OutboxMessage
{
    public Guid Id { get; set; }
    public required string RoutingKey { get; set; }
    public required string Payload { get; set; }
    public DateTimeOffset OccurredAt { get; set; }

    /// <summary>Null until the broker has confirmed the message.</summary>
    public DateTimeOffset? ProcessedAt { get; set; }

    public int Attempts { get; set; }
    public string? LastError { get; set; }
}
