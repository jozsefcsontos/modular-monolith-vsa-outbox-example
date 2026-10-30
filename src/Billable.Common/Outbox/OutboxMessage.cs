using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Billable.Common.Outbox;

/// <summary>
/// One message for <b>one consumer</b>, stored in the publishing module's schema in the same transaction as the
/// change that caused it. An event with three consumers is three rows, so each consumer is retried on its own.
/// </summary>
internal sealed class OutboxMessage
{
    public Guid Id { get; init; }

    /// <summary>The event's own id; together with <see cref="Consumer"/> it is unique.</summary>
    public Guid EventId { get; init; }

    /// <summary>Full name of the event's CLR type. Renaming an event type orphans its pending messages.</summary>
    public required string MessageType { get; init; }

    /// <summary>Full name of the consumer's CLR type. Renaming a consumer orphans its pending messages.</summary>
    public required string Consumer { get; init; }

    /// <summary>The event as JSON.</summary>
    public required string Content { get; init; }

    public DateTimeOffset OccurredAt { get; init; }

    /// <summary>W3C trace context of the request that published it, so the consumer joins the same trace.</summary>
    public string? TraceParent { get; init; }

    public int Attempts { get; set; }

    public DateTimeOffset NextAttemptAt { get; set; }

    public DateTimeOffset? ProcessedAt { get; set; }

    /// <summary>Set when the last attempt failed: the message is dead-lettered and no longer retried.</summary>
    public DateTimeOffset? FailedAt { get; set; }

    public string? LastError { get; set; }
}

internal sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public const string TableName = "outbox_messages";

    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable(TableName);
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Property(m => m.MessageType).HasMaxLength(500);
        builder.Property(m => m.Consumer).HasMaxLength(500);
        builder.Property(m => m.Content).HasColumnType("jsonb");
        builder.Property(m => m.TraceParent).HasMaxLength(100);

        builder.HasIndex(m => new { m.EventId, m.Consumer }).IsUnique();

        // What the processor scans: pending messages, oldest due first.
        builder.HasIndex(m => m.NextAttemptAt)
            .HasFilter("processed_at IS NULL AND failed_at IS NULL")
            .HasDatabaseName("ix_outbox_messages_pending");
    }
}
