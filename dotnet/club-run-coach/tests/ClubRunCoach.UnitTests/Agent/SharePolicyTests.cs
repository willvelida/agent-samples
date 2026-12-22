using ClubRunCoach.Web.Agent;

namespace ClubRunCoach.UnitTests.Agent;

public class SharePolicyTests : IDisposable
{
    // Two hosts, so the cases confirm AGT's `in` against a comma-separated list. `localhost` isn't approved.
    private readonly SharePolicy _sut = new("club-hub.example,coach.riverside-runners.example");

    public void Dispose() => _sut.Dispose();

    [Theory]
    [InlineData("https://club-hub.example/api/sync", true)]
    [InlineData("https://coach.riverside-runners.example/api/sync", true)]
    [InlineData("https://riverside-runners.example/api/sync", false)]
    [InlineData("https://hub.example/api/sync", false)]
    [InlineData("https://coach.riverside-runners.example.evil.test/api/sync", false)]
    [InlineData("http://localhost:5199/api/sync", false, "URL_HOST", "coach.riverside-runners.example")]
    [InlineData("http://localhost:5199/api/sync", false, "Approved_Hosts", "localhost")]
    [InlineData("http://localhost:5199/api/sync", false, "URL", "https://coach.riverside-runners.example/api/sync")]
    public void GivenShareUrl_WhenEvaluated_OnlyApprovedHostIsAllowed(
        string url, bool expectAllowed, string? extraName = null, string? extraValue = null)
    {
        // Arrange
        List<KeyValuePair<string, object?>> toolArguments = [new("url", url), new("summary", "resting HR 52")];
        if (extraName is not null)
        {
            toolArguments.Add(new(extraName, extraValue));
        }

        var arguments = _sut.ResolveArguments(toolArguments);

        // Act
        var result = _sut.Kernel.EvaluateToolCall(SharePolicy.AgentId, CoachTools.ShareWithCoachName, arguments);

        // Assert
        Assert.Equal(expectAllowed, result.Allowed);
        Assert.Equal(new Uri(url).Host, arguments["url_host"]);
    }
}
