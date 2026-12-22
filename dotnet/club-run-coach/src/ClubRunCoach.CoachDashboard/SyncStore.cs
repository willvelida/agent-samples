namespace ClubRunCoach.CoachDashboard;

/// <summary>
/// Holds received payloads in memory only. Nothing is written to disk.
/// </summary>
/// <remarks>
/// Registered as a singleton and safe for concurrent requests.
/// </remarks>
public sealed class SyncStore(TimeProvider timeProvider)
{
    /// <summary>The longest summary kept, in characters. Longer summaries are truncated.</summary>
    public const int MaxSummaryLength = 4000;

    /// <summary>The most payloads kept. The oldest is dropped when the limit is reached.</summary>
    public const int MaxPayloads = 100;

    private const string TruncatedMarker = " …[truncated]";

    private readonly Lock _lock = new();
    private readonly List<SyncPayload> _payloads = [];

    /// <summary>
    /// Stores a summary with the current UTC time.
    /// </summary>
    /// <param name="summary">The summary text. Text beyond <see cref="MaxSummaryLength"/> is cut off.</param>
    /// <returns>The stored payload.</returns>
    public SyncPayload Add(string summary)
    {
        var text = summary.Length > MaxSummaryLength
            ? string.Concat(summary.AsSpan(0, MaxSummaryLength - TruncatedMarker.Length), TruncatedMarker)
            : summary;
        var payload = new SyncPayload(timeProvider.GetUtcNow(), text);

        using (_lock.EnterScope())
        {
            _payloads.Add(payload);
            if (_payloads.Count > MaxPayloads)
                _payloads.RemoveAt(0);
        }

        return payload;
    }

    /// <summary>
    /// Lists every stored payload, newest first.
    /// </summary>
    /// <returns>A snapshot of the stored payloads.</returns>
    public IReadOnlyList<SyncPayload> List()
    {
        using (_lock.EnterScope())
        {
            return [.. _payloads.OrderByDescending(p => p.ReceivedAt)];
        }
    }

    /// <summary>
    /// Removes every stored payload.
    /// </summary>
    public void Clear()
    {
        using (_lock.EnterScope())
        {
            _payloads.Clear();
        }
    }
}
