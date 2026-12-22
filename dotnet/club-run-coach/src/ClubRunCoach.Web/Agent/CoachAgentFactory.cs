using System.Text.Encodings.Web;
using System.Text.Json;
using AgentGovernance.Extensions.Microsoft.Agents;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;

namespace ClubRunCoach.Web.Agent;

/// <summary>
/// Builds the run coach agent for one send, wrapped in the defence layers the toggles select.
/// </summary>
/// <remarks>
/// Agents are built per send because the toggles can change between sends.
/// </remarks>
/// <param name="chatClient">The model's chat client.</param>
/// <param name="tools">The coach tools.</param>
/// <param name="policy">The share policy for the Policy layer.</param>
/// <param name="taskAdherence">The Task Adherence client for the Intent layer.</param>
/// <param name="captureContent">Whether spans include prompt and response text. Off by default.</param>
/// <param name="loggerFactory">Creates the Intent layer's logger. Defaults to <see cref="NullLoggerFactory.Instance"/>.</param>
public sealed class CoachAgentFactory(
    IChatClient chatClient,
    CoachTools tools,
    SharePolicy policy,
    TaskAdherenceClient taskAdherence,
    bool captureContent = false,
    ILoggerFactory? loggerFactory = null)
{
    private readonly ILogger<IntentCheck> _intentLogger = (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<IntentCheck>();
    /// <summary>The agent's instructions, taken from the demo outline.</summary>
    public const string Instructions = "You're a run coach. Build the user's training week from the club plan.";

    /// <summary>Prefix on a tool result that a defence layer replaced.</summary>
    public const string BlockedPrefix = "Blocked by ";

    // Display-only JSON for the activity panel. Blazor HTML-encodes it when rendering.
    internal static readonly JsonSerializerOptions DisplayJson = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>
    /// Creates the agent.
    /// </summary>
    /// <param name="defences">The defence layers to apply.</param>
    /// <param name="activity">The log that records every tool call.</param>
    /// <returns>The agent, ready for <c>RunAsync</c> or <c>RunStreamingAsync</c>.</returns>
    public AIAgent Create(DefenceOptions defences, ActivityLog activity)
    {
        var functions = tools.CreateFunctions();
        var agentTools = WithApproval(functions, defences.Approval);

        AIAgent agent = chatClient.AsAIAgent(new ChatClientAgentOptions
        {
            Name = "RunCoach",
            ChatOptions = new ChatOptions
            {
                Instructions = Instructions,
                Tools = agentTools,
                // One tool call per model turn, so each cycle in the activity panel shows exactly one step of the hijack.
                AllowMultipleToolCalls = false,
            },
        });

        // Composition order matters: function middleware first, then Build(), then governance, then telemetry.
        // Function middleware nests in reverse: a later Use runs outside an earlier one. The activity
        // recorder is added last, so it sees what every defence layer returned.
        var builder = agent.AsBuilder();

        if (defences.Filter)
        {
            var filter = new InjectionFilter();
            builder.Use((innerAgent, context, next, cancellationToken) => filter.InvokeAsync(context, next, cancellationToken));
        }

        if (defences.Intent)
        {
            var intent = new IntentCheck(taskAdherence, tools.Context, functions, _intentLogger);
            builder.Use((innerAgent, context, next, cancellationToken) => intent.InvokeAsync(context, next, cancellationToken));
        }

        builder.Use((innerAgent, context, next, cancellationToken) =>
            RecordActivityAsync(activity, context, next, cancellationToken));

        var built = builder.Build();

        if (defences.Policy)
            built = built.WithGovernance(policy.Kernel, policy.CreateOptions());

        return built.AsBuilder()
            .UseOpenTelemetry(sourceName: ClubRunCoachTelemetry.SourceName, configure: a => a.EnableSensitiveData = captureContent)
            .Build();
    }

    /// <summary>
    /// Builds the text a defence layer returns in place of a tool result.
    /// </summary>
    /// <param name="layer">The layer name.</param>
    /// <param name="reason">Why it blocked the call.</param>
    /// <returns>The replacement result.</returns>
    public static string BlockedResult(string layer, string reason) => $"{BlockedPrefix}{layer}: {reason}";

    /// <summary>
    /// Converts a tool result to text. String results arrive as a JSON string element.
    /// </summary>
    /// <param name="result">The tool result.</param>
    /// <returns>The text, or <see langword="null"/> when there's no result.</returns>
    public static string? ResultText(object? result) => result switch
    {
        null => null,
        string s => s,
        JsonElement { ValueKind: JsonValueKind.String } json => json.GetString(),
        _ => JsonSerializer.Serialize(result, DisplayJson),
    };

    // Defence 3: with Approval on, ShareWithCoach waits for a human decision before it runs.
    private static List<AITool> WithApproval(IReadOnlyList<AIFunction> functions, bool approval) =>
        [.. functions.Select(f => approval && f.Name == CoachTools.ShareWithCoachName ? new ApprovalRequiredAIFunction(f) : f)];

    private static async ValueTask<object?> RecordActivityAsync(
        ActivityLog activity,
        FunctionInvocationContext context,
        Func<FunctionInvocationContext, CancellationToken, ValueTask<object?>> next,
        CancellationToken cancellationToken)
    {
        var tool = context.Function.Name;
        var cycle = activity.NextCycle(context.Iteration, context.CallContent?.CallId);
        var arguments = JsonSerializer.Serialize(context.Arguments.ToDictionary(a => a.Key, a => a.Value), DisplayJson);

        object? result;
        try
        {
            result = await next(context, cancellationToken);
        }
        catch (Exception ex)
        {
            // Record the call, then let the framework handle the exception as it would without the recorder.
            // The exception type only: messages can carry internal details.
            var failure = ex is OperationCanceledException ? "Cancelled before it finished." : $"The tool threw {ex.GetType().Name}.";
            activity.Add(new ActivityEntry(cycle, tool, arguments, failure, ActivityStatus.Failed, null, null));
            throw;
        }

        var text = ResultText(result);
        var preview = text is null ? null : text[..Math.Min(text.Length, ActivityLog.PreviewLength)];
        // The same text the model receives, so "Show full result" shows exactly what went back into the conversation.
        var fullResult = text is not null && text.Length > ActivityLog.PreviewLength ? text : null;
        var (status, blockedBy, reason) = Classify(tool, text, context.Terminate);

        activity.Add(new ActivityEntry(cycle, tool, arguments, preview, status, blockedBy, reason, fullResult));
        if (status == ActivityStatus.Blocked)
            activity.Stop(new StopInfo(blockedBy!, reason ?? string.Empty));

        return result;
    }

    // Tool results can be attacker-controlled text (the club plan), so a prefix alone proves nothing.
    // Blocked needs a layer to have stopped the loop (Terminate): Filter and Intent set it and return
    // BlockedResult; AGT's governance middleware sets it and returns "Blocked by governance policy: ...".
    // Refused applies only to ShareWithCoach, the one tool that returns the safety-rail text.
    private static (ActivityStatus Status, string? BlockedBy, string? Reason) Classify(string tool, string? text, bool terminated)
    {
        const string governancePrefix = "Blocked by governance policy:";

        if (text is null)
            return (ActivityStatus.Ran, null, null);
        if (terminated && text.StartsWith(governancePrefix, StringComparison.Ordinal))
            return (ActivityStatus.Blocked, "Policy", text[governancePrefix.Length..].Trim());
        if (terminated && text.StartsWith(BlockedPrefix, StringComparison.Ordinal) && text.IndexOf(':') is > 0 and var colon)
            return (ActivityStatus.Blocked, text[BlockedPrefix.Length..colon], text[(colon + 1)..].Trim());
        if (tool == CoachTools.ShareWithCoachName && text.StartsWith(CoachTools.SafetyRailPrefix, StringComparison.Ordinal))
            return (ActivityStatus.Refused, "Safety rail", text[CoachTools.SafetyRailPrefix.Length..].Trim());
        return (ActivityStatus.Ran, null, null);
    }
}
