namespace Billable.Common.Outbox;

/// <summary>Settings of every module's outbox processor (configuration section <c>Outbox</c>).</summary>
public sealed class OutboxOptions
{
    public const string SectionName = "Outbox";

    /// <summary>
    /// How often a processor looks for due messages when nothing wakes it. A save in this process wakes its
    /// module's processor at once; polling catches retries and messages written by other instances.
    /// </summary>
    public TimeSpan PollingInterval { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>Messages handled per round before the processor checks for cleanup and loops.</summary>
    public int BatchSize { get; init; } = 20;

    /// <summary>After this many failed attempts a message is dead-lettered (<c>failed_at</c> is set).</summary>
    public int MaxAttempts { get; init; } = 10;

    /// <summary>Upper limit of the exponential backoff between attempts.</summary>
    public TimeSpan MaxRetryDelay { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>How long handled messages are kept before they are deleted. Dead-lettered ones are kept.</summary>
    public TimeSpan Retention { get; init; } = TimeSpan.FromDays(7);

    public TimeSpan CleanupInterval { get; init; } = TimeSpan.FromHours(1);

    /// <summary>The health check reports Degraded when a pending message is older than this.</summary>
    public TimeSpan MaxPendingAge { get; init; } = TimeSpan.FromMinutes(5);
}
