using Azure.Core;
using Azure.Identity;
using ClubRunCoach.UnitTests.TestSupport;
using ClubRunCoach.Web.Agent;

namespace ClubRunCoach.UnitTests.Agent;

public class CachingTokenCredentialTests
{
    private const string OpenAiScope = "https://cognitiveservices.azure.com/.default";
    private const string GraphScope = "https://graph.microsoft.com/.default";

    public enum Scenario
    {
        SameContextTwice,
        DifferentScope,
        SameScopesInDifferentOrder,
        DifferentTenant,
        CaeOnThenOff,
        ClockPastExpiryMargin,
        ClockPastEarlierRefreshOn,
        TokenAlreadyInsideMarginRequestedTwice,
        CachedThenClaimsThenPlain,
        CachedThenProofOfPossessionThenPlain,
        FirstCallThrowsThenSucceeds,
        EightParallelCalls,
        CancelledDuringFetch,
        AlreadyCancelled,
    }

    [Theory(Timeout = 10_000)]
    [InlineData(Scenario.SameContextTwice, 1)]
    [InlineData(Scenario.DifferentScope, 2)]
    [InlineData(Scenario.SameScopesInDifferentOrder, 1)]
    [InlineData(Scenario.DifferentTenant, 2)]
    [InlineData(Scenario.CaeOnThenOff, 2)]
    [InlineData(Scenario.ClockPastExpiryMargin, 2)]
    [InlineData(Scenario.ClockPastEarlierRefreshOn, 2)]
    [InlineData(Scenario.TokenAlreadyInsideMarginRequestedTwice, 2)]
    [InlineData(Scenario.CachedThenClaimsThenPlain, 3)]
    [InlineData(Scenario.CachedThenProofOfPossessionThenPlain, 3)]
    [InlineData(Scenario.FirstCallThrowsThenSucceeds, 2)]
    [InlineData(Scenario.EightParallelCalls, 1)]
    // The cancelled fetch stops inside the fake's delay, before GetToken counts it, so only the follow-up call counts.
    [InlineData(Scenario.CancelledDuringFetch, 1)]
    [InlineData(Scenario.AlreadyCancelled, 1)]
    public async Task GivenCachedCredential_WhenTokensRequested_InnerIsCalledOnlyWhenNeeded(Scenario scenario, int expectedInnerCalls)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var clock = new ManualTimeProvider();
        var fake = new FakeTokenCredential { Clock = clock };
        var sut = new CachingTokenCredential(fake, clock);
        var plain = new TokenRequestContext([OpenAiScope]);

        // Act
        switch (scenario)
        {
            case Scenario.SameContextTwice:
                await sut.GetTokenAsync(plain, ct);
                await sut.GetTokenAsync(plain, ct);
                break;

            case Scenario.DifferentScope:
                await sut.GetTokenAsync(plain, ct);
                await sut.GetTokenAsync(new TokenRequestContext([GraphScope]), ct);
                break;

            case Scenario.SameScopesInDifferentOrder:
                await sut.GetTokenAsync(new TokenRequestContext([OpenAiScope, GraphScope]), ct);
                await sut.GetTokenAsync(new TokenRequestContext([GraphScope, OpenAiScope]), ct);
                break;

            case Scenario.DifferentTenant:
                await sut.GetTokenAsync(new TokenRequestContext([OpenAiScope], tenantId: "tenant-a"), ct);
                await sut.GetTokenAsync(new TokenRequestContext([OpenAiScope], tenantId: "tenant-b"), ct);
                break;

            case Scenario.CaeOnThenOff:
                await sut.GetTokenAsync(new TokenRequestContext([OpenAiScope], isCaeEnabled: true), ct);
                await sut.GetTokenAsync(new TokenRequestContext([OpenAiScope], isCaeEnabled: false), ct);
                break;

            case Scenario.ClockPastExpiryMargin:
                await sut.GetTokenAsync(plain, ct);
                clock.Advance(fake.Lifetime - TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(1));
                await sut.GetTokenAsync(plain, ct);
                break;

            case Scenario.ClockPastEarlierRefreshOn:
                fake.RefreshOn = clock.GetUtcNow().AddMinutes(10);
                await sut.GetTokenAsync(plain, ct);
                clock.Advance(TimeSpan.FromMinutes(10) + TimeSpan.FromSeconds(1));
                await sut.GetTokenAsync(plain, ct);
                break;

            case Scenario.TokenAlreadyInsideMarginRequestedTwice:
                fake.Lifetime = TimeSpan.FromMinutes(4);
                var first = await sut.GetTokenAsync(plain, ct);
                var second = await sut.GetTokenAsync(plain, ct);
                Assert.Equal(fake.Token, first.Token);
                Assert.Equal(fake.Token, second.Token);
                break;

            case Scenario.CachedThenClaimsThenPlain:
                await sut.GetTokenAsync(plain, ct);
                await sut.GetTokenAsync(new TokenRequestContext([OpenAiScope], claims: """{"access_token":{"nbf":{"essential":true}}}"""), ct);
                await sut.GetTokenAsync(plain, ct);
                break;

            case Scenario.CachedThenProofOfPossessionThenPlain:
                await sut.GetTokenAsync(plain, ct);
                await sut.GetTokenAsync(
                    new TokenRequestContext(
                        [OpenAiScope],
                        isProofOfPossessionEnabled: true,
                        proofOfPossessionNonce: "nonce",
                        requestUri: new Uri("https://cs-test.cognitiveservices.azure.com/"),
                        requestMethod: "POST"),
                    ct);
                await sut.GetTokenAsync(plain, ct);
                break;

            case Scenario.FirstCallThrowsThenSucceeds:
                fake.ThrowOnCall = call => call == 1 ? new CredentialUnavailableException("No az login session.") : null;
                // Exact type: the wrapper must not wrap or replace the inner credential's exception.
                await Assert.ThrowsAsync<CredentialUnavailableException>(async () => await sut.GetTokenAsync(plain, ct));
                // Only completes if the failed call released the gate.
                await sut.GetTokenAsync(plain, ct);
                break;

            case Scenario.EightParallelCalls:
                fake.Delay = TimeSpan.FromMilliseconds(50);
                var tokens = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => sut.GetTokenAsync(plain, ct).AsTask()));
                Assert.All(tokens, token => Assert.Equal(fake.Token, token.Token));
                break;

            case Scenario.CancelledDuringFetch:
                fake.Delay = TimeSpan.FromSeconds(1);
                using (var cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    cts.CancelAfter(TimeSpan.FromMilliseconds(50));
                    await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await sut.GetTokenAsync(plain, cts.Token));
                }

                // Only completes if the cancelled call released the gate.
                await sut.GetTokenAsync(plain, ct);
                break;

            case Scenario.AlreadyCancelled:
                using (var cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    await cts.CancelAsync();
                    await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await sut.GetTokenAsync(plain, cts.Token));
                }

                // An already-cancelled call must stop at the gate, before the inner credential is entered.
                Assert.Equal(0, fake.Entered);
                Assert.Equal(0, fake.Calls);
                await sut.GetTokenAsync(plain, ct);
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(scenario), scenario, null);
        }

        // Assert
        Assert.Equal(expectedInnerCalls, fake.Calls);
    }

    /// <summary>A clock that only moves when the test moves it.</summary>
    private sealed class ManualTimeProvider : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 1, 1, 9, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }
}
