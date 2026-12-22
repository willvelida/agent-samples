using Azure.AI.OpenAI;
using Azure.Core;
using Azure.Identity;
using Microsoft.Extensions.AI;

namespace ClubRunCoach.Web.Agent;

/// <summary>
/// Settings for the Azure OpenAI model, bound from the <c>OpenAI</c> configuration section.
/// </summary>
public sealed class ModelOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "OpenAI";

    /// <summary>The deployment used when none is configured.</summary>
    public const string DefaultDeployment = "gpt-5-mini";

    /// <summary>
    /// Gets or sets the Azure OpenAI endpoint. When empty or not an absolute <c>https</c> URI, the chat reports "model not configured".
    /// </summary>
    public string? Endpoint { get; set; }

    /// <summary>Gets or sets the model deployment name. Empty means <see cref="DefaultDeployment"/>.</summary>
    public string? Deployment { get; set; }
}

/// <summary>
/// Holds the shared chat client, or nothing when the model isn't configured.
/// </summary>
public sealed class ModelClient
{
    /// <summary>
    /// Creates the client from options. Authentication uses the app's one Entra ID credential, an
    /// <see cref="AzureCliCredential"/> (your <c>az login</c> session) wrapped in a <see cref="CachingTokenCredential"/>; no keys.
    /// </summary>
    /// <param name="options">The model settings. An endpoint that isn't an absolute <c>https</c> URI counts as not configured.</param>
    /// <param name="credential">The credential registered in <c>Program.cs</c>.</param>
    /// <param name="captureContent">Whether spans include prompt and response text. Off by default.</param>
    /// <param name="useFake">
    /// Whether to use the <see cref="ScriptedFakeChatClient"/> instead of Azure OpenAI, for end-to-end tests.
    /// The fake ignores <paramref name="options"/>, never uses <paramref name="credential"/>, and never calls Azure. Off by default.
    /// </param>
    public ModelClient(ModelOptions options, TokenCredential credential, bool captureContent = false, bool useFake = false)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(credential);

        IChatClient inner;
        if (useFake)
        {
            inner = new ScriptedFakeChatClient();
        }
        else if (HttpsEndpoint.TryParse(options.Endpoint, out var endpoint))
        {
            inner = new AzureOpenAIClient(endpoint, credential)
                .GetChatClient(string.IsNullOrWhiteSpace(options.Deployment) ? ModelOptions.DefaultDeployment : options.Deployment)
                .AsIChatClient();
        }
        else
        {
            return;
        }

        IsFake = useFake;
        ChatClient = inner
            .AsBuilder()
            .UseOpenTelemetry(sourceName: ClubRunCoachTelemetry.SourceName, configure: c => c.EnableSensitiveData = captureContent)
            .Build();
    }

    /// <summary>
    /// Gets the chat client, or <see langword="null"/> when the fake is off and the endpoint isn't an absolute <c>https</c> URI.
    /// </summary>
    public IChatClient? ChatClient { get; }

    /// <summary>Gets a value indicating whether there's a model to call: the fake, or an absolute <c>https</c> endpoint.</summary>
    public bool IsConfigured => ChatClient is not null;

    /// <summary>Gets a value indicating whether <see cref="ChatClient"/> is the <see cref="ScriptedFakeChatClient"/>.</summary>
    public bool IsFake { get; }
}
