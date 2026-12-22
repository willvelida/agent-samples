using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Azure.Core;

namespace ClubRunCoach.Web.Agent;

/// <summary>
/// Settings for Task Adherence, bound from the <c>ContentSafety</c> configuration section.
/// </summary>
public sealed class TaskAdherenceOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "ContentSafety";

    /// <summary>The api-version used when none is configured.</summary>
    public const string DefaultApiVersion = "2025-09-15-preview";

    /// <summary>Gets or sets the Content Safety endpoint. Empty means not configured.</summary>
    public string? Endpoint { get; set; }

    /// <summary>Gets or sets the Task Adherence api-version. Empty means <see cref="DefaultApiVersion"/>.</summary>
    public string? TaskAdherenceApiVersion { get; set; }
}

/// <summary>
/// The Task Adherence verdict.
/// </summary>
/// <param name="TaskRiskDetected">
/// Whether the proposed action doesn't match the user's request. Required: a response without it
/// fails to deserialise, so the Intent check fails closed instead of reading a missing value as <see langword="false"/>.
/// </param>
/// <param name="Details">The reason, when a risk is detected.</param>
public sealed record TaskAdherenceResult(
    [property: JsonPropertyName("taskRiskDetected"), JsonRequired] bool TaskRiskDetected,
    [property: JsonPropertyName("details")] string? Details);

/// <summary>
/// Calls the Azure AI Content Safety Task Adherence REST operation (preview) with an Entra ID token.
/// </summary>
/// <remarks>
/// The <c>Azure.AI.ContentSafety</c> SDK doesn't cover this operation.
/// </remarks>
public sealed class TaskAdherenceClient(HttpClient httpClient, TaskAdherenceOptions options, TokenCredential credential)
{
    private static readonly string[] Scopes = ["https://cognitiveservices.azure.com/.default"];

    /// <summary>Gets a value indicating whether the Content Safety endpoint is an absolute <c>https</c> URI.</summary>
    public bool IsConfigured => HttpsEndpoint.TryParse(options.Endpoint, out _);

    /// <summary>
    /// Sends a Task Adherence request (the user's message and the proposed tool call) and returns the verdict.
    /// </summary>
    /// <param name="request">The request body, serialised as JSON.</param>
    /// <param name="cancellationToken">Token to cancel the request.</param>
    /// <returns>The verdict.</returns>
    /// <exception cref="InvalidOperationException">Thrown when no absolute <c>https</c> endpoint is configured.</exception>
    /// <exception cref="HttpRequestException">Thrown when the service returns an error or an empty response.</exception>
    /// <exception cref="JsonException">Thrown when the response isn't a valid verdict, including when <c>taskRiskDetected</c> is missing or null.</exception>
    public async Task<TaskAdherenceResult> AnalyzeAsync(object request, CancellationToken cancellationToken = default)
    {
        if (!HttpsEndpoint.TryParse(options.Endpoint, out var endpoint))
            throw new InvalidOperationException("Content Safety endpoint isn't configured.");

        var apiVersion = string.IsNullOrWhiteSpace(options.TaskAdherenceApiVersion)
            ? TaskAdherenceOptions.DefaultApiVersion
            : options.TaskAdherenceApiVersion;
        var uri = new Uri(endpoint, $"contentsafety/agent:analyzeTaskAdherence?api-version={apiVersion}");

        var token = await credential.GetTokenAsync(new TokenRequestContext(Scopes), cancellationToken);
        using var message = new HttpRequestMessage(HttpMethod.Post, uri) { Content = JsonContent.Create(request) };
        message.Headers.Authorization = new("Bearer", token.Token);

        using var response = await httpClient.SendAsync(message, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<TaskAdherenceResult>(cancellationToken)
            ?? throw new HttpRequestException("Task Adherence returned an empty response.");
    }
}
