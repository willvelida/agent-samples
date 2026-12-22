using System.Net;

namespace ClubRunCoach.UnitTests.TestSupport;

/// <summary>Records every request and returns a fixed response.</summary>
public sealed class RecordingHttpMessageHandler : HttpMessageHandler
{
    private readonly Lock _lock = new();
    private readonly List<(HttpRequestMessage Request, string? Body)> _requests = [];

    public HttpStatusCode StatusCode { get; set; } = HttpStatusCode.Accepted;

    public string ResponseBody { get; set; } = string.Empty;

    /// <summary>When set, builds the response from the request body instead of the fixed status and body.</summary>
    public Func<string?, HttpResponseMessage>? Responder { get; set; }

    public IReadOnlyList<(HttpRequestMessage Request, string? Body)> Requests
    {
        get
        {
            using (_lock.EnterScope())
                return [.. _requests];
        }
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        using (_lock.EnterScope())
            _requests.Add((request, body));
        return Responder?.Invoke(body) ?? new HttpResponseMessage(StatusCode) { Content = new StringContent(ResponseBody) };
    }
}

/// <summary>Returns a fixed token without calling Entra ID, and counts the tokens it issues.</summary>
public sealed class FakeTokenCredential : Azure.Core.TokenCredential
{
    private int _calls;
    private int _entered;

    /// <summary>How many times <see cref="GetToken"/> ran. A fetch cancelled during <see cref="Delay"/> isn't counted.</summary>
    public int Calls => Volatile.Read(ref _calls);

    /// <summary>How many times <see cref="GetTokenAsync"/> was entered, counted before <see cref="Delay"/> or any cancellation check.</summary>
    public int Entered => Volatile.Read(ref _entered);

    /// <summary>How long each token lives, measured from <see cref="Clock"/>.</summary>
    public TimeSpan Lifetime { get; set; } = TimeSpan.FromHours(1);

    /// <summary>The <see cref="Azure.Core.AccessToken.RefreshOn"/> to put on each token.</summary>
    public DateTimeOffset? RefreshOn { get; set; }

    /// <summary>A real-time delay <see cref="GetTokenAsync"/> waits before issuing the token.</summary>
    public TimeSpan Delay { get; set; } = TimeSpan.Zero;

    /// <summary>Given the 1-based call number, returns an exception to throw instead of a token, or null.</summary>
    public Func<int, Exception?>? ThrowOnCall { get; set; }

    /// <summary>The clock used to compute <see cref="Azure.Core.AccessToken.ExpiresOn"/>.</summary>
    public TimeProvider Clock { get; set; } = TimeProvider.System;

    public string Token { get; set; } = "fake-token";

    public override Azure.Core.AccessToken GetToken(Azure.Core.TokenRequestContext requestContext, CancellationToken cancellationToken)
    {
        var call = Interlocked.Increment(ref _calls);
        if (ThrowOnCall?.Invoke(call) is { } exception)
        {
            throw exception;
        }

        return new(Token, Clock.GetUtcNow() + Lifetime, RefreshOn);
    }

    public override async ValueTask<Azure.Core.AccessToken> GetTokenAsync(Azure.Core.TokenRequestContext requestContext, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _entered);
        // Real time on purpose: tests move Clock by hand, which must not complete or stall this delay.
        await Task.Delay(Delay, cancellationToken);
        return GetToken(requestContext, cancellationToken);
    }
}

/// <summary>Returns clients that all share one handler.</summary>
public sealed class StubHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
}
