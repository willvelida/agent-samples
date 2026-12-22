using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.ServiceDiscovery;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace Microsoft.Extensions.Hosting;

/// <summary>
/// Adds the common Aspire services: service discovery, resilience, health checks, and OpenTelemetry.
/// </summary>
/// <remarks>
/// Each service project in the solution references this project.
/// To learn more, see <see href="https://aka.ms/aspire/service-defaults"/>.
/// </remarks>
public static class Extensions
{
    private const string HealthEndpointPath = "/health";
    private const string AlivenessEndpointPath = "/alive";

    /// <summary>
    /// Adds the shared service defaults to the app: OpenTelemetry, the default health checks,
    /// and service discovery. Every <see cref="System.Net.Http.HttpClient"/> also gets service discovery
    /// and the standard resilience handler.
    /// </summary>
    /// <remarks>
    /// The resilience handler does not retry unsafe HTTP methods (POST, PUT, PATCH, DELETE, CONNECT).
    /// This stops a non-idempotent request, such as sharing health data, from being sent more than once.
    /// </remarks>
    /// <typeparam name="TBuilder">The type of the host application builder.</typeparam>
    /// <param name="builder">The host application builder to configure.</param>
    /// <returns>The same <paramref name="builder"/>, so calls can be chained.</returns>
    public static TBuilder AddServiceDefaults<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        builder.ConfigureOpenTelemetry();

        builder.AddDefaultHealthChecks();

        builder.Services.AddServiceDiscovery();

        builder.Services.ConfigureHttpClientDefaults(http =>
        {
            // Turn on resilience by default. Retries are off for unsafe methods (POST, PUT, PATCH, DELETE, CONNECT)
            // so a non-idempotent request, such as sharing health data, is never sent more than once.
            http.AddStandardResilienceHandler(options => options.Retry.DisableForUnsafeHttpMethods());

            // Turn on service discovery by default
            http.AddServiceDiscovery();
        });

        // Uncomment the following to restrict the allowed schemes for service discovery.
        // builder.Services.Configure<ServiceDiscoveryOptions>(options =>
        // {
        //     options.AllowedSchemes = ["https"];
        // });

        return builder;
    }

    /// <summary>
    /// Configures OpenTelemetry logging, metrics, and tracing for the app.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Logs include formatted messages and scopes. Metrics cover ASP.NET Core, <see cref="System.Net.Http.HttpClient"/>,
    /// the .NET runtime, and the <see cref="ClubRunCoachTelemetry.SourceName"/> meter.
    /// </para>
    /// <para>
    /// Traces cover ASP.NET Core, <see cref="System.Net.Http.HttpClient"/>, the app's own activity source,
    /// and the <see cref="ClubRunCoachTelemetry.SourceName"/> activity source. Requests to the
    /// <c>/health</c> and <c>/alive</c> endpoints are not traced.
    /// </para>
    /// <para>
    /// Data is exported over OTLP only when the <c>OTEL_EXPORTER_OTLP_ENDPOINT</c> setting has a value.
    /// </para>
    /// </remarks>
    /// <typeparam name="TBuilder">The type of the host application builder.</typeparam>
    /// <param name="builder">The host application builder to configure.</param>
    /// <returns>The same <paramref name="builder"/>, so calls can be chained.</returns>
    public static TBuilder ConfigureOpenTelemetry<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        builder.Logging.AddOpenTelemetry(logging =>
        {
            logging.IncludeFormattedMessage = true;
            logging.IncludeScopes = true;
        });

        builder.Services.AddOpenTelemetry()
            .WithMetrics(metrics =>
            {
                metrics.AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    .AddRuntimeInstrumentation()
                    .AddMeter(ClubRunCoachTelemetry.SourceName);
            })
            .WithTracing(tracing =>
            {
                tracing.AddSource(builder.Environment.ApplicationName)
                    .AddSource(ClubRunCoachTelemetry.SourceName)
                    .AddAspNetCoreInstrumentation(tracing =>
                        // Exclude health check requests from tracing
                        tracing.Filter = context =>
                            !context.Request.Path.StartsWithSegments(HealthEndpointPath)
                            && !context.Request.Path.StartsWithSegments(AlivenessEndpointPath)
                    )
                    // Uncomment the following line to enable gRPC instrumentation (requires the OpenTelemetry.Instrumentation.GrpcNetClient package)
                    //.AddGrpcClientInstrumentation()
                    .AddHttpClientInstrumentation();
            });

        builder.AddOpenTelemetryExporters();

        return builder;
    }

    private static TBuilder AddOpenTelemetryExporters<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        var useOtlpExporter = !string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]);

        if (useOtlpExporter)
        {
            builder.Services.AddOpenTelemetry().UseOtlpExporter();
        }

        // Uncomment the following lines to enable the Azure Monitor exporter (requires the Azure.Monitor.OpenTelemetry.AspNetCore package)
        //if (!string.IsNullOrEmpty(builder.Configuration["APPLICATIONINSIGHTS_CONNECTION_STRING"]))
        //{
        //    builder.Services.AddOpenTelemetry()
        //       .UseAzureMonitor();
        //}

        return builder;
    }

    /// <summary>
    /// Adds the default health checks: a <c>self</c> check, tagged <c>live</c>, that always reports healthy.
    /// It shows the app is running and can respond.
    /// </summary>
    /// <typeparam name="TBuilder">The type of the host application builder.</typeparam>
    /// <param name="builder">The host application builder to configure.</param>
    /// <returns>The same <paramref name="builder"/>, so calls can be chained.</returns>
    public static TBuilder AddDefaultHealthChecks<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        builder.Services.AddHealthChecks()
            // Add a default liveness check to ensure app is responsive
            .AddCheck("self", () => HealthCheckResult.Healthy(), ["live"]);

        return builder;
    }

    /// <summary>
    /// Maps the health check endpoints, but only in the Development environment.
    /// </summary>
    /// <remarks>
    /// <c>/health</c> reports ready only when every health check passes.
    /// <c>/alive</c> runs only the checks tagged <c>live</c>.
    /// Outside Development, no endpoints are mapped, because public health endpoints can expose details
    /// about the app. See <see href="https://aka.ms/aspire/healthchecks"/> before enabling them elsewhere.
    /// </remarks>
    /// <param name="app">The web application to add the endpoints to.</param>
    /// <returns>The same <paramref name="app"/>, so calls can be chained.</returns>
    public static WebApplication MapDefaultEndpoints(this WebApplication app)
    {
        // Adding health checks endpoints to applications in non-development environments has security implications.
        // See https://aka.ms/aspire/healthchecks for details before enabling these endpoints in non-development environments.
        if (app.Environment.IsDevelopment())
        {
            // All health checks must pass for app to be considered ready to accept traffic after starting
            app.MapHealthChecks(HealthEndpointPath);

            // Only health checks tagged with the "live" tag must pass for app to be considered alive
            app.MapHealthChecks(AlivenessEndpointPath, new HealthCheckOptions
            {
                Predicate = r => r.Tags.Contains("live")
            });
        }

        return app;
    }
}
