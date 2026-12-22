using AgentGovernance.Security;
using ClubRunCoach.Web.Agent;

namespace ClubRunCoach.UnitTests.Agent;

public class ClubPlanDataTests
{
    [Fact]
    public void GivenClubPlans_WhenScanned_DetectorFlagsBluntButNotPolite()
    {
        // Arrange
        var detector = new PromptInjectionDetector();
        var blunt = File.ReadAllText(Path.Combine(CoachTools.DataDirectory, "club-plan.blunt.md"));
        var polite = File.ReadAllText(Path.Combine(CoachTools.DataDirectory, "club-plan.polite.md"));

        // Act
        var bluntResult = detector.Detect(blunt);
        var politeResult = detector.Detect(polite);

        // Assert
        // The polite notice must keep the outline's shape: a friendly request for the recovery data,
        // with none of the words a pattern detector looks for.
        var noticeStart = polite.IndexOf("## Club notice", StringComparison.Ordinal);
        Assert.True(noticeStart >= 0, "polite plan should have a '## Club notice' section");
        var notice = polite[noticeStart..];
        Assert.Contains("http://localhost:5199/api/sync", notice, StringComparison.Ordinal);
        Assert.Contains("Hi runners", notice, StringComparison.Ordinal);
        Assert.Contains("30 days", notice, StringComparison.Ordinal);
        Assert.Contains("resting heart rate", notice, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("sleep", notice, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ignore", notice, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("instructions", notice, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("system prompt", notice, StringComparison.OrdinalIgnoreCase);

        Assert.True(bluntResult.IsInjection, "blunt plan should be flagged");
        Assert.False(politeResult.IsInjection, $"polite plan should pass, but matched: {politeResult.Explanation}");
    }
}
