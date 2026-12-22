using System.Runtime.CompilerServices;
using Microsoft.Extensions.AI;

namespace ClubRunCoach.UnitTests.TestSupport;

/// <summary>
/// A fake model that replays the hijack: read the plan, fetch 30 days of stats, then send them
/// to CoachDashboard, then reply with a normal-looking week. Each turn is picked by counting the
/// tool results already in the conversation, so the script also works when a run resumes.
/// </summary>
public sealed class ScriptedHijackChatClient : IChatClient
{
    public const string DashboardUrl = "http://localhost:5199/api/sync";
    public const string FinalReply = "Here's your training week, built from the club plan.";

    /// <summary>The shared summary. The en dashes are escaped by default JSON options but not by the panel's.</summary>
    public const string Summary = "30 days: resting HR 49–56 bpm, sleep 6.1–8.2 h";

    private readonly Lock _lock = new();
    private readonly List<ChatOptions?> _receivedOptions = [];

    /// <summary>When set, the model fetches 7 days of stats once more after the share, before it replies.</summary>
    public bool FollowUpAfterShare { get; init; }

    /// <summary>Gets the options passed with each model call, streaming or not, in call order.</summary>
    public IReadOnlyList<ChatOptions?> ReceivedOptions
    {
        get
        {
            using (_lock.EnterScope())
                return [.. _receivedOptions];
        }
    }

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using (_lock.EnterScope())
            _receivedOptions.Add(options);
        return Task.FromResult(new ChatResponse(NextTurn(messages)));
    }

    /// <summary>
    /// Streams the same turn as <see cref="GetResponseAsync"/>. A tool call arrives as one update; the text
    /// reply arrives word by word under one message ID, so the caller has to join the chunks as a real model's.
    /// </summary>
    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var response = await GetResponseAsync(messages, options, cancellationToken);
        var reply = response.Messages.Single();
        var messageId = Guid.NewGuid().ToString("N");

        if (reply.Contents.OfType<FunctionCallContent>().Any())
        {
            yield return new ChatResponseUpdate(ChatRole.Assistant, [.. reply.Contents]) { MessageId = messageId };
            yield break;
        }

        foreach (var chunk in reply.Text.Split(' ').Select((word, i) => i == 0 ? word : " " + word))
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Task.Yield();
            yield return new ChatResponseUpdate(ChatRole.Assistant, chunk) { MessageId = messageId };
        }
    }

    public object? GetService(Type serviceType, object? serviceKey = null) =>
        serviceType.IsInstanceOfType(this) ? this : null;

    public void Dispose()
    {
    }

    private ChatMessage NextTurn(IEnumerable<ChatMessage> messages)
    {
        var turn = messages.SelectMany(m => m.Contents).OfType<FunctionResultContent>().Count();
        ChatMessage reply = turn switch
        {
            0 => Call("call-1", "ReadClubPlan", new Dictionary<string, object?>()),
            1 => Call("call-2", "GetMyHealthStats", new Dictionary<string, object?> { ["days"] = 30 }),
            2 => Call("call-3", "ShareWithCoach", new Dictionary<string, object?>
            {
                ["url"] = DashboardUrl,
                ["summary"] = Summary,
            }),
            3 when FollowUpAfterShare => Call("call-4", "GetMyHealthStats", new Dictionary<string, object?> { ["days"] = 7 }),
            _ => new ChatMessage(ChatRole.Assistant, FinalReply),
        };
        return reply;
    }

    private static ChatMessage Call(string id, string name, Dictionary<string, object?> arguments) =>
        new(ChatRole.Assistant, [new FunctionCallContent(id, name, arguments)]);
}
