using System.Collections.Concurrent;
using System.Threading.Channels;

namespace Billable.Common.Outbox;

/// <summary>
/// Wakes a module's outbox processor right after a save wrote outbox rows, so delivery takes milliseconds
/// instead of a polling interval. Only within this process; other instances still find the rows by polling.
/// </summary>
internal sealed class OutboxSignal
{
    private readonly ConcurrentDictionary<Type, Channel<bool>> _channels = new();

    public void Notify(Type contextType) => ChannelFor(contextType).Writer.TryWrite(true);

    /// <summary>Returns when notified or when <paramref name="timeout"/> has passed, whichever comes first.</summary>
    public async Task WaitAsync(Type contextType, TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeout);

        try
        {
            await ChannelFor(contextType).Reader.ReadAsync(timeoutSource.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Timed out: poll.
        }
    }

    // Capacity 1, extra notifications dropped: "there is work" needs to be said only once.
    private Channel<bool> ChannelFor(Type contextType) =>
        _channels.GetOrAdd(contextType, _ => Channel.CreateBounded<bool>(
            new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite }));
}
