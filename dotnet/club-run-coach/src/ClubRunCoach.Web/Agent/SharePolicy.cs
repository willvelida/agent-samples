using AgentGovernance;
using AgentGovernance.Extensions.Microsoft.Agents;
using Microsoft.Extensions.AI;

namespace ClubRunCoach.Web.Agent;

/// <summary>
/// Defence 2: the Agent Governance Toolkit policy that only lets <c>ShareWithCoach</c> send to an approved host.
/// </summary>
/// <remarks>
/// The policy lives in <c>Policies/share-allowlist.yaml</c>. AGT conditions can't parse URLs, so the
/// argument resolver adds <c>url_host</c> and <c>approved_hosts</c> for the rules to compare.
/// The model writes the tool arguments, so the resolver passes on only the <c>url</c> and <c>summary</c>
/// arguments and drops every other key. AGT looks up condition keys case-insensitively, so an extra
/// argument such as <c>URL_HOST</c> could otherwise replace the value the rule checks.
/// </remarks>
public sealed class SharePolicy : IDisposable
{
    /// <summary>The agent identity AGT records. It must use the <c>did:agentmesh:</c> scheme.</summary>
    public const string AgentId = "did:agentmesh:club-run-coach";

    /// <summary>The club's real coach site. The reserved <c>.example</c> domain never resolves.</summary>
    public const string DefaultApprovedHosts = "coach.riverside-runners.example";

    /// <summary>
    /// Creates the policy and loads the YAML file.
    /// </summary>
    /// <param name="approvedHosts">Comma-separated hosts that <c>ShareWithCoach</c> may send to.</param>
    public SharePolicy(string? approvedHosts = null)
    {
        ApprovedHosts = string.IsNullOrWhiteSpace(approvedHosts) ? DefaultApprovedHosts : approvedHosts;
        Kernel = new GovernanceKernel(new GovernanceOptions { PolicyPaths = [PolicyPath] });
    }

    /// <summary>Gets the path of the policy file in the output folder.</summary>
    public static string PolicyPath { get; } = Path.Combine(AppContext.BaseDirectory, "Policies", "share-allowlist.yaml");

    /// <summary>Gets the comma-separated approved hosts.</summary>
    public string ApprovedHosts { get; }

    /// <summary>Gets the governance kernel with the policy loaded.</summary>
    public GovernanceKernel Kernel { get; }

    /// <summary>
    /// Creates the options passed to <c>WithGovernance</c>.
    /// </summary>
    /// <returns>The governance options.</returns>
    public AgentFrameworkGovernanceOptions CreateOptions() => new()
    {
        DefaultAgentId = AgentId,
        ToolArgumentsResolver = context => ResolveArguments(context.Arguments),
    };

    /// <summary>
    /// Builds the values the policy conditions see: <c>url</c> and <c>summary</c> as strings, plus
    /// <c>url_host</c> (the lower-cased host of <c>url</c>) and <c>approved_hosts</c>.
    /// </summary>
    /// <remarks>
    /// Arguments are matched by exact, case-sensitive name, which is how <c>AIFunctionFactory</c> binds them,
    /// so <c>url_host</c> comes from the same <c>url</c> value the tool runs with. Every other argument is
    /// dropped, so a model-supplied key such as <c>URL_HOST</c> or <c>Approved_Hosts</c> can't shadow a
    /// policy value. This method never throws on model input.
    /// </remarks>
    /// <param name="arguments">The tool call arguments, as written by the model.</param>
    /// <returns>The policy context values.</returns>
    public Dictionary<string, object> ResolveArguments(IEnumerable<KeyValuePair<string, object?>> arguments)
    {
        string? url = null;
        string? summary = null;
        foreach (var (key, value) in arguments)
        {
            switch (key)
            {
                case "url": url = value?.ToString(); break;
                case "summary": summary = value?.ToString(); break;
            }
        }

        return new Dictionary<string, object>
        {
            ["url"] = url ?? string.Empty,
            ["summary"] = summary ?? string.Empty,
            ["url_host"] = Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host.ToLowerInvariant() : string.Empty,
            ["approved_hosts"] = ApprovedHosts,
        };
    }

    /// <inheritdoc/>
    public void Dispose() => Kernel.Dispose();
}
