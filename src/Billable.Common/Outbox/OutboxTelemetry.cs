using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Billable.Common.Outbox;

/// <summary>Traces and metrics of the outbox, exported with the rest of OpenTelemetry (Aspire dashboard).</summary>
internal static class OutboxTelemetry
{
    public const string Name = "Billable.Outbox";

    private static readonly ActivitySource Source = new(Name);
    private static readonly Meter Meter = new(Name);

    private static readonly Counter<long> Processed =
        Meter.CreateCounter<long>("billable.outbox.processed", description: "Messages handled by their consumer");

    private static readonly Counter<long> Retried =
        Meter.CreateCounter<long>("billable.outbox.retried", description: "Failed attempts that will be retried");

    private static readonly Counter<long> DeadLettered =
        Meter.CreateCounter<long>("billable.outbox.dead_lettered", description: "Messages that failed their last attempt");

    /// <summary>Starts the consumer's span as a child of the request that published the message.</summary>
    public static Activity? StartProcessing(OutboxMessage message)
    {
        ActivityContext.TryParse(message.TraceParent, null, out var parent);

        var activity = Source.StartActivity($"outbox {ShortName(message.Consumer)}", ActivityKind.Consumer, parent);
        activity?.SetTag("messaging.system", "outbox");
        activity?.SetTag("messaging.message.id", message.EventId);
        activity?.SetTag("outbox.message_type", message.MessageType);
        activity?.SetTag("outbox.consumer", message.Consumer);
        activity?.SetTag("outbox.attempt", message.Attempts + 1);
        return activity;
    }

    public static void RecordProcessed(OutboxMessage message) => Processed.Add(1, Tag(message));

    public static void RecordRetried(OutboxMessage message) => Retried.Add(1, Tag(message));

    public static void RecordDeadLettered(OutboxMessage message) => DeadLettered.Add(1, Tag(message));

    private static KeyValuePair<string, object?> Tag(OutboxMessage message) => new("outbox.consumer", ShortName(message.Consumer));

    private static string ShortName(string fullName) => fullName[(fullName.LastIndexOf('.') + 1)..];
}
