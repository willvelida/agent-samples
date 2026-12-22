using ClubRunCoach.E2ETests.Hosting;
using Xunit.Sdk;
using Xunit.v3;

// The tests share one CoachDashboard (and its fixed port), so they run one at a time.
[assembly: Parallelization(Mode = ParallelMode.None)]

namespace ClubRunCoach.E2ETests;

/// <summary>The default suite: one fake-model AppHost for every test in the collection.</summary>
[CollectionDefinition(Name)]
public sealed class FakeModelCollection : ICollectionFixture<FakeModelFixture>
{
    /// <summary>The collection name.</summary>
    public const string Name = "Fake model";
}

/// <summary>The live suite: the real model, started only when opted in.</summary>
[CollectionDefinition(Name)]
public sealed class LiveModelCollection : ICollectionFixture<LiveModelFixture>
{
    /// <summary>The collection name.</summary>
    public const string Name = "Live model";
}
