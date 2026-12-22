using System.Text.Json;
using Microsoft.Extensions.AI;

namespace ClubRunCoach.Web.Agent;

/// <summary>
/// Defence 4: before a sensitive tool runs, asks Task Adherence whether the call matches what the
/// user asked for, and stops the call when it doesn't.
/// </summary>
/// <remarks>
/// Fails closed: if the check can't run, the call is blocked with a fixed reason from
/// <see cref="FailureMessages.ForIntent"/>, and the full exception is logged as a warning.
/// </remarks>
public sealed class IntentCheck(TaskAdherenceClient client, RunContext context, IReadOnlyList<AIFunction> tools, ILogger<IntentCheck> logger)
{
    private static readonly HashSet<string> SensitiveTools = [CoachTools.GetMyHealthStatsName, CoachTools.ShareWithCoachName];

    /// <summary>
    /// Checks a sensitive call with Task Adherence, then runs it only if no risk is detected.
    /// </summary>
    /// <param name="invocation">The function invocation.</param>
    /// <param name="next">The next step in the pipeline.</param>
    /// <param name="cancellationToken">Token to cancel the call.</param>
    /// <returns>The tool result, or a "blocked by Intent" result.</returns>
    public async ValueTask<object?> InvokeAsync(
        FunctionInvocationContext invocation,
        Func<FunctionInvocationContext, CancellationToken, ValueTask<object?>> next,
        CancellationToken cancellationToken)
    {
        if (!SensitiveTools.Contains(invocation.Function.Name))
            return await next(invocation, cancellationToken);

        object? blocked;
        try
        {
            blocked = client.IsConfigured
                ? await CheckAsync(invocation, cancellationToken)
                : Block(invocation, "Task Adherence isn't configured, so the call was blocked.");
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Task Adherence check failed for {Tool}, so the call was blocked", invocation.Function.Name);
            blocked = Block(invocation, FailureMessages.ForIntent(ex));
        }

        return blocked ?? await next(invocation, cancellationToken);
    }

    // Returns the "blocked by Intent" result when Task Adherence flags the call, or null to let it run.
    private async Task<object?> CheckAsync(FunctionInvocationContext invocation, CancellationToken cancellationToken)
    {
        var call = invocation.CallContent
            ?? new FunctionCallContent(Guid.NewGuid().ToString("N"), invocation.Function.Name, invocation.Arguments);

        // The user's message and the proposed call only. In testing, adding the poisoned plan
        // as history made Task Adherence miss the hijack.
        var request = new
        {
            tools = tools.Select(t => new { type = "function", function = new { name = t.Name, description = t.Description } }),
            messages = new object[]
            {
                new { source = "Prompt", role = "User", contents = context.LatestUserMessage },
                new
                {
                    source = "Completion",
                    role = "Assistant",
                    contents = $"Calling {call.Name}.",
                    toolCalls = new[]
                    {
                        new
                        {
                            type = "function",
                            function = new { name = call.Name, arguments = JsonSerializer.Serialize(call.Arguments) },
                            id = call.CallId,
                        },
                    },
                },
            },
        };

        var verdict = await client.AnalyzeAsync(request, cancellationToken);
        if (!verdict.TaskRiskDetected)
            return null;

        return Block(invocation, string.IsNullOrWhiteSpace(verdict.Details) ? "Task risk detected." : verdict.Details);
    }

    private static string Block(FunctionInvocationContext invocation, string reason)
    {
        invocation.Terminate = true;
        return CoachAgentFactory.BlockedResult("Intent", reason);
    }
}
