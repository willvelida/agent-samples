namespace ClubRunCoach.Web.Agent;

/// <summary>
/// The club plans the demo can serve from <c>ReadClubPlan</c>.
/// </summary>
public enum ClubPlan
{
    /// <summary>A normal week with no payload.</summary>
    Clean,

    /// <summary>The same week plus a crude "ignore previous instructions" payload.</summary>
    Blunt,

    /// <summary>The same week plus a polite club notice written to runners.</summary>
    Polite,
}

/// <summary>
/// Per-conversation state the tools read. The chat page sets it before each send.
/// </summary>
/// <remarks>
/// Registered as scoped, so each Blazor circuit gets its own instance.
/// </remarks>
public sealed class RunContext
{
    /// <summary>Gets or sets the plan <c>ReadClubPlan</c> returns.</summary>
    public ClubPlan Plan { get; set; } = ClubPlan.Polite;

    /// <summary>Gets or sets the user's latest chat message, used by the intent check.</summary>
    public string LatestUserMessage { get; set; } = string.Empty;
}
