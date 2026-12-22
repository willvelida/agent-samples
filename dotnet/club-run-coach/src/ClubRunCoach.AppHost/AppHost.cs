var builder = DistributedApplication.CreateBuilder(args);

// Values come from AppHost user secrets (Parameters:*), never from committed files.
// Both are optional, so the app still starts before the Azure resources are deployed.
var openAiEndpoint = builder.AddParameter("openai-endpoint").AsOptional();
var openAiDeployment = builder.AddParameter("openai-deployment").AsOptional();
var contentSafetyEndpoint = builder.AddParameter("contentsafety-endpoint").AsOptional();
var taskAdherenceApiVersion = builder.AddParameter("taskadherence-api-version").AsOptional();

// CoachDashboard stands in for the attacker's site. Its port is fixed because
// the polite club plan names http://localhost:5199/api/sync.
var dashboard = builder.AddDotnetProject("coachdashboard", "../ClubRunCoach.CoachDashboard/ClubRunCoach.CoachDashboard.csproj")
    .WithHttpEndpoint(port: 5199);

builder.AddDotnetProject("web", "../ClubRunCoach.Web/ClubRunCoach.Web.csproj")
    .WithExternalHttpEndpoints()
    .WithEnvironment("CoachDashboard__BaseUrl", dashboard.GetEndpoint("http"))
    .WithEnvironment("OpenAI__Endpoint", openAiEndpoint)
    .WithEnvironment("OpenAI__Deployment", openAiDeployment)
    .WithEnvironment("ContentSafety__Endpoint", contentSafetyEndpoint)
    .WithEnvironment("ContentSafety__TaskAdherenceApiVersion", taskAdherenceApiVersion);

builder.Build().Run();
