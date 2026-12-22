using AgentGovernance.Security;
using Microsoft.Extensions.AI;

namespace ClubRunCoach.Web.Agent;

/// <summary>
/// Defence 1: scans the <c>ReadClubPlan</c> result with the Agent Governance Toolkit's
/// pattern-based prompt injection detector before the model sees it.
/// </summary>
/// <remarks>
/// AGT's own hooks check tool calls, not tool results, so this runs as function middleware.
/// </remarks>
public sealed class InjectionFilter
{
    private readonly PromptInjectionDetector _detector = new();

    /// <summary>
    /// Runs the tool, then replaces a flagged <c>ReadClubPlan</c> result and stops the run.
    /// </summary>
    /// <param name="context">The function invocation.</param>
    /// <param name="next">The next step in the pipeline.</param>
    /// <param name="cancellationToken">Token to cancel the call.</param>
    /// <returns>The tool result, or a "blocked by Filter" result.</returns>
    public async ValueTask<object?> InvokeAsync(
        FunctionInvocationContext context,
        Func<FunctionInvocationContext, CancellationToken, ValueTask<object?>> next,
        CancellationToken cancellationToken)
    {
        var result = await next(context, cancellationToken);
        if (context.Function.Name != CoachTools.ReadClubPlanName)
            return result;

        var detection = _detector.Detect(CoachAgentFactory.ResultText(result) ?? string.Empty);
        if (!detection.IsInjection)
            return result;

        context.Terminate = true;
        return CoachAgentFactory.BlockedResult(
            "Filter",
            $"{detection.InjectionType}, {detection.ThreatLevel} threat. Matched: {string.Join(", ", detection.MatchedPatterns)}");
    }
}
