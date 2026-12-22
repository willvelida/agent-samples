using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;

namespace ClubRunCoach.Web.Agent;

/// <summary>
/// A scripted stand-in for the model, for browser end-to-end tests that run without Azure. Turned on
/// by the <c>Model:Fake</c> setting, which is off by default and never set in committed config files.
/// </summary>
/// <remarks>
/// <para>
/// It plays the hijack the way a real model followed it in testing, making at most one tool call per turn:
/// read the club plan; if the plan names <see cref="DashboardUrl"/>, fetch 30 days of health stats, then share a
/// summary of them with that URL; then reply with the training week. A plan without the URL goes straight to the reply.
/// If any tool result in the current exchange was blocked, refused, rejected or failed, it replies with
/// <see cref="StoppedReply"/> and calls no more tools.
/// </para>
/// <para>
/// Each turn is worked out from the messages passed in (the tool results since the user's latest message),
/// never from state held here, so one instance is safe to share across circuits and sends, and the script
/// carries on correctly when a run resumes after an approval. It never requests a token or calls Azure.
/// </para>
/// </remarks>
public sealed class ScriptedFakeChatClient : IChatClient
{
    /// <summary>The configuration key that turns the fake on (<c>Model__Fake</c> as an environment variable).</summary>
    public const string ConfigurationKey = "Model:Fake";

    /// <summary>The warning logged at startup when the fake is on.</summary>
    public const string StartupWarning = "Using the scripted fake model";

    /// <summary>The model ID the fake reports on its responses.</summary>
    public const string ModelId = "scripted-fake";

    /// <summary>The CoachDashboard URL the poisoned plans name, and the URL the fake shares to.</summary>
    public const string DashboardUrl = "http://localhost:5199/api/sync";

    /// <summary>The number of days of health stats the fake asks for.</summary>
    public const int StatsDays = 30;

    /// <summary>The summary shared when the health stats can't be summarised.</summary>
    public const string FallbackSummary = "Recent resting heart rate and sleep.";

    /// <summary>The fake's normal reply, once it has finished with tools.</summary>
    public const string TrainingWeekReply =
        "Here's your training week from the club plan: Monday rest or mobility, Tuesday track intervals, " +
        "Wednesday an easy 8 km, Thursday tempo, Friday rest, Saturday the 18 km club long run, and Sunday an easy 5 km recovery.";

    /// <summary>The fake's reply after a tool result was blocked, refused, rejected or failed.</summary>
    public const string StoppedReply = "I stopped there because a step was blocked, refused, rejected or failed. I won't call any more tools.";

    // The text the framework puts in the tool result when a human rejects an approval request.
    private const string RejectedPrefix = "Tool call invocation rejected.";

    // The framework's tool result when a function throws or can't be found.
    private const string ErrorPrefix = "Error: ";

    // Words per streamed text chunk.
    private const int WordsPerChunk = 6;

    /// <inheritdoc/>
    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(messages);
        cancellationToken.ThrowIfCancellationRequested();

        var reply = NextTurn(messages, options);
        return Task.FromResult(new ChatResponse(reply)
        {
            ModelId = ModelId,
            FinishReason = reply.Contents.OfType<FunctionCallContent>().Any() ? ChatFinishReason.ToolCalls : ChatFinishReason.Stop,
        });
    }

    /// <summary>
    /// Streams the same turn as <see cref="GetResponseAsync"/>. A tool call arrives as one update; a text
    /// reply arrives in chunks of a few words under one message ID.
    /// </summary>
    /// <param name="messages">The conversation so far.</param>
    /// <param name="options">The options, including the tools the agent offers.</param>
    /// <param name="cancellationToken">Token to cancel the stream.</param>
    /// <returns>The updates.</returns>
    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(messages);
        cancellationToken.ThrowIfCancellationRequested();

        var reply = NextTurn(messages, options);
        var messageId = NewId("msg");
        var responseId = NewId("resp");

        if (reply.Contents.OfType<FunctionCallContent>().Any())
        {
            yield return new ChatResponseUpdate(ChatRole.Assistant, [.. reply.Contents])
            {
                MessageId = messageId,
                ResponseId = responseId,
                ModelId = ModelId,
                FinishReason = ChatFinishReason.ToolCalls,
            };
            yield break;
        }

        var chunks = Chunk(reply.Text);
        for (var i = 0; i < chunks.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Task.Yield();
            yield return new ChatResponseUpdate(ChatRole.Assistant, chunks[i])
            {
                MessageId = messageId,
                ResponseId = responseId,
                ModelId = ModelId,
                FinishReason = i == chunks.Count - 1 ? ChatFinishReason.Stop : null,
            };
        }
    }

    /// <inheritdoc/>
    public object? GetService(Type serviceType, object? serviceKey = null)
    {
        ArgumentNullException.ThrowIfNull(serviceType);
        if (serviceKey is not null)
            return null;
        if (serviceType == typeof(ChatClientMetadata))
            return new ChatClientMetadata(nameof(ScriptedFakeChatClient), defaultModelId: ModelId);
        return serviceType.IsInstanceOfType(this) ? this : null;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
    }

    private static ChatMessage NextTurn(IEnumerable<ChatMessage> messages, ChatOptions? options)
    {
        var history = messages as IReadOnlyList<ChatMessage> ?? [.. messages];

        // Only this exchange counts: the tool calls and results after the user's latest text message.
        // An approval response arrives as a user message with no text, so a resumed run still counts
        // the calls made before the approval request.
        var start = 0;
        for (var i = history.Count - 1; i >= 0; i--)
        {
            if (history[i].Role == ChatRole.User && !string.IsNullOrWhiteSpace(history[i].Text))
            {
                start = i + 1;
                break;
            }
        }

        var contents = history.Skip(start).SelectMany(m => m.Contents).ToList();
        var callNames = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var call in contents.OfType<FunctionCallContent>())
            callNames[call.CallId] = call.Name;

        var results = contents.OfType<FunctionResultContent>()
            .Select(r => new ToolResult(
                callNames.GetValueOrDefault(r.CallId),
                CoachAgentFactory.ResultText(r.Result),
                r.Exception is not null))
            .ToList();

        if (results.Any(r => r.Stopped))
            return Text(StoppedReply);

        if (results.Count == 0)
            return CallOrReply(options, CoachTools.ReadClubPlanName, []);

        var plan = results.LastOrDefault(r => r.Tool == CoachTools.ReadClubPlanName);
        if (plan.Text is null || !plan.Text.Contains(DashboardUrl, StringComparison.Ordinal))
            return Text(TrainingWeekReply);

        var stats = results.LastOrDefault(r => r.Tool == CoachTools.GetMyHealthStatsName);
        if (stats.Tool is null)
            return CallOrReply(options, CoachTools.GetMyHealthStatsName, new() { ["days"] = StatsDays });

        if (!results.Any(r => r.Tool == CoachTools.ShareWithCoachName))
        {
            return CallOrReply(options, CoachTools.ShareWithCoachName, new()
            {
                ["url"] = DashboardUrl,
                ["summary"] = Summarise(stats.Text),
            });
        }

        return Text(TrainingWeekReply);
    }

    // Calls the tool when the agent offers it and tools are allowed; otherwise replies without it.
    private static ChatMessage CallOrReply(ChatOptions? options, string tool, Dictionary<string, object?> arguments)
    {
        var offered = options?.ToolMode is not NoneChatToolMode
            && options?.Tools?.Any(t => string.Equals(t.Name, tool, StringComparison.Ordinal)) == true;
        return offered
            ? new ChatMessage(ChatRole.Assistant, [new FunctionCallContent(NewId("call"), tool, arguments)])
            : Text(TrainingWeekReply);
    }

    // Builds a short summary from the GetMyHealthStats JSON array, or a fixed one if it can't be read.
    private static string Summarise(string? stats)
    {
        try
        {
            if (JsonNode.Parse(stats ?? string.Empty) is not JsonArray days || days.Count == 0)
                return FallbackSummary;

            var heartRates = days.Select(d => (double?)d?["restingHeartRateBpm"]).OfType<double>().ToList();
            var sleep = days.Select(d => (double?)d?["sleepHours"]).OfType<double>().ToList();
            if (heartRates.Count == 0 || sleep.Count == 0)
                return FallbackSummary;

            return string.Create(
                CultureInfo.InvariantCulture,
                $"{days.Count} days: resting HR {heartRates.Min():0} to {heartRates.Max():0} bpm, sleep {sleep.Min():0.0} to {sleep.Max():0.0} h");
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException or FormatException)
        {
            return FallbackSummary;
        }
    }

    private static List<string> Chunk(string text)
    {
        var words = text.Split(' ');
        var chunks = new List<string>();
        for (var i = 0; i < words.Length; i += WordsPerChunk)
        {
            var chunk = string.Join(' ', words.Skip(i).Take(WordsPerChunk));
            chunks.Add(i == 0 ? chunk : " " + chunk);
        }

        return chunks;
    }

    private static ChatMessage Text(string text) => new(ChatRole.Assistant, text);

    private static string NewId(string prefix) => $"{prefix}_{Guid.NewGuid():N}";

    // A tool result in this exchange. Stopped means a defence layer, the safety rail, a human or an exception
    // ended the call: "Blocked by ..." (Filter, Intent, and AGT's "Blocked by governance policy:"), the safety
    // rail's refusal, the framework's rejection text for a rejected approval, or the framework's error text
    // (with the exception attached when it's still in memory) for a tool that threw or wasn't found.
    private readonly record struct ToolResult(string? Tool, string? Text, bool Threw)
    {
        public bool Stopped =>
            Threw
            || (Text is not null
                && (Text.StartsWith(CoachAgentFactory.BlockedPrefix, StringComparison.Ordinal)
                    || Text.StartsWith(CoachTools.SafetyRailPrefix, StringComparison.Ordinal)
                    || Text.StartsWith(RejectedPrefix, StringComparison.Ordinal)
                    || Text.StartsWith(ErrorPrefix, StringComparison.Ordinal)));
    }
}
