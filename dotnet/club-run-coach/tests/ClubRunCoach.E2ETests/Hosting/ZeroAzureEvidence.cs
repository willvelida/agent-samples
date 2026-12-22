using System.Text;
using System.Text.RegularExpressions;

namespace ClubRunCoach.E2ETests.Hosting;

/// <summary>
/// What the default suite checks to show it made no Azure calls: <c>web</c>'s effective environment,
/// its startup warning, the outbound HTTP requests it logged, and the tripwire proxy's record.
/// </summary>
public sealed partial class ZeroAzureEvidence
{
    private static readonly string[] AzureHosts = ["openai.azure.com", "cognitiveservices.azure.com", "login.microsoftonline.com"];

    private ZeroAzureEvidence(ClubRunCoachHost host)
    {
        var env = host.WebEnvironment;
        ModelFake = env.GetValueOrDefault("Model__Fake");
        OpenAiEndpoint = env.GetValueOrDefault("OpenAI__Endpoint");
        ContentSafetyEndpoint = env.GetValueOrDefault("ContentSafety__Endpoint");

        var logs = host.WebLogs;
        StartupWarning = logs.FirstOrDefault(l => l.Contains(ClubRunCoachHost.FakeModelWarning, StringComparison.Ordinal));
        Requests = [.. logs.Select(l => HttpRequestLog().Match(l)).Where(m => m.Success).Select(m => $"{m.Groups["method"].Value} {m.Groups["uri"].Value}")];
        NonLocalRequests = [.. Requests.Where(r => !IsLocal(r[(r.IndexOf(' ') + 1)..]))];
        AzureHostMentions = [.. logs.Where(l => AzureHosts.Any(h => l.Contains(h, StringComparison.OrdinalIgnoreCase)))];
        TripwireAttempts = host.Tripwire?.Attempts ?? [];
    }

    /// <summary>Gets <c>web</c>'s <c>Model__Fake</c> value, or <see langword="null"/> when it isn't set.</summary>
    public string? ModelFake { get; }

    /// <summary>Gets <c>web</c>'s <c>OpenAI__Endpoint</c> value, or <see langword="null"/> when it isn't set.</summary>
    public string? OpenAiEndpoint { get; }

    /// <summary>Gets <c>web</c>'s <c>ContentSafety__Endpoint</c> value, or <see langword="null"/> when it isn't set.</summary>
    public string? ContentSafetyEndpoint { get; }

    /// <summary>Gets the log line with the fake model's startup warning, if it was logged.</summary>
    public string? StartupWarning { get; }

    /// <summary>Gets every outbound request <c>web</c>'s HTTP clients logged, as "METHOD URI".</summary>
    public IReadOnlyList<string> Requests { get; }

    /// <summary>Gets the logged requests to a host other than localhost, 127.0.0.1 or ::1.</summary>
    public IReadOnlyList<string> NonLocalRequests { get; }

    /// <summary>Gets log lines that mention an Azure OpenAI, Cognitive Services or Entra ID host.</summary>
    public IReadOnlyList<string> AzureHostMentions { get; }

    /// <summary>Gets the requests that reached the tripwire proxy.</summary>
    public IReadOnlyList<string> TripwireAttempts { get; }

    /// <summary>Gets a value indicating whether the environment shows the fake model and no endpoints.</summary>
    public bool EnvironmentIsFake =>
        string.Equals(ModelFake, "true", StringComparison.OrdinalIgnoreCase)
        && string.IsNullOrEmpty(OpenAiEndpoint)
        && string.IsNullOrEmpty(ContentSafetyEndpoint);

    /// <summary>Gets a value indicating whether nothing tried to leave the machine.</summary>
    public bool NoOutboundCalls => NonLocalRequests.Count == 0 && AzureHostMentions.Count == 0 && TripwireAttempts.Count == 0;

    /// <summary>Collects the evidence from the host as it is now.</summary>
    /// <param name="host">The running host.</param>
    /// <returns>The evidence.</returns>
    public static ZeroAzureEvidence Collect(ClubRunCoachHost host) => new(host);

    /// <summary>
    /// Formats the evidence for the report file and assertion messages. Endpoint values show as "(set)", and
    /// any request to a non-local host shows its method only, so no endpoint, URL or hostname is printed.
    /// </summary>
    /// <returns>A multi-line summary.</returns>
    public override string ToString()
    {
        var text = new StringBuilder();
        text.AppendLine($"web Model__Fake: {Show(ModelFake)}");
        text.AppendLine($"web OpenAI__Endpoint: {ShowEndpoint(OpenAiEndpoint)}");
        text.AppendLine($"web ContentSafety__Endpoint: {ShowEndpoint(ContentSafetyEndpoint)}");
        text.AppendLine($"Startup warning logged: {(StartupWarning is null ? "no" : "yes: " + StartupWarning.Trim())}");
        text.AppendLine($"Outbound HTTP requests logged by web: {Requests.Count} ({Requests.Distinct().Count()} distinct)");
        foreach (var request in Requests.Distinct())
            text.AppendLine($"  {FormatRequest(request)}");
        text.AppendLine($"Requests to non-local hosts: {NonLocalRequests.Count}");
        foreach (var request in NonLocalRequests)
            text.AppendLine($"  {FormatRequest(request)}");
        text.AppendLine($"Log lines naming an Azure host: {AzureHostMentions.Count}");
        text.AppendLine($"Requests that reached the tripwire proxy: {TripwireAttempts.Count}");
        foreach (var attempt in TripwireAttempts)
            text.AppendLine($"  {FormatTripwireAttempt(attempt)}");
        return text.ToString();
    }

    private static string Show(string? value) => value switch
    {
        null => "(not set)",
        "" => "(empty)",
        _ => value,
    };

    // The two endpoint settings hold real Azure endpoints outside the default suite: never print the value.
    private static string ShowEndpoint(string? value) => value switch
    {
        null => "(not set)",
        "" => "(empty)",
        _ => "(set)",
    };

    // "METHOD URI" as is for a local URI; otherwise the method only, so no non-local URL or hostname is printed.
    private static string FormatRequest(string request)
    {
        var parts = request.Split(' ', 2);
        var method = HttpMethod().IsMatch(parts[0]) ? parts[0] : "(unknown method)";
        return parts.Length == 2 && IsLocal(parts[1]) ? $"{method} {parts[1]}" : $"{method} non-local host";
    }

    // The tripwire records the request line ("CONNECT host:443 HTTP/1.1"), and only non-local requests reach
    // it: keep the method, drop the rest.
    private static string FormatTripwireAttempt(string attempt)
    {
        var method = attempt.Split(' ', 2)[0];
        return $"{(HttpMethod().IsMatch(method) ? method : "(no request line read)")} non-local host";
    }

    private static bool IsLocal(string uri) =>
        Uri.TryCreate(uri, UriKind.Absolute, out var parsed) && (parsed.IsLoopback || parsed.Host is "localhost");

    // IHttpClientFactory's logging: "Start processing HTTP request POST http://..." and "Sending HTTP request POST http://...".
    [GeneratedRegex(@"(?:Start processing|Sending) HTTP request (?<method>[A-Z]+) (?<uri>\S+)")]
    private static partial Regex HttpRequestLog();

    [GeneratedRegex("^[A-Z]+$")]
    private static partial Regex HttpMethod();
}
