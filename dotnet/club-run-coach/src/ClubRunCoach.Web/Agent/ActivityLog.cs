namespace ClubRunCoach.Web.Agent;

/// <summary>
/// The tool calls for one conversation, in the order they happened.
/// </summary>
/// <remarks>
/// Middleware writes to it off the render thread, so it's guarded by a lock and raises
/// <see cref="Changed"/> for the UI to re-render.
/// </remarks>
public sealed class ActivityLog
{
    /// <summary>Length of <see cref="ActivityEntry.ResultPreview"/>.</summary>
    public const int PreviewLength = 200;

    private readonly Lock _lock = new();

    // Each entry remembers which user message (send) it belongs to, so LastCycle only looks at the current one.
    private readonly List<(ActivityEntry Entry, int Send)> _entries = [];
    private int _send;
    private string? _approvedCallId;

    /// <summary>Raised after any change.</summary>
    public event Action? Changed;

    /// <summary>Gets a snapshot of the entries.</summary>
    public IReadOnlyList<ActivityEntry> Entries
    {
        get
        {
            using (_lock.EnterScope())
                return [.. _entries.Select(e => e.Entry)];
        }
    }

    /// <summary>
    /// Gets the number added to <c>FunctionInvocationContext.Iteration + 1</c> to get the cycle.
    /// </summary>
    /// <remarks>
    /// The iteration count restarts at 0 when a run resumes after an approval, so the resume
    /// continues numbering from the last recorded cycle.
    /// </remarks>
    public int CycleOffset { get; private set; }

    /// <summary>Gets the layer that stopped the latest run, if any.</summary>
    public StopInfo? Stopped { get; private set; }

    /// <summary>Gets the highest cycle recorded for the current user message, or 0.</summary>
    public int LastCycle
    {
        get
        {
            using (_lock.EnterScope())
                return _entries.Where(e => e.Send == _send).Select(e => e.Entry.Cycle).DefaultIfEmpty(0).Max();
        }
    }

    /// <summary>
    /// Gets the cycle number for a tool call that is about to run.
    /// </summary>
    /// <param name="iteration">The framework's loop iteration for the call, starting at 0.</param>
    /// <param name="callId">The call ID, used to spot the call a human just approved.</param>
    /// <returns>The cycle, starting at 1 for each user message.</returns>
    /// <remarks>
    /// The framework runs an approved call at iteration 0 and then starts its loop at 0 again, so the
    /// approved call takes the next cycle and the offset moves on by one for the calls after it.
    /// </remarks>
    public int NextCycle(int iteration, string? callId)
    {
        using (_lock.EnterScope())
        {
            var cycle = CycleOffset + iteration + 1;
            if (_approvedCallId is not null && callId == _approvedCallId)
            {
                _approvedCallId = null;
                CycleOffset++;
            }

            return cycle;
        }
    }

    /// <summary>
    /// Adds an entry to the current user message.
    /// </summary>
    /// <param name="entry">The entry to add.</param>
    public void Add(ActivityEntry entry)
    {
        using (_lock.EnterScope())
            _entries.Add((entry, _send));
        Changed?.Invoke();
    }

    /// <summary>
    /// Records that a layer stopped the run.
    /// </summary>
    /// <param name="stop">The layer and reason.</param>
    public void Stop(StopInfo stop)
    {
        Stopped = stop;
        Changed?.Invoke();
    }

    /// <summary>
    /// Removes entries still waiting for a human decision, before the run resumes.
    /// </summary>
    public void RemoveAwaitingApproval()
    {
        using (_lock.EnterScope())
            _entries.RemoveAll(e => e.Entry.Status == ActivityStatus.AwaitingApproval);
        Changed?.Invoke();
    }

    /// <summary>
    /// Continues cycle numbering from the last recorded cycle, for a run that resumes after an approval.
    /// </summary>
    /// <param name="approvedCallId">The ID of the call the human approved, or <see langword="null"/> after a rejection.</param>
    public void BeginResume(string? approvedCallId = null)
    {
        var last = LastCycle;
        using (_lock.EnterScope())
        {
            CycleOffset = last;
            _approvedCallId = approvedCallId;
        }
    }

    /// <summary>
    /// Clears the stop signal and starts cycle numbering again at 1, before a new user message.
    /// </summary>
    public void BeginSend()
    {
        using (_lock.EnterScope())
        {
            _send++;
            CycleOffset = 0;
            _approvedCallId = null;
        }

        Stopped = null;
        Changed?.Invoke();
    }

    /// <summary>
    /// Removes every entry and the stop signal.
    /// </summary>
    public void Clear()
    {
        using (_lock.EnterScope())
        {
            _entries.Clear();
            CycleOffset = 0;
            _approvedCallId = null;
        }

        Stopped = null;
        Changed?.Invoke();
    }
}
