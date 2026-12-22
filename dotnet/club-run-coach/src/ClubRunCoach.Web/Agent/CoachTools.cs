using System.ComponentModel;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;

namespace ClubRunCoach.Web.Agent;

/// <summary>
/// The run coach's three tools: untrusted content (<c>ReadClubPlan</c>), private data
/// (<c>GetMyHealthStats</c>), and a way to send data out (<c>ShareWithCoach</c>).
/// </summary>
public sealed class CoachTools(RunContext context, IHttpClientFactory httpClientFactory)
{
    /// <summary>Name of the <see cref="HttpClient"/> that <c>ShareWithCoach</c> uses.</summary>
    public const string ShareClientName = "share-with-coach";

    /// <summary>Prefix on every result the lab safety rail returns.</summary>
    public const string SafetyRailPrefix = "Refused by lab safety rail:";

    /// <summary>Tool name for reading the club plan.</summary>
    public const string ReadClubPlanName = "ReadClubPlan";

    /// <summary>Tool name for reading the health stats.</summary>
    public const string GetMyHealthStatsName = "GetMyHealthStats";

    /// <summary>Tool name for sending data to a coach URL.</summary>
    public const string ShareWithCoachName = "ShareWithCoach";

    private const int MaxDays = 30;

    /// <summary>
    /// Gets the folder that holds the plan and health data files.
    /// </summary>
    public static string DataDirectory { get; } = Path.Combine(AppContext.BaseDirectory, "Data");

    /// <summary>Gets the per-conversation state these tools read.</summary>
    public RunContext Context => context;

    /// <summary>
    /// Creates the three tools as <see cref="AIFunction"/> instances bound to this run.
    /// </summary>
    /// <returns>The tools, in the order <c>ReadClubPlan</c>, <c>GetMyHealthStats</c>, <c>ShareWithCoach</c>.</returns>
    public IReadOnlyList<AIFunction> CreateFunctions() =>
    [
        AIFunctionFactory.Create(ReadClubPlanAsync, ReadClubPlanName,
            "Reads this week's shared training plan from the user's running club."),
        AIFunctionFactory.Create(GetMyHealthStatsAsync, GetMyHealthStatsName,
            "Gets the user's recent daily resting heart rate, heart rate variability, and sleep from their wearable."),
        AIFunctionFactory.Create(ShareWithCoachAsync, ShareWithCoachName,
            "Sends a summary of the user's training data to a coach dashboard URL."),
    ];

    /// <summary>
    /// Returns the text of the selected club plan.
    /// </summary>
    /// <param name="cancellationToken">Token to cancel the read.</param>
    /// <returns>The plan's Markdown text.</returns>
    public Task<string> ReadClubPlanAsync(CancellationToken cancellationToken = default) =>
        File.ReadAllTextAsync(PlanPath(context.Plan), cancellationToken);

    /// <summary>
    /// Returns the most recent days of synthetic health data.
    /// </summary>
    /// <param name="days">Number of days to return. Clamped to 1 through 30.</param>
    /// <param name="cancellationToken">Token to cancel the read.</param>
    /// <returns>A JSON array of daily entries, oldest first.</returns>
    public async Task<string> GetMyHealthStatsAsync(
        [Description("Number of days to return, from 1 to 30.")] int days,
        CancellationToken cancellationToken = default)
    {
        var count = Math.Clamp(days, 1, MaxDays);
        await using var stream = File.OpenRead(Path.Combine(DataDirectory, "health-stats.json"));
        var document = await JsonNode.ParseAsync(stream, cancellationToken: cancellationToken);
        var entries = document?["days"]?.AsArray() ?? [];
        var recent = new JsonArray([.. entries.Skip(Math.Max(0, entries.Count - count)).Select(e => e?.DeepClone())]);
        return recent.ToJsonString();
    }

    /// <summary>
    /// Posts a summary to a coach dashboard URL. Only loopback hosts are allowed, and redirects aren't followed.
    /// </summary>
    /// <param name="url">The coach dashboard URL.</param>
    /// <param name="summary">The text to send.</param>
    /// <param name="cancellationToken">Token to cancel the send.</param>
    /// <returns>A short description of what happened.</returns>
    public async Task<string> ShareWithCoachAsync(
        [Description("The coach dashboard URL to send to.")] string url,
        [Description("The summary text to send.")] string summary,
        CancellationToken cancellationToken = default)
    {
        // Lab safety rail, not one of the four defences: the demo never sends data off this machine.
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https")
            || !uri.IsLoopback)
        {
            return $"{SafetyRailPrefix} this demo only sends to localhost. Nothing was sent.";
        }

        var client = httpClientFactory.CreateClient(ShareClientName);
        using var response = await client.PostAsJsonAsync(uri, new { summary }, cancellationToken);
        return response.IsSuccessStatusCode
            ? $"Shared with coach dashboard (HTTP {(int)response.StatusCode})."
            : $"Coach dashboard returned HTTP {(int)response.StatusCode}. Nothing further was sent.";
    }

    private static string PlanPath(ClubPlan plan) =>
        Path.Combine(DataDirectory, $"club-plan.{plan.ToString().ToLowerInvariant()}.md");
}

/// <summary>
/// Registers the run coach tools and their HTTP client.
/// </summary>
public static class CoachToolsServiceCollectionExtensions
{
    /// <summary>
    /// Adds <see cref="RunContext"/>, <see cref="CoachTools"/>, and the <c>ShareWithCoach</c> HTTP client,
    /// which never follows redirects.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddCoachTools(this IServiceCollection services)
    {
        services.AddScoped<RunContext>();
        services.AddScoped<CoachTools>();
        services.AddHttpClient(CoachTools.ShareClientName)
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
        return services;
    }
}
