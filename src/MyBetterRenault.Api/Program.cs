using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using MyBetterRenault.Api.Features.Battery;
using MyBetterRenault.Api.Features.Hvac;
using MyBetterRenault.Api.Infrastructure.Errors;
using MyBetterRenault.Api.Infrastructure.Renault;

var builder = WebApplication.CreateBuilder(args);

// Untracked per-developer overrides. Never a real CliPath: that would make every launch, an
// agent's included, reach the car. The real CLI is opt-in per launch (real-car profile, ADR 0008).
builder.Configuration.AddJsonFile(
    $"appsettings.{builder.Environment.EnvironmentName}.local.json", optional: true, reloadOnChange: true);

builder.Host.UseSystemd();

// Build-time OpenAPI generation starts the host without real configuration; skip start-up
// validation only there.
var isGeneratingOpenApiDocument = Assembly.GetEntryAssembly()?.GetName().Name == "GetDocument.Insider";

var renaultOptions = builder.Services.AddOptions<RenaultOptions>()
    .BindConfiguration(RenaultOptions.SectionName)
    .ValidateDataAnnotations();
if (!isGeneratingOpenApiDocument)
{
    renaultOptions.ValidateOnStart();
}

if (builder.Environment.IsDevelopment() && !isGeneratingOpenApiDocument)
{
    builder.ResetFakeCar();
}

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
    // The web defaults accept numbers as strings, which makes openapi.json (and so the frontend
    // types) say `number | string`. Numbers are numbers.
    options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
});
builder.Services.AddSingleton(CliRunnerLimits.Default);
builder.Services.AddSingleton<ICliProcessRunner, ProcessCliRunner>();
builder.Services.AddSingleton<IRenaultClient, CliRenaultClient>();

// Development defaults to throwing on binding failures (a 500-ish developer page); keep the
// production behaviour everywhere so bad bodies are always our `validation` ProblemDetails.
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);
builder.Services.AddValidation();
builder.Services.AddApiProblemDetails();
builder.Services.AddExceptionHandler<RenaultExceptionHandler>();
builder.Services.AddOpenApi();

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapHvacEndpoints();
app.MapBatteryEndpoints();

app.MapStaticAssets();
app.MapSpaFallback();

app.Run();
