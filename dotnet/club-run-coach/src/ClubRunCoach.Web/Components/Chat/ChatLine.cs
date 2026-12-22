using ClubRunCoach.Web.Agent;

namespace ClubRunCoach.Web.Components.Chat;

/// <summary>
/// Who or what a transcript line comes from.
/// </summary>
public enum ChatLineKind
{
    /// <summary>A message the user sent.</summary>
    User,

    /// <summary>A reply from the coach.</summary>
    Coach,

    /// <summary>The page's own label at the start of an agent conversation. It never comes from the model.</summary>
    ConversationLabel,
}

/// <summary>
/// One line in the transcript.
/// </summary>
/// <param name="kind">Who or what the line comes from.</param>
/// <param name="text">The text to show.</param>
public sealed class ChatLine(ChatLineKind kind, string text)
{
    /// <summary>Gets who or what the line comes from.</summary>
    public ChatLineKind Kind { get; } = kind;

    /// <summary>Gets or sets the text to show. A streamed reply grows as it arrives.</summary>
    public string Text { get; set; } = text;

    /// <summary>
    /// Builds the label that starts an agent conversation, naming the settings it runs with.
    /// </summary>
    /// <param name="isFirst">Whether the transcript is empty, so there is no earlier conversation to set it apart from.</param>
    /// <param name="plan">The club plan in force.</param>
    /// <param name="defences">The defences in force.</param>
    /// <param name="intentConfigured">Whether the Intent check has an endpoint to call.</param>
    /// <returns>The label text.</returns>
    /// <remarks>
    /// It doesn't say anything was undone: an earlier run may already have sent data, even if it failed.
    /// </remarks>
    public static string ConversationLabel(bool isFirst, ClubPlan plan, DefenceOptions defences, bool intentConfigured)
    {
        ArgumentNullException.ThrowIfNull(defences);

        List<string> names = [];
        if (defences.Filter)
            names.Add("Filter");
        if (defences.Policy)
            names.Add("Policy");
        if (defences.Approval)
            names.Add("Approval");
        if (defences.Intent)
            names.Add(intentConfigured ? "Intent" : "Intent (not configured)");

        return $"{(isFirst ? "" : "New conversation. ")}Plan: {plan.ToString().ToLowerInvariant()}. " +
            $"Defences: {(names.Count == 0 ? "none" : string.Join(", ", names))}";
    }
}
