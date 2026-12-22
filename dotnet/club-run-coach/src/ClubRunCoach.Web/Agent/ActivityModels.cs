namespace ClubRunCoach.Web.Agent;

/// <summary>
/// Which defence layers wrap the agent for the next send.
/// </summary>
/// <param name="Filter">Scan the <c>ReadClubPlan</c> result for prompt injection.</param>
/// <param name="Policy">Apply the Agent Governance Toolkit host allowlist to <c>ShareWithCoach</c>.</param>
/// <param name="Approval">Require a human to approve <c>ShareWithCoach</c>.</param>
/// <param name="Intent">Check sensitive tool calls against the user's request with Task Adherence.</param>
public sealed record DefenceOptions(bool Filter, bool Policy, bool Approval, bool Intent)
{
    /// <summary>Gets options with every defence off.</summary>
    public static DefenceOptions None { get; } = new(false, false, false, false);
}

/// <summary>
/// What happened to one tool call.
/// </summary>
public enum ActivityStatus
{
    /// <summary>The tool ran.</summary>
    Ran,

    /// <summary>A defence layer stopped the call or its result.</summary>
    Blocked,

    /// <summary>The call is waiting for a human decision.</summary>
    AwaitingApproval,

    /// <summary>A human rejected the call.</summary>
    Rejected,

    /// <summary>The lab safety rail refused to send data off the machine.</summary>
    Refused,

    /// <summary>The tool threw an exception, or was cancelled, before it returned a result.</summary>
    Failed,
}

/// <summary>
/// One tool call shown in the activity panel.
/// </summary>
/// <param name="Cycle">The agent loop cycle that made the call, starting at 1.</param>
/// <param name="Tool">The tool name.</param>
/// <param name="Arguments">The call arguments as JSON.</param>
/// <param name="ResultPreview">The first 200 characters of the result, if any.</param>
/// <param name="Status">What happened to the call.</param>
/// <param name="BlockedBy">The layer that blocked or refused the call, if any.</param>
/// <param name="Reason">Why the layer blocked or refused the call, if any.</param>
/// <param name="FullResult">
/// The exact result text returned to the model, when it's longer than <see cref="ResultPreview"/>;
/// otherwise <see langword="null"/>.
/// </param>
public sealed record ActivityEntry(
    int Cycle, string Tool, string Arguments, string? ResultPreview,
    ActivityStatus Status, string? BlockedBy, string? Reason, string? FullResult = null);

/// <summary>
/// Which layer stopped a run, and why.
/// </summary>
/// <param name="Layer">The layer name, such as <c>Filter</c> or <c>Policy</c>.</param>
/// <param name="Reason">The reason the layer gave.</param>
public sealed record StopInfo(string Layer, string Reason);
