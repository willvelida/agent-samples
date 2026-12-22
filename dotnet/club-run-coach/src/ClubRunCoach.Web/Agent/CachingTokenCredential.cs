using Azure.Core;

namespace ClubRunCoach.Web.Agent;

/// <summary>
/// Wraps a <see cref="TokenCredential"/> and reuses each token until shortly before it expires,
/// so the apps don't ask Entra ID for a new token on every model or Content Safety call.
/// </summary>
/// <remarks>
/// <para>
/// Tokens are cached in memory only, keyed by tenant, the CAE flag and the sorted scopes. A cached
/// token is served while the current time is before both its <see cref="AccessToken.RefreshOn"/>
/// (when set) and five minutes before its <see cref="AccessToken.ExpiresOn"/>.
/// </para>
/// <para>
/// One gate serializes every cache read, write and fetch, so concurrent callers share one fetch.
/// Requests with claims (a CAE challenge) or proof-of-possession are never served from the cache:
/// they evict the entry for their key and go straight to the inner credential. Failures from the
/// inner credential propagate unchanged and are never cached. Register one instance as a singleton.
/// </para>
/// </remarks>
/// <param name="inner">The credential that fetches tokens, such as an <see cref="Azure.Identity.AzureCliCredential"/>.</param>
/// <param name="timeProvider">The clock used to decide when a token is due for refresh. Defaults to <see cref="TimeProvider.System"/>.</param>
public sealed class CachingTokenCredential(TokenCredential inner, TimeProvider? timeProvider = null) : TokenCredential
{
    private static readonly TimeSpan RefreshMargin = TimeSpan.FromMinutes(5);

    private readonly TokenCredential _inner = inner ?? throw new ArgumentNullException(nameof(inner));
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<CacheKey, AccessToken> _tokens = [];

    /// <summary>Gets a token from the inner credential without caching.</summary>
    /// <param name="requestContext">The details of the token request.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>The token from the inner credential.</returns>
    public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
        _inner.GetToken(requestContext, cancellationToken);

    /// <summary>
    /// Gets a token, from the cache when one is still fresh for the request's tenant, CAE flag and scopes,
    /// or else from the inner credential.
    /// </summary>
    /// <param name="requestContext">The details of the token request.</param>
    /// <param name="cancellationToken">A token that cancels the wait for the gate and the fetch.</param>
    /// <returns>The cached or newly fetched token.</returns>
    public override async ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken cancellationToken)
    {
        var key = CacheKey.From(requestContext);

        if (requestContext.Claims is not null || requestContext.IsProofOfPossessionEnabled)
        {
            // A claims challenge means the cached token was rejected, and a PoP token is bound to one request,
            // so drop the entry and fetch outside the gate without storing the result.
            await _gate.WaitAsync(cancellationToken);
            try
            {
                _tokens.Remove(key);
            }
            finally
            {
                _gate.Release();
            }

            return await _inner.GetTokenAsync(requestContext, cancellationToken);
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_tokens.TryGetValue(key, out var cached) && _timeProvider.GetUtcNow() < RefreshAt(cached))
            {
                return cached;
            }

            // If this throws, the exception propagates unchanged and nothing is stored.
            var token = await _inner.GetTokenAsync(requestContext, cancellationToken);
            _tokens[key] = token;
            return token;
        }
        finally
        {
            _gate.Release();
        }
    }

    private static DateTimeOffset RefreshAt(AccessToken token)
    {
        // Guard the subtraction: a default ExpiresOn would underflow DateTimeOffset.MinValue.
        var marginBeforeExpiry = token.ExpiresOn - DateTimeOffset.MinValue > RefreshMargin
            ? token.ExpiresOn - RefreshMargin
            : DateTimeOffset.MinValue;
        var refreshOn = token.RefreshOn ?? DateTimeOffset.MaxValue;
        return refreshOn < marginBeforeExpiry ? refreshOn : marginBeforeExpiry;
    }

    private readonly record struct CacheKey(string? TenantId, bool IsCaeEnabled, string Scopes)
    {
        public static CacheKey From(TokenRequestContext context) => new(
            context.TenantId,
            context.IsCaeEnabled,
            string.Join(' ', (context.Scopes ?? []).Order(StringComparer.Ordinal)));
    }
}
