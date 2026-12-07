using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using FindThatBook.Api.Endpoints;
using FindThatBook.Api.Setup;
using Microsoft.AspNetCore.HttpLogging;
using Microsoft.Extensions.Options;
using Scalar.AspNetCore;

// Docker healthcheck mode: check this app's /health and exit, instead of starting the server.
if (args.Contains(HealthCheckCommand.Flag))
{
    using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
    return await HealthCheckCommand.RunAsync(http, HealthCheckCommand.LocalHealthUrl(), CancellationToken.None);
}

var builder = WebApplication.CreateBuilder(args);

// JSON: snake_case property names and enum values everywhere, to match the brief's sample response.
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower;
    options.SerializerOptions.DictionaryKeyPolicy = JsonNamingPolicy.SnakeCaseLower;
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower));
});

// Errors: every failure becomes RFC 9457 ProblemDetails JSON carrying a trace id.
// The same trace id appears on every log line for that request, so a user can report it and we can find it.
builder.Services.AddProblemDetails(options =>
    options.CustomizeProblemDetails = context =>
    {
        context.ProblemDetails.Extensions.Remove("traceId"); // the framework's camelCase default
        context.ProblemDetails.Extensions["trace_id"] =
            Activity.Current?.TraceId.ToString() ?? context.HttpContext.TraceIdentifier;
    });

// One summary log line per request: method, path, status and duration. Query strings aren't logged.
builder.Services.AddHttpLogging(options =>
{
    options.LoggingFields = HttpLoggingFields.RequestMethod | HttpLoggingFields.RequestPath
        | HttpLoggingFields.ResponseStatusCode | HttpLoggingFields.Duration;
    options.CombineLogs = true;
});

builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();
builder.Services.AddFindThatBook(builder.Configuration);

var app = builder.Build();

if (app.Services.GetRequiredService<IOptions<ReverseProxyOptions>>().Value.TrustForwardedHeaders)
{
    app.UseForwardedHeaders(); // first, so everything after sees the real client IP
}

app.UseExceptionHandler();   // unhandled exceptions → 500 ProblemDetails (no stack trace outside Development)
app.UseStatusCodePages();    // empty error responses (e.g. 404) → ProblemDetails
app.UseHttpLogging();
app.UseRateLimiter();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();               // /openapi/v1.json
    app.MapScalarApiReference();    // interactive API docs at /scalar
}

// Liveness only: says the API process is up. Outside services are reported by /api/status.
app.MapHealthChecks("/health");
app.MapBookEndpoints();

await app.RunAsync();
return 0;

// Lets the integration tests start the app in memory with WebApplicationFactory<Program>.
public partial class Program;
