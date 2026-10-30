using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Billable.Common.Outbox;

/// <summary>
/// Delivers one module's outbox messages to their consumers: one background service per module <c>DbContext</c>.
/// </summary>
/// <remarks>
/// Each message is claimed with <c>FOR UPDATE SKIP LOCKED</c> in its own transaction, so several instances of the
/// application can run side by side without delivering a message twice at the same time. The consumer runs in its own
/// DI scope and commits in its own module's <c>DbContext</c>; the message is then marked in the publisher's. A crash in
/// between delivers the message again: delivery is <b>at least once</b>, and consumers are idempotent.
/// </remarks>
internal sealed partial class OutboxProcessor<TContext>(
    IServiceScopeFactory scopeFactory,
    OutboxConsumers consumers,
    OutboxSignal signal,
    IOptions<OutboxOptions> options,
    TimeProvider timeProvider,
    ILogger<OutboxProcessor<TContext>> logger) : BackgroundService
    where TContext : DbContext
{
    private const int MaxErrorLength = 4000;

    private readonly OutboxOptions _options = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var nextCleanup = DateTimeOffset.MinValue;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var handled = await ProcessBatchAsync(stoppingToken);

                if (timeProvider.GetUtcNow() >= nextCleanup)
                {
                    await DeleteHandledAsync(stoppingToken);
                    nextCleanup = timeProvider.GetUtcNow() + _options.CleanupInterval;
                }

                if (handled < _options.BatchSize)
                {
                    await signal.WaitAsync(typeof(TContext), _options.PollingInterval, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // The database is unreachable or the table is missing: not a message's fault, so no attempt is counted.
                LogProcessorFailed(ex, typeof(TContext).Name);
                await signal.WaitAsync(typeof(TContext), _options.PollingInterval, stoppingToken);
            }
        }
    }

    private async Task<int> ProcessBatchAsync(CancellationToken ct)
    {
        var handled = 0;
        while (handled < _options.BatchSize && await ProcessNextAsync(ct))
        {
            handled++;
        }

        return handled;
    }

    /// <returns><c>false</c> when no message was due.</returns>
    private async Task<bool> ProcessNextAsync(CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TContext>();

        // Aspire enables retries on failure, which require explicit transactions to run inside the execution strategy.
        return await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(ct);

            var message = (await db.Set<OutboxMessage>()
                .FromSqlRaw(ClaimNextSql(db), timeProvider.GetUtcNow())
                .ToListAsync(ct))
                .SingleOrDefault();

            if (message is null)
            {
                return false;
            }

            await DeliverAsync(message, ct);

            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return true;
        });
    }

    private async Task DeliverAsync(OutboxMessage message, CancellationToken ct)
    {
        using var activity = OutboxTelemetry.StartProcessing(message);

        try
        {
            var consumer = consumers.Find(message.MessageType, message.Consumer)
                ?? throw new InvalidOperationException(
                    $"No consumer '{message.Consumer}' for '{message.MessageType}'. Was one of them renamed or removed?");

            var payload = JsonSerializer.Deserialize(message.Content, consumer.MessageType)
                ?? throw new InvalidOperationException($"Message {message.Id} has no content.");

            // The consumer gets its own scope: its own DbContext, its own unit of work.
            await using var consumerScope = scopeFactory.CreateAsyncScope();
            var handler = consumerScope.ServiceProvider.GetRequiredService(consumer.ConsumerType);
            await consumer.InvokeAsync(handler, payload, ct);

            message.ProcessedAt = timeProvider.GetUtcNow();
            OutboxTelemetry.RecordProcessed(message);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            RecordFailure(message, ex);
        }
    }

    private void RecordFailure(OutboxMessage message, Exception ex)
    {
        var now = timeProvider.GetUtcNow();
        message.Attempts++;
        message.LastError = Truncate(ex.ToString());

        if (message.Attempts >= _options.MaxAttempts)
        {
            message.FailedAt = now;
            OutboxTelemetry.RecordDeadLettered(message);
            LogDeadLettered(ex, message.Id, message.Consumer, message.Attempts);
            return;
        }

        var delay = TimeSpan.FromSeconds(Math.Min(Math.Pow(2, message.Attempts), _options.MaxRetryDelay.TotalSeconds));
        message.NextAttemptAt = now + delay;
        OutboxTelemetry.RecordRetried(message);
        LogRetrying(ex, message.Id, message.Consumer, message.Attempts, delay);
    }

    private async Task DeleteHandledAsync(CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TContext>();
        var before = timeProvider.GetUtcNow() - _options.Retention;

        var deleted = await db.Set<OutboxMessage>()
            .Where(m => m.ProcessedAt != null && m.ProcessedAt < before)
            .ExecuteDeleteAsync(ct);

        if (deleted > 0)
        {
            LogDeleted(deleted, typeof(TContext).Name);
        }
    }

    /// <summary>Claims the oldest due message that no other instance holds. Identifiers come from the model, not input.</summary>
    private static string ClaimNextSql(DbContext db)
    {
        var entity = db.Model.FindEntityType(typeof(OutboxMessage))!;
        return $$"""
            SELECT * FROM "{{entity.GetSchema()}}"."{{entity.GetTableName()}}"
            WHERE processed_at IS NULL AND failed_at IS NULL AND next_attempt_at <= {0}
            ORDER BY next_attempt_at, id
            LIMIT 1
            FOR UPDATE SKIP LOCKED
            """;
    }

    private static string Truncate(string value) => value.Length <= MaxErrorLength ? value : value[..MaxErrorLength];

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox processor of {Context} failed; retrying after the polling interval")]
    private partial void LogProcessorFailed(Exception ex, string context);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox message {MessageId} for {Consumer} failed (attempt {Attempt}); retrying in {Delay}")]
    private partial void LogRetrying(Exception ex, Guid messageId, string consumer, int attempt, TimeSpan delay);

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox message {MessageId} for {Consumer} failed {Attempts} times and is dead-lettered")]
    private partial void LogDeadLettered(Exception ex, Guid messageId, string consumer, int attempts);

    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted {Count} handled outbox messages of {Context}")]
    private partial void LogDeleted(int count, string context);
}
