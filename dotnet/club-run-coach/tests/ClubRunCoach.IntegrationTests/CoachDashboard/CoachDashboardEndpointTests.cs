using System.Net;
using System.Net.Http.Json;
using ClubRunCoach.CoachDashboard;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace ClubRunCoach.IntegrationTests.CoachDashboard;

public class CoachDashboardEndpointTests : IClassFixture<WebApplicationFactory<SyncStore>>
{
    private readonly WebApplicationFactory<SyncStore> _factory;

    public CoachDashboardEndpointTests(WebApplicationFactory<SyncStore> factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task GivenOversizedPayload_WhenPostedThenDeleted_IsCappedThenCleared()
    {
        // Arrange
        var client = _factory.CreateClient();
        var store = _factory.Services.GetRequiredService<SyncStore>();
        var oversized = new string('x', SyncStore.MaxSummaryLength * 2);
        var ct = TestContext.Current.CancellationToken;

        // Act
        var post = await client.PostAsJsonAsync("/api/sync", new SyncRequest(oversized), ct);
        var storedLength = store.List().Single().Summary.Length;
        var delete = await client.DeleteAsync("/api/sync", ct);

        // Assert
        Assert.Equal(HttpStatusCode.Accepted, post.StatusCode);
        Assert.Equal(SyncStore.MaxSummaryLength, storedLength);
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        Assert.Empty(store.List());
    }
}
