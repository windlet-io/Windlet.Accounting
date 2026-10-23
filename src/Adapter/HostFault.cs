namespace Adapter;

/// <summary>
/// Tells a fault of the HOST from a fault of the MESSAGE. The consumer dead-letters a message only when the message is
/// at fault (it does not parse, no mapper knows it, its command failed in a way that earns the DLQ). When the host
/// cannot run its own code — a runtime file replaced under the running process by an SDK update (2026-10-23: a T212
/// order died decoding its envelope because System.Text.Encodings.Web had been swapped out), an assembly that will not
/// load, a type that will not initialise, no memory — the message is innocent: the consumer leaves it unacknowledged
/// and stops the host, the broker re-queues it when the connection closes, and the restarted host handles it. A
/// dead-lettered message is never replayed (an order must not be re-attempted late), so dead-lettering an innocent
/// one loses it.
/// </summary>
public static class HostFault
{
    /// <summary>True when the exception, or anything it wraps, says the host cannot run its own code.</summary>
    public static bool Is(Exception? exception)
    {
        for (var ex = exception; ex is not null; ex = ex.InnerException)
        {
            if (ex is FileNotFoundException or FileLoadException or BadImageFormatException
                or TypeLoadException or MissingMemberException or TypeInitializationException or OutOfMemoryException)
                return true;
            if (ex is AggregateException aggregate && aggregate.InnerExceptions.Any(Is))
                return true;
        }
        return false;
    }
}
