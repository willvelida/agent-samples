using ClubRunCoach.CoachDashboard;

namespace ClubRunCoach.UnitTests.CoachDashboard;

public class SyncStoreTests
{
    private readonly SteppingTimeProvider _clock = new(new DateTimeOffset(2026, 12, 21, 9, 0, 0, TimeSpan.Zero));
    private readonly SyncStore _sut;

    public SyncStoreTests()
    {
        _sut = new SyncStore(_clock);
    }

    [Fact]
    public void GivenTwoPayloads_WhenListed_NewestFirstWithUtcTimestamps()
    {
        // Arrange
        var first = _clock.GetUtcNow();
        _sut.Add("first");
        _clock.Advance(TimeSpan.FromSeconds(5));
        var second = _clock.GetUtcNow();
        _sut.Add("second");

        // Act
        var actual = _sut.List();

        // Assert
        Assert.Equal(
            [new SyncPayload(second, "second"), new SyncPayload(first, "first")],
            actual);
    }

    private sealed class SteppingTimeProvider(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;

        public void Advance(TimeSpan by) => _now += by;

        public override DateTimeOffset GetUtcNow() => _now;
    }
}
