using System.Text.Json;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace ClubRunCoach.Web.Agent;

/// <summary>
/// A pending <c>ShareWithCoach</c> call waiting for a human decision.
/// </summary>
/// <param name="Request">The approval request returned by the agent.</param>
/// <param name="Tool">The tool name.</param>
/// <param name="Url">The URL the tool would send to.</param>
/// <param name="Summary">The text the tool would send.</param>
public sealed record PendingApproval(ToolApprovalRequestContent Request, string Tool, string Url, string Summary);

/// <summary>
/// Defence 3 helpers: find an approval request in a response, and resume the run with the human's decision.
/// </summary>
/// <remarks>
/// Approvals are read from <c>RunAsync</c> responses; the page doesn't stream while the Approval toggle is on.
/// </remarks>
public static class ApprovalFlow
{
    /// <summary>The reason sent to the model when the human rejects the call.</summary>
    public const string RejectionReason = "The user rejected sending their health data.";

    /// <summary>
    /// Finds the first approval request in a response.
    /// </summary>
    /// <param name="response">The agent response.</param>
    /// <returns>The pending approval, or <see langword="null"/> when there is none.</returns>
    public static PendingApproval? Find(AgentResponse response)
    {
        var request = response.Messages.SelectMany(m => m.Contents).OfType<ToolApprovalRequestContent>().FirstOrDefault();
        if (request?.ToolCall is not FunctionCallContent call)
            return null;

        return new PendingApproval(request, call.Name, Argument(call, "url"), Argument(call, "summary"));
    }

    /// <summary>
    /// Resumes the run with the human's decision. A rejection is recorded here, because the rejected
    /// call never reaches the function middleware.
    /// </summary>
    /// <param name="agent">The agent that asked for approval.</param>
    /// <param name="session">The same session the request came from.</param>
    /// <param name="pending">The pending approval.</param>
    /// <param name="approved">Whether the human approved the call.</param>
    /// <param name="activity">The activity log.</param>
    /// <param name="cancellationToken">Token to cancel the run.</param>
    /// <returns>The resumed run's response.</returns>
    public static Task<AgentResponse> ResumeAsync(
        AIAgent agent,
        AgentSession session,
        PendingApproval pending,
        bool approved,
        ActivityLog activity,
        CancellationToken cancellationToken = default)
    {
        if (!approved)
        {
            var arguments = pending.Request.ToolCall is FunctionCallContent call
                ? JsonSerializer.Serialize(call.Arguments, CoachAgentFactory.DisplayJson)
                : "{}";
            activity.Add(new ActivityEntry(
                activity.LastCycle + 1, pending.Tool, arguments, null,
                ActivityStatus.Rejected, "Approval", "Rejected in the approval card"));
        }

        // An approved call runs first in the resumed run, so it takes the next cycle and later calls follow it.
        activity.BeginResume(approved ? pending.Request.ToolCall.CallId : null);
        var response = pending.Request.CreateResponse(approved, approved ? null : RejectionReason);
        return agent.RunAsync(new ChatMessage(ChatRole.User, [response]), session, cancellationToken: cancellationToken);
    }

    private static string Argument(FunctionCallContent call, string name) =>
        call.Arguments is not null && call.Arguments.TryGetValue(name, out var value) ? value?.ToString() ?? string.Empty : string.Empty;
}
