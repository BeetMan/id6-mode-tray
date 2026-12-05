namespace ID6ModeTray;

/// <summary>
/// Matches MQTT publish confirmations to the message being waited on.
/// The broker may confirm a message before Publish() returns its id, so
/// confirmations that arrive early are remembered instead of dropped.
/// </summary>
internal sealed class PublishAcknowledgement : IDisposable
{
    private readonly object sync = new();
    private readonly HashSet<ushort> acknowledged = [];
    private readonly ManualResetEventSlim signal = new(false);
    private int expected = -1;
    private bool disposed;

    public void OnPublished(ushort messageId, bool isPublished)
    {
        if (!isPublished)
        {
            return;
        }

        lock (sync)
        {
            if (disposed)
            {
                return;
            }

            acknowledged.Add(messageId);
            if (expected == messageId)
            {
                signal.Set();
            }
        }
    }

    public bool Wait(ushort messageId, TimeSpan timeout)
    {
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            expected = messageId;
            if (acknowledged.Contains(messageId))
            {
                return true;
            }

            signal.Reset();
        }

        return signal.Wait(timeout);
    }

    public void Dispose()
    {
        lock (sync)
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
        }

        signal.Dispose();
    }
}
