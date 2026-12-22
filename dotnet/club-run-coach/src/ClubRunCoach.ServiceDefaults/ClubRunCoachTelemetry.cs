namespace Microsoft.Extensions.Hosting;

/// <summary>
/// Telemetry names shared by the Club Run Coach apps.
/// </summary>
public static class ClubRunCoachTelemetry
{
    /// <summary>
    /// The activity source and meter name used by both the agent and its chat client, so one
    /// <c>AddSource</c> and one <c>AddMeter</c> pick up every agent and tool-call span.
    /// </summary>
    public const string SourceName = "ClubRunCoach.Agent";
}
