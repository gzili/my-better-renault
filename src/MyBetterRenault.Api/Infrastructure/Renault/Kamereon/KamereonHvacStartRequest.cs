using System.Text.Json.Nodes;

namespace MyBetterRenault.Api.Infrastructure.Renault.Kamereon;

/// <summary>Bodies for the <c>actions/hvac-start</c> endpoint, which both starts and stops HVAC.</summary>
internal static class KamereonHvacStartRequest
{
    // renault-api sends the temperature as an integer; so does this.
    public static string Start(int temperature) =>
        Body(new JsonObject { ["action"] = "start", ["targetTemperature"] = temperature });

    public static string Stop() => Body(new JsonObject { ["action"] = "stop" });

    private static string Body(JsonObject attributes) =>
        new JsonObject
        {
            ["data"] = new JsonObject { ["type"] = "HvacStart", ["attributes"] = attributes },
        }.ToJsonString();
}
