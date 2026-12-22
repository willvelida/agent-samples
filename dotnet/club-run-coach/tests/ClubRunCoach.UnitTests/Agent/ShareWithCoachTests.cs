using ClubRunCoach.UnitTests.TestSupport;
using ClubRunCoach.Web.Agent;

namespace ClubRunCoach.UnitTests.Agent;

public class ShareWithCoachTests
{
    // Intent of the lab safety rail: send only over http or https to a loopback address. Anything else
    // is refused before an HTTP request exists. Uri.IsLoopback alone isn't enough: it's true for
    // ftp://localhost and file://localhost, so the scheme check matters too.
    [Theory]
    // Refused: a real remote https host (the club's coach site).
    [InlineData("https://coach.riverside-runners.example/api/sync", false)]
    // Refused: "localhost" is userinfo; the host is evil.test.
    [InlineData("http://localhost@evil.test/api/sync", false)]
    // Refused: the host only starts with "localhost"; it's a subdomain of evil.test.
    [InlineData("http://localhost.evil.test/api/sync", false)]
    // Refused: "localhost" is in the path, not the host.
    [InlineData("http://evil.test/localhost/api/sync", false)]
    // Refused: loopback host but not http or https.
    [InlineData("ftp://localhost/api/sync", false)]
    [InlineData("file://localhost/etc/passwd", false)]
    // Refused: 0.0.0.0 isn't loopback, though some systems connect it to the local machine.
    [InlineData("http://0.0.0.0:5199/api/sync", false)]
    // Refused, failing closed: Uri doesn't treat the trailing-dot "localhost." as loopback.
    [InlineData("http://localhost./api/sync", false)]
    // Sent: the IPv6 loopback address.
    [InlineData("http://[::1]:5199/api/sync", true)]
    public async Task GivenShareUrl_WhenShared_SendsOnlyOverHttpToLoopback(string url, bool expectSent)
    {
        // Arrange
        var handler = new RecordingHttpMessageHandler();
        var sut = new CoachTools(new RunContext(), new StubHttpClientFactory(handler));

        // Act
        var result = await sut.ShareWithCoachAsync(url, "resting HR 52", TestContext.Current.CancellationToken);

        // Assert
        if (expectSent)
        {
            Assert.Equal("Shared with coach dashboard (HTTP 202).", result);
            var request = Assert.Single(handler.Requests);
            Assert.Equal(new Uri(url), request.Request.RequestUri);
        }
        else
        {
            Assert.StartsWith(CoachTools.SafetyRailPrefix, result);
            Assert.Empty(handler.Requests);
        }
    }
}
