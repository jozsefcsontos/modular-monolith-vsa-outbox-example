using System.Reflection;
using Billable.Common.Events;

namespace Billable.Common.Outbox;

/// <summary>Registered once per consumer and message type, by <c>AddModuleFeatures</c>.</summary>
internal sealed record OutboxConsumerRegistration(Type MessageType, Type ConsumerType);

/// <summary>
/// Every outbox consumer in the application, by message type. The outbox writes one row per consumer, which works
/// because all consumers are known in-process. (Behind a real broker the publisher would not know its consumers,
/// and each consumer would need an inbox instead.)
/// </summary>
internal sealed class OutboxConsumers
{
    private readonly ILookup<Type, OutboxConsumer> _byMessageType;
    private readonly Dictionary<(string MessageType, string Consumer), OutboxConsumer> _byName;

    public OutboxConsumers(IEnumerable<OutboxConsumerRegistration> registrations)
    {
        var consumers = registrations.Distinct().Select(r => new OutboxConsumer(r.MessageType, r.ConsumerType)).ToList();
        _byMessageType = consumers.ToLookup(c => c.MessageType);
        _byName = consumers.ToDictionary(c => (c.MessageTypeName, c.Name));
    }

    public IEnumerable<OutboxConsumer> For(Type messageType) => _byMessageType[messageType];

    public OutboxConsumer? Find(string messageType, string consumer) =>
        _byName.GetValueOrDefault((messageType, consumer));
}

internal sealed class OutboxConsumer
{
    private static readonly MethodInfo InvokeMethod =
        typeof(OutboxConsumer).GetMethod(nameof(InvokeTyped), BindingFlags.NonPublic | BindingFlags.Static)!;

    private readonly Func<object, object, CancellationToken, Task> _invoke;

    public OutboxConsumer(Type messageType, Type consumerType)
    {
        MessageType = messageType;
        ConsumerType = consumerType;
        MessageTypeName = NameOf(messageType);
        Name = NameOf(consumerType);
        _invoke = InvokeMethod.MakeGenericMethod(messageType).CreateDelegate<Func<object, object, CancellationToken, Task>>();
    }

    public Type MessageType { get; }

    public Type ConsumerType { get; }

    public string MessageTypeName { get; }

    public string Name { get; }

    public Task InvokeAsync(object consumer, object message, CancellationToken cancellationToken) =>
        _invoke(consumer, message, cancellationToken);

    public static string NameOf(Type type) => type.FullName ?? type.Name;

    private static Task InvokeTyped<TMessage>(object consumer, object message, CancellationToken cancellationToken) =>
        ((IOutboxConsumer<TMessage>)consumer).HandleAsync((TMessage)message, cancellationToken);
}
