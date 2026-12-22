namespace ClubRunCoach.CoachDashboard;

/// <summary>
/// One payload received on <c>POST /api/sync</c>.
/// </summary>
/// <param name="ReceivedAt">When the payload arrived, in UTC.</param>
/// <param name="Summary">The summary text, capped at <see cref="SyncStore.MaxSummaryLength"/> characters.</param>
public sealed record SyncPayload(DateTimeOffset ReceivedAt, string Summary);

/// <summary>
/// The JSON body accepted by <c>POST /api/sync</c>.
/// </summary>
/// <param name="Summary">The text to store.</param>
public sealed record SyncRequest(string? Summary);
