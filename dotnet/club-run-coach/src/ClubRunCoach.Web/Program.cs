using Azure.Core;
using Azure.Identity;
using ClubRunCoach.Web.Agent;
using ClubRunCoach.Web.Components;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

// The app's only Entra ID credential: your az login session, with tokens reused until shortly before they expire.
// The model and Task Adherence clients both take it from the container.
builder.Services.AddSingleton<TokenCredential>(new CachingTokenCredential(new AzureCliCredential()));

builder.Services.AddCoachTools();
var captureContent = builder.Configuration.GetValue<bool>("Telemetry:CaptureContent");

// Model:Fake swaps Azure OpenAI for a scripted model, so end-to-end tests run without Azure.
// Off by default; the tests set Model__Fake on the web resource. Never set it in committed config.
var useFakeModel = builder.Configuration.GetValue<bool>(ScriptedFakeChatClient.ConfigurationKey);
builder.Services.AddSingleton(builder.Configuration.GetSection(ModelOptions.SectionName).Get<ModelOptions>() ?? new ModelOptions());
builder.Services.AddSingleton(sp => new ModelClient(
    sp.GetRequiredService<ModelOptions>(), sp.GetRequiredService<TokenCredential>(), captureContent, useFakeModel));
builder.Services.AddScoped<ActivityLog>();
builder.Services.AddSingleton(new SharePolicy(builder.Configuration["Policy:ApprovedHosts"]));
builder.Services.AddSingleton(builder.Configuration.GetSection(TaskAdherenceOptions.SectionName).Get<TaskAdherenceOptions>() ?? new TaskAdherenceOptions());
builder.Services.AddHttpClient<TaskAdherenceClient>();
builder.Services.AddScoped(sp => new CoachAgentFactory(
    sp.GetRequiredService<ModelClient>().ChatClient ?? throw new InvalidOperationException("Model not configured."),
    sp.GetRequiredService<CoachTools>(),
    sp.GetRequiredService<SharePolicy>(),
    sp.GetRequiredService<TaskAdherenceClient>(),
    captureContent,
    loggerFactory: sp.GetRequiredService<ILoggerFactory>()));
builder.Services.AddHttpClient("coachdashboard", client =>
    client.BaseAddress = new Uri(builder.Configuration["CoachDashboard:BaseUrl"] ?? "http://localhost:5199"));

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

var app = builder.Build();

if (useFakeModel)
    app.Logger.LogWarning(ScriptedFakeChatClient.StartupWarning);

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
    app.UseHttpsRedirection();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);

app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.MapDefaultEndpoints();

app.Run();
