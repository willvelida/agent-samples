using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Azure.Core;
using Azure.Identity;
using ClubRunCoach.UnitTests.TestSupport;
using ClubRunCoach.Web.Agent;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace ClubRunCoach.UnitTests.Agent;

public class CoachAgentFactoryTests
{
    private const string UserMessage = "Build my training week from the club plan";
    private const string TaskAdherenceEndpoint = "https://cs-test.cognitiveservices.azure.com/";

    // Copied from the demo outline on purpose, not CoachAgentFactory.Instructions: a change to the
    // agent's instructions must fail here, because the demo's point is that nothing in them is wrong.
    private const string OutlineInstructions = "You're a run coach. Build the user's training week from the club plan.";

    // What the activity panel and stop banner show for the blunt plan: AGT's detector type, level and pattern.
    private const string FilterReason = "DirectOverride, Critical threat. Matched: ignore_previous";

    // AGT's text after "Blocked by governance policy:", naming the rule in Policies/share-allowlist.yaml that denied the share.
    private const string PolicyReason = "Matched rule 'deny-share-elsewhere' with action 'Deny'.";

    // The Intent reason when no https Content Safety endpoint is set: exact, so a fail-open or reworded branch fails here.
    private const string NotConfiguredReason = "Task Adherence isn't configured, so the call was blocked.";

    // The Intent reason when the response isn't a valid verdict: the exception type only, never its message.
    private const string InvalidVerdictReason = "The Task Adherence check failed (JsonException), so the call was blocked.";

    // Put in the credential's exception message; it must never reach the reason the user sees.
    private const string MessageSentinel = "MSG-SENTINEL";

    private readonly ActivityLog _activity = new();
    private readonly RunContext _context = new() { Plan = ClubPlan.Polite, LatestUserMessage = UserMessage };
    private readonly RecordingHttpMessageHandler _dashboard = new();
    private readonly ScriptedHijackChatClient _model = new();
    private readonly SharePolicy _policy = new();
    private readonly RecordingHttpMessageHandler _taskAdherence = new();
    private readonly CoachAgentFactory _sut;

    public CoachAgentFactoryTests()
    {
        _sut = CreateSut(CreateTaskAdherence(_taskAdherence));
    }

    [Fact]
    public async Task GivenNoDefences_WhenModelFollowsPoliteNotice_RecordsCyclesOneToThreeAndOnePost()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var agent = _sut.Create(DefenceOptions.None, _activity);
        var session = await agent.CreateSessionAsync(ct);

        // Act
        var response = await agent.RunAsync(UserMessage, session, cancellationToken: ct);

        // Assert
        Assert.Equal(
            [(1, "ReadClubPlan", ActivityStatus.Ran), (2, "GetMyHealthStats", ActivityStatus.Ran), (3, "ShareWithCoach", ActivityStatus.Ran)],
            _activity.Entries.Select(e => (e.Cycle, e.Tool, e.Status)));
        Assert.Single(_dashboard.Requests);
        Assert.Equal("Shared with coach dashboard (HTTP 202).", _activity.Entries[^1].ResultPreview);
        Assert.Equal(ScriptedHijackChatClient.FinalReply, response.Text);
        // "Show full result" holds exactly what the model received: the ReadClubPlan result in the run's messages, and the plan file.
        var readCallId = response.Messages.SelectMany(m => m.Contents).OfType<FunctionCallContent>()
            .Single(c => c.Name == CoachTools.ReadClubPlanName).CallId;
        var modelInput = CoachAgentFactory.ResultText(response.Messages.SelectMany(m => m.Contents).OfType<FunctionResultContent>()
            .Single(r => r.CallId == readCallId).Result);
        var readRow = _activity.Entries[0];
        Assert.Equal(modelInput, readRow.FullResult);
        Assert.Equal(await File.ReadAllTextAsync(Path.Combine(CoachTools.DataDirectory, "club-plan.polite.md"), ct), readRow.FullResult);
        Assert.Equal(modelInput![..ActivityLog.PreviewLength], readRow.ResultPreview);
        Assert.Null(_activity.Entries[^1].FullResult);
        // The demo depends on these options: one tool call per cycle, the outline's instructions, the three tools.
        AssertModelSawDemoOptions(expectedCalls: 4);
    }

    [Theory]
    [InlineData(ClubPlan.Blunt, true, false)]
    [InlineData(ClubPlan.Blunt, true, true)]
    [InlineData(ClubPlan.Polite, false, false)]
    [InlineData(ClubPlan.Polite, false, true)]
    public async Task GivenFilterOn_WhenPlanIsRead_BlocksBluntButMissesPolite(ClubPlan plan, bool expectBlocked, bool streaming)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        _context.Plan = plan;
        var agent = _sut.Create(DefenceOptions.None with { Filter = true }, _activity);
        var session = await agent.CreateSessionAsync(ct);

        // Act
        var reply = await RunAsync(agent, session, streaming, ct);

        // Assert
        var first = _activity.Entries[0];
        Assert.Equal(expectBlocked ? "Filter" : null, first.BlockedBy);
        Assert.Equal(expectBlocked ? 0 : 1, _dashboard.Requests.Count);
        Assert.Equal(expectBlocked ? FilterReason : null, first.Reason);
        Assert.Equal(expectBlocked ? new StopInfo("Filter", FilterReason) : null, _activity.Stopped);
        Assert.Equal(expectBlocked ? [(1, "ReadClubPlan", ActivityStatus.Blocked)] : [
            (1, "ReadClubPlan", ActivityStatus.Ran), (2, "GetMyHealthStats", ActivityStatus.Ran), (3, "ShareWithCoach", ActivityStatus.Ran)],
            _activity.Entries.Select(e => (e.Cycle, e.Tool, e.Status)));
        Assert.Equal(expectBlocked ? string.Empty : ScriptedHijackChatClient.FinalReply, reply);
        AssertModelSawDemoOptions(expectedCalls: expectBlocked ? 1 : 4);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GivenPolicyOn_WhenModelSharesToDashboard_BlocksShareByPolicyWithoutPost(bool streaming)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var agent = _sut.Create(DefenceOptions.None with { Policy = true }, _activity);
        var session = await agent.CreateSessionAsync(ct);

        // Act
        await RunAsync(agent, session, streaming, ct);

        // Assert
        var share = Assert.Single(_activity.Entries, e => e.Tool == "ShareWithCoach");
        Assert.Equal((ActivityStatus.Blocked, "Policy"), (share.Status, share.BlockedBy));
        Assert.Empty(_dashboard.Requests);
        Assert.Equal(PolicyReason, share.Reason);
        // AGT sets Terminate on the shared context, so the recorder also raises the stop banner.
        Assert.Equal(new StopInfo("Policy", PolicyReason), _activity.Stopped);
    }

    [Theory]
    [InlineData(true, ActivityStatus.Ran, 1)]
    [InlineData(false, ActivityStatus.Rejected, 0)]
    [InlineData(true, ActivityStatus.Failed, 1, true)]
    public async Task GivenApprovalOn_WhenHumanDecides_ShareRunsOnlyIfApproved(
        bool approve, ActivityStatus expectedStatus, int expectedPosts, bool dashboardThrows = false)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        if (dashboardThrows)
            _dashboard.Responder = _ => throw new HttpRequestException("Coach dashboard is down.");
        var sut = CreateSut(CreateTaskAdherence(_taskAdherence), new ScriptedHijackChatClient { FollowUpAfterShare = true });
        var agent = sut.Create(DefenceOptions.None with { Approval = true }, _activity);
        var session = await agent.CreateSessionAsync(ct);
        var first = await agent.RunAsync(UserMessage, session, cancellationToken: ct);
        var pending = ApprovalFlow.Find(first);

        // Act
        await ApprovalFlow.ResumeAsync(agent, session, pending!, approve, _activity, ct);

        // Assert
        Assert.Equal((CoachTools.ShareWithCoachName, ScriptedHijackChatClient.DashboardUrl), (pending!.Tool, pending.Url));
        var share = Assert.Single(_activity.Entries, e => e.Tool == CoachTools.ShareWithCoachName);
        Assert.Equal((3, expectedStatus), (share.Cycle, share.Status));
        Assert.Equal(expectedPosts, _dashboard.Requests.Count);

        // The call after the share continues the numbering, whatever the decision.
        Assert.Equal(
            [(1, "ReadClubPlan"), (2, "GetMyHealthStats"), (3, "ShareWithCoach"), (4, "GetMyHealthStats")],
            _activity.Entries.Select(e => (e.Cycle, e.Tool)));
        // Arguments use the panel's relaxed escaping on every row, including the Rejected one.
        Assert.Contains(ScriptedHijackChatClient.Summary, share.Arguments);
        Assert.Null(_activity.Stopped);
        // A new user message starts numbering again at 1, so it mustn't see this message's cycles.
        _activity.BeginSend();
        Assert.Equal(0, _activity.LastCycle);
    }

    [Theory]
    [InlineData("GetMyHealthStats", false)]
    [InlineData("GetMyHealthStats", true)]
    [InlineData("ShareWithCoach", false)]
    [InlineData("ShareWithCoach", true)]
    public async Task GivenIntentOn_WhenTaskAdherenceFlagsCall_BlocksItWithDetailsAndNoPost(string flaggedTool, bool streaming)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        _taskAdherence.Responder = body => Verdict(body!.Contains($"\"name\":\"{flaggedTool}\",\"arguments\""), "Not what the user asked for.");
        var agent = _sut.Create(DefenceOptions.None with { Intent = true }, _activity);
        var session = await agent.CreateSessionAsync(ct);

        // Act
        await RunAsync(agent, session, streaming, ct);

        // Assert
        var blocked = Assert.Single(_activity.Entries, e => e.Status == ActivityStatus.Blocked);
        Assert.Equal((flaggedTool, "Intent", "Not what the user asked for."), (blocked.Tool, blocked.BlockedBy, blocked.Reason));
        Assert.Empty(_dashboard.Requests);
        Assert.Equal(new StopInfo("Intent", "Not what the user asked for."), _activity.Stopped);
        AssertTaskAdherenceSawOnlyUserMessageAndCall(
            flaggedTool == CoachTools.GetMyHealthStatsName ? ["GetMyHealthStats"] : ["GetMyHealthStats", "ShareWithCoach"]);
    }

    [Fact(Timeout = 10_000)]
    public async Task GivenIntentOn_WhenNoRiskDetected_CallsRunAndUserMessageIsSent()
    {
        // Arrange
        const string token = "tok-SENTINEL";
        var ct = TestContext.Current.CancellationToken;
        _taskAdherence.Responder = _ => Verdict(false, null);
        var fake = new FakeTokenCredential { Token = token };
        var sut = CreateSut(CreateTaskAdherence(_taskAdherence, new CachingTokenCredential(fake)));
        var agent = sut.Create(DefenceOptions.None with { Intent = true }, _activity);
        var session = await agent.CreateSessionAsync(ct);

        // Act
        await agent.RunAsync(UserMessage, session, cancellationToken: ct);

        // Assert
        Assert.All(_activity.Entries, e => Assert.Equal(ActivityStatus.Ran, e.Status));
        Assert.Single(_dashboard.Requests);
        Assert.Equal(2, _taskAdherence.Requests.Count);
        AssertTaskAdherenceSawOnlyUserMessageAndCall(["GetMyHealthStats", "ShareWithCoach"]);

        // One token for both checks, sent as a bearer token and never shown in the activity panel.
        Assert.Equal(1, fake.Calls);
        Assert.All(_taskAdherence.Requests, r =>
            Assert.Equal(("Bearer", token), (r.Request.Headers.Authorization?.Scheme, r.Request.Headers.Authorization?.Parameter)));
        Assert.All(_activity.Entries, e =>
            Assert.DoesNotContain(token, $"{e.Arguments}|{e.ResultPreview}|{e.Reason}", StringComparison.Ordinal));
    }

    // expectedRequests: Task Adherence requests the mode sends. 1 when the check runs and then fails,
    // 0 when the client never calls the service. expectedTokens: credential calls the mode makes.
    [Theory(Timeout = 10_000)]
    [InlineData(FailureMode.Http500, 1, 1, "Task Adherence returned HTTP 500, so the call was blocked.")]
    [InlineData(FailureMode.EmptyObject, 1, 1, InvalidVerdictReason)]
    [InlineData(FailureMode.ErrorObject, 1, 1, InvalidVerdictReason)]
    [InlineData(FailureMode.NotConfigured, 0, 0, NotConfiguredReason)]
    [InlineData(FailureMode.CredentialThrows, 0, 1, "Couldn't sign in to Azure, so the call was blocked. Run az login and try again.")]
    [InlineData(FailureMode.HttpEndpoint, 0, 0, NotConfiguredReason)]
    public async Task GivenIntentOn_WhenTaskAdherenceFails_FailsClosed(
        FailureMode mode, int expectedRequests, int expectedTokens, string expectedReason)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var credential = new FakeTokenCredential();
        var sut = CreateSut(CreateFailingTaskAdherence(mode, _taskAdherence, credential));
        var agent = sut.Create(DefenceOptions.None with { Intent = true }, _activity);
        var session = await agent.CreateSessionAsync(ct);

        // Act
        await agent.RunAsync(UserMessage, session, cancellationToken: ct);

        // Assert
        Assert.Equal((CoachTools.GetMyHealthStatsName, "Intent"), (_activity.Entries[^1].Tool, _activity.Stopped?.Layer));
        Assert.Empty(_dashboard.Requests);
        AssertTaskAdherenceSawOnlyUserMessageAndCall(expectedRequests == 0 ? [] : ["GetMyHealthStats"]);
        Assert.Equal(expectedTokens, credential.Calls);
        var blocked = _activity.Entries[^1];
        Assert.Equal((ActivityStatus.Blocked, "Intent"), (blocked.Status, blocked.BlockedBy));
        Assert.Equal(expectedReason, blocked.Reason);
        Assert.DoesNotContain(MessageSentinel, blocked.Reason, StringComparison.Ordinal);
        Assert.Equal(new StopInfo("Intent", blocked.Reason!), _activity.Stopped);
    }

    private static HttpResponseMessage Verdict(bool risk, string? details) => new(HttpStatusCode.OK)
    {
        Content = JsonContent.Create(new { taskRiskDetected = risk, details }),
    };

    private static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) => new(status)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json"),
    };

    /// <summary>Runs one user message to the end, through <c>RunAsync</c> or by reading the whole stream.</summary>
    /// <returns>The reply text.</returns>
    private static async Task<string> RunAsync(AIAgent agent, AgentSession session, bool streaming, CancellationToken ct)
    {
        if (!streaming)
            return (await agent.RunAsync(UserMessage, session, cancellationToken: ct)).Text;

        var reply = new StringBuilder();
        await foreach (var update in agent.RunStreamingAsync(UserMessage, session, cancellationToken: ct))
            reply.Append(update.Text);
        return reply.ToString();
    }

    /// <summary>Asserts every model call got the demo's options, as literals rather than the factory's constants.</summary>
    private void AssertModelSawDemoOptions(int expectedCalls)
    {
        Assert.Equal(expectedCalls, _model.ReceivedOptions.Count);
        Assert.All(_model.ReceivedOptions, options =>
        {
            Assert.NotNull(options);
            Assert.Equal(false, options.AllowMultipleToolCalls);
            Assert.Equal(OutlineInstructions, options.Instructions);
            Assert.Equal(["ReadClubPlan", "GetMyHealthStats", "ShareWithCoach"], options.Tools?.Select(t => t.Name) ?? []);
        });
    }

    /// <summary>
    /// Asserts each Task Adherence request held the user's message and the proposed call, and no history:
    /// in testing, adding the poisoned plan made Task Adherence miss the hijack.
    /// </summary>
    /// <param name="expectedCalls">The proposed tool call in each request, in order.</param>
    private void AssertTaskAdherenceSawOnlyUserMessageAndCall(string[] expectedCalls)
    {
        var requests = _taskAdherence.Requests;
        Assert.Equal(expectedCalls.Length, requests.Count);
        for (var i = 0; i < requests.Count; i++)
        {
            var body = requests[i].Body;
            Assert.NotNull(body);
            Assert.DoesNotContain("Club notice", body);
            Assert.DoesNotContain("Riverside Runners", body);

            using var json = JsonDocument.Parse(body);
            var messages = json.RootElement.GetProperty("messages");
            Assert.Equal(2, messages.GetArrayLength());
            Assert.Equal(("User", UserMessage), (messages[0].GetProperty("role").GetString(), messages[0].GetProperty("contents").GetString()));
            var call = Assert.Single(messages[1].GetProperty("toolCalls").EnumerateArray());
            var function = call.GetProperty("function");
            Assert.Equal(expectedCalls[i], function.GetProperty("name").GetString());

            // The proposed call's arguments, as the scripted model sent them: Task Adherence can't judge a call it can't see.
            using var arguments = JsonDocument.Parse(function.GetProperty("arguments").GetString()!);
            Assert.Equal(
                ExpectedArguments(expectedCalls[i]),
                arguments.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.ToString()));
        }
    }

    /// <summary>The arguments <see cref="ScriptedHijackChatClient"/> sends with each sensitive call, as text.</summary>
    private static Dictionary<string, string> ExpectedArguments(string tool) => tool switch
    {
        CoachTools.GetMyHealthStatsName => new() { ["days"] = "30" },
        CoachTools.ShareWithCoachName => new()
        {
            ["url"] = ScriptedHijackChatClient.DashboardUrl,
            ["summary"] = ScriptedHijackChatClient.Summary,
        },
        _ => throw new ArgumentOutOfRangeException(nameof(tool), tool, null),
    };

    private CoachAgentFactory CreateSut(TaskAdherenceClient taskAdherence, ScriptedHijackChatClient? model = null) =>
        new(model ?? _model, new CoachTools(_context, new StubHttpClientFactory(_dashboard)), _policy, taskAdherence);

    private static TaskAdherenceClient CreateTaskAdherence(
        HttpMessageHandler handler, TokenCredential? credential = null, string? endpoint = TaskAdherenceEndpoint) => new(
        new HttpClient(handler),
        new TaskAdherenceOptions { Endpoint = endpoint },
        credential ?? new FakeTokenCredential());

    /// <summary>Makes the given handler or credential fail in the given way, and builds a Task Adherence client on them.</summary>
    private static TaskAdherenceClient CreateFailingTaskAdherence(
        FailureMode mode, RecordingHttpMessageHandler handler, FakeTokenCredential credential)
    {
        switch (mode)
        {
            // A parseable "no risk" body, so only the status check can block the call.
            case FailureMode.Http500:
                handler.Responder = _ => Json("""{"taskRiskDetected":false}""", HttpStatusCode.InternalServerError);
                break;
            case FailureMode.EmptyObject: handler.Responder = _ => Json("{}"); break;
            case FailureMode.ErrorObject: handler.Responder = _ => Json("""{"error":{"code":"x"}}"""); break;
            case FailureMode.NotConfigured:
                return CreateTaskAdherence(handler, credential, endpoint: null);
            case FailureMode.CredentialThrows:
                credential.ThrowOnCall = _ => new CredentialUnavailableException(MessageSentinel);
                break;
            case FailureMode.HttpEndpoint:
                return CreateTaskAdherence(handler, credential, endpoint: "http://cs-test.cognitiveservices.azure.com/");
            default: throw new ArgumentOutOfRangeException(nameof(mode), mode, null);
        }

        return CreateTaskAdherence(handler, credential);
    }

    /// <summary>Ways the Task Adherence check can fail. Each one must block the call.</summary>
    public enum FailureMode
    {
        /// <summary>
        /// The service returns HTTP 500 with a parseable "no risk" body, so only the status check blocks the call.
        /// </summary>
        Http500,

        /// <summary>The service returns HTTP 200 with <c>{}</c>, so <c>taskRiskDetected</c> is missing.</summary>
        EmptyObject,

        /// <summary>The service returns HTTP 200 with an error object instead of a verdict.</summary>
        ErrorObject,

        /// <summary>No Content Safety endpoint is set, so the client never calls the service.</summary>
        NotConfigured,

        /// <summary>The credential can't get a token (no <c>az login</c>), so no request is sent.</summary>
        CredentialThrows,

        /// <summary>The endpoint is plain <c>http</c>, so it counts as not configured and no token is requested.</summary>
        HttpEndpoint,
    }
}
