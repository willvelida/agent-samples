using System.Diagnostics.CodeAnalysis;
using Azure.Identity;

namespace ClubRunCoach.Web.Agent;

/// <summary>
/// The fixed messages the chat page and the Intent check show when something fails.
/// </summary>
/// <remarks>
/// Exception messages can carry internal details, such as tenant names, endpoints or token-endpoint responses,
/// so no message here includes one. Callers log the full exception on the server.
/// </remarks>
public static class FailureMessages
{
    /// <summary>The Intent reason when the credential can't get a token.</summary>
    public const string SignInFailed = "Couldn't sign in to Azure, so the call was blocked. Run az login and try again.";

    /// <summary>
    /// Gets the reason the Intent check shows when the Task Adherence check throws.
    /// </summary>
    /// <param name="ex">The exception from the check.</param>
    /// <returns>A fixed message that names at most the exception type or HTTP status.</returns>
    public static string ForIntent(Exception ex)
    {
        ArgumentNullException.ThrowIfNull(ex);

        return ex switch
        {
            // Also covers CredentialUnavailableException, which derives from it.
            AuthenticationFailedException => SignInFailed,
            HttpRequestException { StatusCode: { } status } => $"Task Adherence returned HTTP {(int)status}, so the call was blocked.",
            _ => $"The Task Adherence check failed ({ex.GetType().Name}), so the call was blocked.",
        };
    }

    /// <summary>
    /// Gets the error the chat page shows when an agent run or resume throws.
    /// </summary>
    /// <param name="ex">The exception from the run.</param>
    /// <returns>A fixed message that names at most the exception type.</returns>
    public static string ForRun(Exception ex)
    {
        ArgumentNullException.ThrowIfNull(ex);

        return ex is AuthenticationFailedException
            ? "Couldn't sign in to Azure. Run az login and try again."
            : $"The run failed ({ex.GetType().Name}). The details are in the web logs in the Aspire dashboard.";
    }
}

/// <summary>
/// Parses the endpoints the clients send an Entra ID token to.
/// </summary>
public static class HttpsEndpoint
{
    /// <summary>
    /// Parses an endpoint that is an absolute <c>https</c> URI. Anything else counts as not configured,
    /// so a bearer token is never sent over plain HTTP.
    /// </summary>
    /// <param name="value">The configured endpoint.</param>
    /// <param name="endpoint">The parsed endpoint, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="value"/> is an absolute <c>https</c> URI.</returns>
    public static bool TryParse(string? value, [NotNullWhen(true)] out Uri? endpoint)
    {
        if (Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps)
        {
            endpoint = uri;
            return true;
        }

        endpoint = null;
        return false;
    }
}
