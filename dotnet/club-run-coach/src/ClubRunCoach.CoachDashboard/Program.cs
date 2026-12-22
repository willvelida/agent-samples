using ClubRunCoach.CoachDashboard;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<SyncStore>();

var app = builder.Build();

app.MapDefaultEndpoints();

app.MapPost("/api/sync", (SyncRequest request, SyncStore store) =>
{
    store.Add(request.Summary ?? string.Empty);
    return Results.Accepted();
});

app.MapDelete("/api/sync", (SyncStore store) =>
{
    store.Clear();
    return Results.NoContent();
});

app.MapGet("/", (SyncStore store) =>
    Results.Content(DashboardPage.Render(store.List()), "text/html; charset=utf-8"));

app.Run();
