using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace Billable.Common.Outbox;

/// <summary>
/// Degraded when a module has dead-lettered messages, or pending ones older than <see cref="OutboxOptions.MaxPendingAge"/>.
/// Both mean a consumer needs attention; neither stops the application from serving requests.
/// </summary>
internal sealed class OutboxHealthCheck<TContext>(TContext db, IOptions<OutboxOptions> options, TimeProvider timeProvider)
    : IHealthCheck
    where TContext : DbContext
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var messages = db.Set<OutboxMessage>().AsNoTracking();

        var deadLettered = await messages.CountAsync(m => m.FailedAt != null, cancellationToken);

        var stuckSince = timeProvider.GetUtcNow() - options.Value.MaxPendingAge;
        var stuck = await messages.CountAsync(
            m => m.ProcessedAt == null && m.FailedAt == null && m.OccurredAt < stuckSince, cancellationToken);

        var data = new Dictionary<string, object> { ["dead_lettered"] = deadLettered, ["pending_too_long"] = stuck };

        return deadLettered == 0 && stuck == 0
            ? HealthCheckResult.Healthy(data: data)
            : HealthCheckResult.Degraded($"{deadLettered} dead-lettered, {stuck} pending too long", data: data);
    }
}
