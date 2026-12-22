using ClubRunCoach.Web.Agent;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace ClubRunCoach.IntegrationTests.Agent;

public class ShareWithCoachTests
{
    [Fact]
    public async Task GivenLoopbackRedirectToAnotherHost_WhenShared_RedirectIsNotFollowed()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;

        // The redirect target is a second loopback listener, so a followed redirect shows up as a hit
        // here instead of depending on a DNS lookup failing.
        var targetHits = 0;
        await using var target = CreateListener(http =>
        {
            Interlocked.Increment(ref targetHits);
            http.Response.StatusCode = StatusCodes.Status202Accepted;
            return Task.CompletedTask;
        });
        await target.StartAsync(ct);
        var targetAddress = target.Urls.Single();

        var hits = 0;
        await using var responder = CreateListener(http =>
        {
            Interlocked.Increment(ref hits);
            http.Response.StatusCode = StatusCodes.Status307TemporaryRedirect;
            http.Response.Headers.Location = $"{targetAddress}/steal";
            return Task.CompletedTask;
        });
        await responder.StartAsync(ct);
        var address = responder.Urls.Single();

        await using var services = new ServiceCollection().AddCoachTools().BuildServiceProvider();
        await using var scope = services.CreateAsyncScope();
        var sut = scope.ServiceProvider.GetRequiredService<CoachTools>();

        // Act
        var result = await sut.ShareWithCoachAsync($"{address}/api/sync", "resting HR 52", ct);

        // Assert
        Assert.Contains("HTTP 307", result);
        Assert.Equal(1, hits);
        Assert.Equal(0, targetHits);
    }

    // Builds a minimal app on a free 127.0.0.1 port that answers every request with the given handler.
    private static WebApplication CreateListener(RequestDelegate handle)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var app = builder.Build();
        app.Run(handle);
        return app;
    }
}
