using BuildingBlocks.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace BuildingBlocks.Outbox;

/// <summary>
/// Background worker that moves messages from the outbox table to RabbitMQ.
/// <para>
/// A message is only marked as processed after the broker has confirmed it. If the service crashes
/// between "confirmed" and "marked", the message is sent again on restart - so delivery is
/// at-least-once and consumers must be idempotent.
/// </para>
/// <para>
/// Rows are locked with <c>FOR UPDATE SKIP LOCKED</c>, so several instances of the same service can
/// run this worker at the same time without sending the same message twice in parallel.
/// </para>
/// </summary>
public sealed class OutboxPublisher<TDbContext>(
    IServiceScopeFactory scopeFactory,
    RabbitMqPublisher publisher,
    ILogger<OutboxPublisher<TDbContext>> logger) : BackgroundService
    where TDbContext : DbContext, IHasOutbox
{
    private const int BatchSize = 100;
    private static readonly TimeSpan IdleDelay = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan ErrorDelay = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var result = await PublishBatchAsync(stoppingToken);
                if (result == BatchResult.Failed) await Task.Delay(ErrorDelay, stoppingToken);
                else if (result == BatchResult.Empty) await Task.Delay(IdleDelay, stoppingToken);
                // BatchResult.Full: there may be more waiting - continue immediately.
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Outbox publishing failed");
                await Task.Delay(ErrorDelay, stoppingToken);
            }
        }
    }

    private enum BatchResult { Empty, Partial, Full, Failed }

    private async Task<BatchResult> PublishBatchAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TDbContext>();

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var batch = await db.OutboxMessages
            .FromSql($"""
                SELECT * FROM outbox_messages
                WHERE "ProcessedAt" IS NULL
                ORDER BY "OccurredAt", "Id"
                LIMIT {BatchSize}
                FOR UPDATE SKIP LOCKED
                """)
            .ToListAsync(ct);

        if (batch.Count == 0) return BatchResult.Empty;

        var failed = false;
        foreach (var message in batch)
        {
            try
            {
                await publisher.PublishAsync(message.RoutingKey, message.Id.ToString(), message.Payload, ct);
                message.ProcessedAt = DateTimeOffset.UtcNow;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Stop at the first failure (usually: broker unreachable) and keep the order. Retried later.
                message.Attempts++;
                message.LastError = ex.Message.Length > 1000 ? ex.Message[..1000] : ex.Message;
                logger.LogWarning(ex, "Could not publish outbox message {MessageId} ({RoutingKey}), attempt {Attempt}",
                    message.Id, message.RoutingKey, message.Attempts);
                failed = true;
                break;
            }
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        if (failed) return BatchResult.Failed;
        return batch.Count == BatchSize ? BatchResult.Full : BatchResult.Partial;
    }
}
