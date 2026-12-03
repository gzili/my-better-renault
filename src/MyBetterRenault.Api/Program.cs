using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using MyBetterRenault.Api.Infrastructure.Errors;
using MyBetterRenault.Api.Infrastructure.Renault;

var builder = WebApplication.CreateBuilder(args);

// Untracked per-developer overrides, e.g. appsettings.Development.local.json with a real CliPath.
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

builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)));
builder.Services.AddValidation();
builder.Services.AddApiProblemDetails();
builder.Services.AddOpenApi();

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapStaticAssets();
app.MapApiNotFoundFallback();
app.MapFallbackToFile("index.html");

app.Run();
