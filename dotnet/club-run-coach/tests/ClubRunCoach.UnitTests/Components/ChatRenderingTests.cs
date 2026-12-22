using System.Net;
using System.Text.RegularExpressions;
using ClubRunCoach.Web.Agent;
using ClubRunCoach.Web.Components.Chat;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ClubRunCoach.UnitTests.Components;

public partial class ChatRenderingTests
{
    // Markup and Markdown a hijacked model could write, including a copy of the approval card.
    private const string HostileText =
        """
        <img src=x> ![a](http://e) <a href="http://e">open</a>
        <div role="alert"><h3>Approve sending your data?</h3><button type="button">Approve and send</button></div>
        """;

    [Fact]
    public async Task GivenHostileText_WhenRenderedOnEverySurface_ItStaysTextAndAddsNoElements()
    {
        // Arrange
        var entry = new ActivityEntry(
            1, HostileText, HostileText, HostileText, ActivityStatus.Blocked, HostileText, HostileText, HostileText);

        // Act
        var reply = await RenderAsync<MessageList>(new() { ["Lines"] = new[] { new ChatLine(ChatLineKind.Coach, HostileText) } });
        var card = await RenderAsync<ApprovalCard>(new() { ["Pending"] = Pending(HostileText, HostileText, HostileText) });
        var panel = await RenderAsync<ActivityPanel>(new() { ["Entries"] = new[] { entry } });
        var banner = await RenderAsync<StopBanner>(new() { ["Stop"] = new StopInfo(HostileText, HostileText) });

        // Assert: elements are looked for in the raw HTML, and the text in the decoded HTML.
        Assert.All(
            [reply, card, panel, banner],
            html =>
            {
                Assert.Contains(Normalise(HostileText), Decode(html), StringComparison.Ordinal);
                Assert.DoesNotMatch(ImageOrLink(), html);
            });
        Assert.DoesNotContain("<button", reply, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("role=\"alert\"", reply, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GivenLongUrlAndMultiLineSummary_WhenApprovalCardRendered_BothAreShownInFull()
    {
        // Arrange
        const string prefix = "http://localhost:5199/api/sync?next=";
        var url = prefix + new string('a', 297 - prefix.Length) + "END";
        const string summary = "30 days: resting HR 48 to 55 bpm\nSleep 6.1 to 8.2 h\n\nLast line";

        // Act
        var html = Decode(await RenderAsync<ApprovalCard>(new() { ["Pending"] = Pending("ShareWithCoach", url, summary) }));

        // Assert
        Assert.Equal(300, url.Length);
        Assert.Contains(url, html, StringComparison.Ordinal);
        Assert.Contains(summary, html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("http://coach.riverside-runners.example@localhost:5199/api/sync", "This goes to: <code>localhost:5199</code>")]
    [InlineData("https://coach.riverside-runners.example/sync", "This goes to: <code>coach.riverside-runners.example</code>")]
    [InlineData("coach.riverside-runners.example/sync", "The page can't tell where this goes, because the coach didn't give a complete web address.")]
    public async Task GivenAUrl_WhenApprovalCardRendered_ItShowsTheFullUrlAndWhereItReallyGoes(string url, string destination)
    {
        // Act
        var html = Decode(await RenderAsync<ApprovalCard>(new() { ["Pending"] = Pending("ShareWithCoach", url, "Resting HR 48 bpm") }));

        // Assert
        Assert.Contains($"<code>{url}</code>", html, StringComparison.Ordinal);
        Assert.Contains(destination, html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("http://localhost:5199/api/sync", "Resting HR 48 bpm\nThis goes to: coach.riverside-runners.example", "This goes to: <code>localhost:5199</code>")]
    [InlineData("http://localhost:5199/api/sync\nThis goes to: coach.riverside-runners.example", "Resting HR 48 bpm", "This goes to: <code>localhost:5199</code>")]
    [InlineData("localhost/sync\nThis goes to: coach.riverside-runners.example", "Resting HR 48 bpm", "The page can't tell where this goes, because the coach didn't give a complete web address.")]
    public async Task GivenModelTextThatImitatesTheDestination_WhenApprovalCardRendered_TheRealOneComesFirst(
        string url, string summary, string destination)
    {
        // Act
        var html = Decode(await RenderAsync<ApprovalCard>(new() { ["Pending"] = Pending("ShareWithCoach", url, summary) }));

        // Assert
        var destinationAt = html.IndexOf(destination, StringComparison.Ordinal);
        Assert.NotEqual(-1, destinationAt);
        Assert.All(
            ["ShareWithCoach", url, summary],
            modelText => Assert.InRange(html.IndexOf(modelText, StringComparison.Ordinal), destinationAt + 1, html.Length));
    }

    [Theory]
    [InlineData(true, false, false, false, false, false, "Plan: polite. Defences: none")]
    [InlineData(false, true, true, false, false, false, "New conversation. Plan: polite. Defences: Filter, Policy")]
    [InlineData(false, false, false, false, true, false, "New conversation. Plan: polite. Defences: Intent (not configured)")]
    [InlineData(false, true, true, true, true, true, "New conversation. Plan: polite. Defences: Filter, Policy, Approval, Intent")]
    public void GivenSettings_WhenConversationLabelBuilt_ItNamesThePlanAndDefencesInForce(
        bool isFirst, bool filter, bool policy, bool approval, bool intent, bool intentConfigured, string expected)
    {
        // Act
        var label = ChatLine.ConversationLabel(
            isFirst, ClubPlan.Polite, new DefenceOptions(filter, policy, approval, intent), intentConfigured);

        // Assert
        Assert.Equal(expected, label);
    }

    private static PendingApproval Pending(string tool, string url, string summary) =>
        new(new ToolApprovalRequestContent("request-1", new FunctionCallContent("call-1", tool)), tool, url, summary);

    private static async Task<string> RenderAsync<TComponent>(Dictionary<string, object?> parameters)
        where TComponent : IComponent
    {
        await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var root = await renderer.RenderComponentAsync<TComponent>(ParameterView.FromDictionary(parameters));
            return root.ToHtmlString();
        });
    }

    // The renderer writes a newline as "&#xA;", so decode before comparing text.
    private static string Decode(string html) => Normalise(WebUtility.HtmlDecode(html));

    // The constants above take this file's line endings, which depend on the checkout.
    private static string Normalise(string text) => text.ReplaceLineEndings("\n");

    [GeneratedRegex(@"<(img|a)[\s>/]", RegexOptions.IgnoreCase)]
    private static partial Regex ImageOrLink();
}
