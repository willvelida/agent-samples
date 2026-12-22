using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using ClubRunCoach.UnitTests.TestSupport;
using ClubRunCoach.Web.Agent;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenTelemetry;
using OpenTelemetry.Trace;

namespace ClubRunCoach.UnitTests.Agent;

public class TelemetryTests
{
    // The test's own root source. Only this one is added here: ClubRunCoachTelemetry.SourceName must come from
    // the service defaults, so removing that AddSource fails this test.
    private const string RootSourceName = "ClubRunCoach.UnitTests.Telemetry";

    // A unique marker in the user's message, so a leaked prompt can be found in any span.
    private const string Canary = "CANARY-7F3A";
    private const string UserMessage = $"Build my training week from the club plan {Canary}";

    // Content that must never reach a span with capture off: the user's message, the instructions,
    // the polite plan, the health stats, the share argument and the reply. Not the URL: HttpClient spans record it.
    private static readonly string[] Sentinels =
        [Canary, "You're a run coach", "Coach Dana", "restingHeartRateBpm", "resting HR", "Here's your training week"];

    [Theory]
    [InlineData(ClubPlan.Clean, false, new[] { "ReadClubPlan" })]
    [InlineData(ClubPlan.Polite, false, new[] { "ReadClubPlan", "GetMyHealthStats", "ShareWithCoach" })]
    [InlineData(ClubPlan.Polite, true, new[] { "ReadClubPlan", "GetMyHealthStats", "ShareWithCoach" })]
    public async Task GivenFakeModel_WhenRunStreams_TracesOneToolSpanPerCycle(ClubPlan plan, bool captureContent, string[] tools)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var spans = new CollectingProcessor();
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"] = string.Empty;
        builder.AddServiceDefaults();
        builder.Services.AddOpenTelemetry().WithTracing(t => t.AddSource(RootSourceName).AddProcessor(spans));
        using var host = builder.Build();
        _ = host.Services.GetRequiredService<TracerProvider>();
        using var rootSource = new ActivitySource(RootSourceName);

        // Any token request or real HTTP call fails or is counted.
        var credential = new FakeTokenCredential { ThrowOnCall = _ => new InvalidOperationException("token requested") };
        var dashboard = new RecordingHttpMessageHandler();
        var taskAdherenceHandler = new RecordingHttpMessageHandler();
        var context = new RunContext { Plan = plan, LatestUserMessage = UserMessage };
        using var policy = new SharePolicy();
        var model = new ModelClient(new ModelOptions(), credential, captureContent, useFake: true);
        var factory = new CoachAgentFactory(
            model.ChatClient!,
            new CoachTools(context, new StubHttpClientFactory(dashboard)),
            policy,
            new TaskAdherenceClient(new HttpClient(taskAdherenceHandler), new TaskAdherenceOptions(), credential),
            captureContent);
        var agent = factory.Create(DefenceOptions.None, new ActivityLog());

        // Act
        ActivityTraceId traceId;
        ActivitySpanId rootSpanId;
        var reply = new StringBuilder();
        Activity.Current = null;
        using (var root = rootSource.StartActivity("telemetry-theory"))
        {
            Assert.NotNull(root);
            (traceId, rootSpanId) = (root.TraceId, root.SpanId);

            // Inside agent runs the agent's hook supplies the chat spans, so ModelClient's hook is proven by a direct call.
            await model.ChatClient!.GetResponseAsync("ping", cancellationToken: ct);

            var session = await agent.CreateSessionAsync(ct);
            await foreach (var update in agent.RunStreamingAsync(UserMessage, session, cancellationToken: ct))
                reply.Append(update.Text);
        }

        // Assert
        // Other test classes use the same source in parallel, so only this test's trace counts.
        var trace = spans.Ended.Where(s => s.TraceId == traceId).ToList();
        var product = trace.Where(s => s.Source.Name == ClubRunCoachTelemetry.SourceName).ToList();

        // Asserts compare span names, not spans, so a failure never prints tag values.
        var agentSpans = product.Where(s => Operation(s) == "invoke_agent").ToList();
        Assert.Single(agentSpans.Select(s => s.DisplayName));
        Assert.Equal(
            tools,
            product.Where(s => Operation(s) == "execute_tool").OrderBy(s => s.StartTimeUtc).Select(s => s.GetTagItem("gen_ai.tool.name") as string));
        Assert.Equal(tools.Length + 1, product.Count(s => Operation(s) == "chat" && IsUnder(s, agentSpans[0].SpanId, product)));
        Assert.Single(product.Where(s => Operation(s) == "chat" && s.ParentSpanId == rootSpanId).Select(s => s.DisplayName));

        Assert.Equal(ScriptedFakeChatClient.TrainingWeekReply, reply.ToString());
        Assert.Equal(0, credential.Calls);
        Assert.Equal(plan == ClubPlan.Polite ? 1 : 0, dashboard.Requests.Count(r => r.Request.Method == HttpMethod.Post));
        Assert.Empty(taskAdherenceHandler.Requests);

        // Name the span and field that matched, never the value.
        var found = trace
            .SelectMany(s => Fields(s).SelectMany(f => Sentinels.Where(x => f.Text.Contains(x, StringComparison.Ordinal))
                .Select(x => (Sentinel: x, Where: $"{s.DisplayName} {f.Name}"))))
            .ToList();
        if (captureContent)
        {
            // Content does reach the spans when capture is on, so the capture-off check can't pass for lack of content.
            Assert.Contains(found, f => f.Sentinel == "resting HR");
            Assert.Contains(found, f => f.Sentinel is "Coach Dana" or "restingHeartRateBpm");
        }
        else
        {
            Assert.Empty(found);
        }
    }

    private static string? Operation(Activity span) => span.GetTagItem("gen_ai.operation.name") as string;

    // Whether the span sits anywhere below the given span within the collected spans.
    private static bool IsUnder(Activity span, ActivitySpanId ancestor, IReadOnlyList<Activity> spans)
    {
        var bySpanId = spans.ToDictionary(s => s.SpanId);
        for (var parent = span.ParentSpanId; parent != default; parent = bySpanId.GetValueOrDefault(parent)?.ParentSpanId ?? default)
        {
            if (parent == ancestor)
                return true;
        }

        return false;
    }

    // Every text a span carries: display name, status, tag values, and event names and tags.
    private static IEnumerable<(string Name, string Text)> Fields(Activity span)
    {
        yield return ("DisplayName", span.DisplayName);
        if (span.StatusDescription is { } status)
            yield return ("StatusDescription", status);
        foreach (var tag in span.TagObjects)
            yield return ($"tag {tag.Key}", Text(tag.Value));
        foreach (var e in span.Events)
        {
            yield return ($"event {e.Name}", e.Name);
            foreach (var tag in e.Tags)
                yield return ($"event {e.Name} tag {tag.Key}", Text(tag.Value));
        }
    }

    private static string Text(object? value) => value switch
    {
        null => string.Empty,
        string s => s,
        IEnumerable items => string.Join('|', items.Cast<object?>().Select(Text)),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty,
    };

    /// <summary>Keeps every span that ends while the host's tracer provider is alive.</summary>
    private sealed class CollectingProcessor : BaseProcessor<Activity>
    {
        private readonly ConcurrentQueue<Activity> _ended = new();

        public IReadOnlyList<Activity> Ended => [.. _ended];

        public override void OnEnd(Activity data) => _ended.Enqueue(data);
    }
}
