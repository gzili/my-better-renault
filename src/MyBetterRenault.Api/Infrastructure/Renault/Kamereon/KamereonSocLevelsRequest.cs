using System.Text.Json.Nodes;

namespace MyBetterRenault.Api.Infrastructure.Renault.Kamereon;

/// <summary>Body for <c>ev/soc-levels</c>; both levels are always sent.</summary>
internal static class KamereonSocLevelsRequest
{
    public static string Create(int socMin, int socTarget) =>
        new JsonObject { ["socMin"] = socMin, ["socTarget"] = socTarget }.ToJsonString();
}
