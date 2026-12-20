using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.WebUtilities;

namespace FakeRenault;

/// <summary>
/// Answers exactly the requests of the Renault contract (renault-api 0.6.3's, see the M10 wire facts)
/// and anything else with 400 and the reason, which reaches the UI as <c>upstream_error</c>.
/// Written from the contract, never from the backend's client, so the two can disagree.
/// </summary>
public sealed partial class Simulator(
    FakeCredentials credentials,
    FixtureStore fixtures,
    CarStateFile stateFile,
    JwtIssuer jwts,
    TimeProvider time,
    ILogger<Simulator> logger
)
{
    private const string GigyaJwtPath = "/accounts.getJWT";
    private const string FormMediaType = "application/x-www-form-urlencoded";
    private const string JwtFields = "data.personId,data.gigyaDataCenter";
    private const string JwtExpiration = "900";

    private const string KamereonMediaType = "application/vnd.api+json";

    // The app's temperature range; the backend validates it first, so anything else is a backend bug.
    private const int MinTemperature = 18;
    private const int MaxTemperature = 25;

    private const string LevelsFixture = "kamereon/soc-levels.json";
    private const int LevelStep = 5;

    private enum Operation
    {
        FetchJwt,
        HvacStatus,
        BatteryStatus,
        HvacStart,
        HvacStop,
        Levels,
        SetLevels,
    }

    public async Task HandleAsync(HttpContext context)
    {
        var request = context.Request;
        using var reader = new StreamReader(request.Body);
        var body = await reader.ReadToEndAsync(context.RequestAborted);

        var reply = await ReplyAsync(request, body, context.RequestAborted);
        var path = request.Path.Value ?? "";
        if (reply.IsRejection)
        {
            LogRejected(logger, request.Method, path, reply.Body);
        }
        else
        {
            LogServed(logger, request.Method, path, reply.Status);
        }

        context.Response.StatusCode = reply.Status;
        context.Response.ContentType = reply.ContentType;
        await context.Response.WriteAsync(reply.Body, context.RequestAborted);
    }

    private async Task<Reply> ReplyAsync(HttpRequest request, string body, CancellationToken cancellationToken)
    {
        // Read the latency first, then wait, then re-read: edits made during the wait count.
        if (!stateFile.TryLoad(out var state, out var problem))
        {
            return Reply.Rejected(problem);
        }

        await Task.Delay(state.LatencyMs, cancellationToken);

        using var _ = await stateFile.LockAsync(cancellationToken);
        if (!stateFile.TryLoad(out state, out problem))
        {
            return Reply.Rejected(problem);
        }

        var isGigya = request.Path == GigyaJwtPath;
        var (operation, rejection) = isGigya ? CheckGigya(request, body) : CheckKamereon(request, body);
        if (operation is not { } valid)
        {
            return Reply.Rejected(rejection!);
        }

        if (!isGigya)
        {
            // Our choice: Kamereon's status for an unknown or expired JWT isn't captured yet, and 401
            // with renault-api's "unauthorized" body is what makes the backend's re-fetch and retry run.
            var jwt = request.Headers["x-gigya-id_token"].ToString();
            if (jwts.Check(jwt) != JwtCheck.Valid)
            {
                return Reply.Json(
                    fixtures.Response("upstream/kamereon/unauthorized.json", StatusCodes.Status401Unauthorized)
                );
            }
        }

        var now = time.GetUtcNow();
        if (state.Pending is { } pending && pending.At <= now)
        {
            state = state with { Hvac = pending.Hvac, Pending = null, HvacChangedAt = pending.At };
        }

        if (state.PendingLevels is { } pendingLevels && pendingLevels.At <= now)
        {
            state = ChangeLevels(state, pendingLevels);
        }

        var service = isGigya ? SimulatedFailure.Gigya : SimulatedFailure.Kamereon;
        var failure = state.FailNext.FirstOrDefault(entry => entry.Service == service);
        if (failure is not null)
        {
            var remaining = state.FailNext.ToList();
            remaining.Remove(failure);
            stateFile.Save(state with { FailNext = remaining });
            return Reply.Json(fixtures.Response(failure.Fixture, failure.Status));
        }

        Reply reply;
        switch (valid)
        {
            case Operation.FetchJwt:
                reply = FetchJwt(state.JwtLifetimeSeconds);
                break;
            case Operation.HvacStatus:
                reply = HvacStatus(state);
                break;
            case Operation.BatteryStatus:
                if (state.Charge is { ReportedAt: null } charge)
                {
                    state = state with { Charge = charge with { ReportedAt = now } };
                }

                reply = BatteryStatus(state.Charge);
                break;
            case Operation.Levels:
                reply = Levels(state.Levels);
                break;
            case Operation.SetLevels:
                if (state.ConfirmCommands)
                {
                    var (socMin, socTarget) = ReadLevels(body);
                    var change = new PendingLevels(socMin, socTarget, now.AddSeconds(state.ConfirmAfterSeconds));
                    state =
                        state.ConfirmAfterSeconds == 0
                            ? ChangeLevels(state, change)
                            : state with
                            {
                                PendingLevels = change,
                            };
                }

                // renault-api's, like the HVAC commands' responses below.
                reply = Reply.Json(fixtures.Response("upstream/kamereon/soc-levels.set.json", StatusCodes.Status200OK));
                break;
            default:
                var start = valid == Operation.HvacStart;
                var target = start ? "on" : "off";
                if (state.ConfirmCommands)
                {
                    state =
                        state.ConfirmAfterSeconds == 0
                            ? state with
                            {
                                Hvac = target,
                                Pending = null,
                                HvacChangedAt = now,
                            }
                            : state with
                            {
                                Pending = new PendingChange(target, now.AddSeconds(state.ConfirmAfterSeconds)),
                            };
                }

                // No capture of our car's command responses yet; renault-api's are served with 200, as
                // its own tests do. The backend ignores a command's success body.
                reply = Reply.Json(
                    fixtures.Response(
                        start ? "upstream/kamereon/hvac-start.start.json" : "upstream/kamereon/hvac-start.stop.json",
                        StatusCodes.Status200OK
                    )
                );
                break;
        }

        stateFile.Save(state);
        return reply;
    }

    // The capture of the current state; after a command took effect, with only its lastUpdateTime
    // patched (as text, so every other byte stays the capture's) to when that happened.
    private Reply HvacStatus(CarState state)
    {
        var capture = fixtures.Response($"kamereon/hvac-status.{state.Hvac}.json");
        if (state.HvacChangedAt is not { } changedAt)
        {
            return Reply.Json(capture);
        }

        var timestamp = Timestamp(changedAt);
        var matches = LastUpdateTime().Matches(capture.Body);
        if (matches.Count != 1)
        {
            throw new InvalidOperationException(
                $"FakeRenault: the hvac-status.{state.Hvac} capture has {matches.Count} lastUpdateTime fields, not 1."
            );
        }

        var body = LastUpdateTime().Replace(capture.Body, $"${{prefix}}{timestamp}\"");
        return Reply.Json(capture with { Body = body });
    }

    // The unplugged capture, with the charge knob's fields patched in (re-serialized: 1.0 becomes 1,
    // which reads the same).
    private Reply BatteryStatus(SimulatedCharge? charge)
    {
        var capture = fixtures.Response("kamereon/battery-status.unplugged.json");
        if (charge is null)
        {
            return Reply.Json(capture);
        }

        var body = JsonNode.Parse(capture.Body)!;
        var attributes = body["data"]!["attributes"]!.AsObject();
        var reportedAt = Timestamp(charge.ReportedAt!.Value);
        attributes["timestamp"] = reportedAt;
        attributes["plugStatus"] = charge.PlugStatus;
        attributes["chargingStatus"] = charge.ChargingStatus;
        attributes["chargingRemainingTime"] = charge.ChargingRemainingTime;
        attributes["chargingRemainingTimeLastUpdateDateTime"] = reportedAt;
        return Reply.Json(capture with { Body = body.ToJsonString() });
    }

    // Assumed, not captured: saving the levels the car already has doesn't move their timestamp. The
    // pessimistic guess, so a client that waits for it to move fails here rather than on the car
    // (docs/renault-contract.md#open-probes).
    private CarState ChangeLevels(CarState state, PendingLevels change)
    {
        var current = state.Levels is { } levels
            ? (levels.SocMin, levels.SocTarget)
            : ReadLevels(fixtures.Response(LevelsFixture).Body);
        return state with
        {
            PendingLevels = null,
            Levels =
                current == (change.SocMin, change.SocTarget)
                    ? state.Levels
                    : new SimulatedLevels(change.SocMin, change.SocTarget, change.At),
        };
    }

    private Reply Levels(SimulatedLevels? levels)
    {
        var capture = fixtures.Response(LevelsFixture);
        if (levels is null)
        {
            return Reply.Json(capture);
        }

        var body = JsonNode.Parse(capture.Body)!.AsObject();
        body["lastEnergyUpdateTimestamp"] = Timestamp(levels.ChangedAt);
        body["socMin"] = levels.SocMin;
        body["socTarget"] = levels.SocTarget;
        return Reply.Json(capture with { Body = body.ToJsonString() });
    }

    // The captures' format: UTC, whole seconds, "Z".
    private static string Timestamp(DateTimeOffset time) =>
        time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    private static (int SocMin, int SocTarget) ReadLevels(string body)
    {
        var levels = JsonNode.Parse(body)!;
        return (levels["socMin"]!.GetValue<int>(), levels["socTarget"]!.GetValue<int>());
    }

    [GeneratedRegex("""(?<prefix>"lastUpdateTime":\s*")[^"]*"(?=\s*[,}])""")]
    private static partial Regex LastUpdateTime();

    // renault-api's success fixture with this process's JWT patched in.
    private Reply FetchJwt(int lifetimeSeconds)
    {
        var fixture = fixtures.Response("upstream/gigya/get-jwt.json", StatusCodes.Status200OK);
        var body = JsonNode.Parse(fixture.Body)!.AsObject();
        body["id_token"] = jwts.Issue(lifetimeSeconds);
        return new Reply(fixture.Status, "application/json; charset=utf-8", body.ToJsonString());
    }

    private (Operation? Operation, string? Problem) CheckGigya(HttpRequest request, string body)
    {
        if (request.Method != HttpMethods.Post)
        {
            return Problem($"Gigya {GigyaJwtPath} takes POST, not {request.Method}.");
        }

        if (request.QueryString.HasValue)
        {
            return Problem($"Gigya {GigyaJwtPath} takes its fields in a form body; the query must be empty.");
        }

        if (
            !MediaTypeHeaderValue.TryParse(request.ContentType, out var mediaType)
            || mediaType.MediaType != FormMediaType
        )
        {
            return Problem(
                $"Gigya {GigyaJwtPath} takes a form body ({FormMediaType}), not Content-Type \"{request.ContentType}\"."
            );
        }

        var form = QueryHelpers.ParseQuery(body);
        Dictionary<string, (string Value, string Expected)> expected = new(StringComparer.Ordinal)
        {
            ["ApiKey"] = (credentials.GigyaApiKey, "the fake credential file's \"gigya-api-key\""),
            ["login_token"] = (credentials.LoginToken, "the fake credential file's \"gigya_login_token\""),
            ["fields"] = (JwtFields, $"\"{JwtFields}\""),
            ["expiration"] = (JwtExpiration, JwtExpiration),
        };

        if (form.Keys.FirstOrDefault(name => !expected.ContainsKey(name)) is { } unexpected)
        {
            return Problem($"Gigya {GigyaJwtPath} got the unexpected form field \"{unexpected}\".");
        }

        foreach (var (name, (value, description)) in expected)
        {
            if (!form.TryGetValue(name, out var values) || values.Count != 1)
            {
                return Problem($"Gigya {GigyaJwtPath} needs the form field \"{name}\" exactly once.");
            }

            if (values.ToString() != value)
            {
                return Problem($"Gigya {GigyaJwtPath}'s form field \"{name}\" must be {description}.");
            }
        }

        return (Operation.FetchJwt, null);
    }

    private (Operation? Operation, string? Problem) CheckKamereon(HttpRequest request, string body)
    {
        var path = request.Path.Value ?? "";
        string account,
            version,
            vin,
            endpoint;
        bool isKcm;
        switch (path.Split('/'))
        {
            case [
                "",
                "commerce",
                "v1",
                "accounts",
                var a,
                "kamereon",
                "kca",
                "car-adapter",
                var v,
                "cars",
                var car,
                .. var rest,
            ]:
                (account, version, vin, endpoint, isKcm) = (a, v, car, string.Join('/', rest), false);
                break;
            case ["", "commerce", "v1", "accounts", var a, "kamereon", "kcm", var v, "vehicles", var car, .. var rest]:
                (account, version, vin, endpoint, isKcm) = (a, v, car, string.Join('/', rest), true);
                break;
            default:
                return Problem($"{path} is neither Gigya {GigyaJwtPath} nor a Kamereon car-adapter or KCM path.");
        }

        // The operation per method the endpoint takes.
        (string Version, Operation? Get, Operation? Post)? expected = (isKcm, endpoint) switch
        {
            (false, "hvac-status") => ("v1", Operation.HvacStatus, null),
            (false, "battery-status") => ("v2", Operation.BatteryStatus, null),
            (false, "actions/hvac-start") => ("v1", null, Operation.HvacStart),
            (true, "ev/soc-levels") => ("v1", Operation.Levels, Operation.SetLevels),
            _ => null,
        };

        if (expected is not { } contract)
        {
            return Problem(
                $"\"{endpoint}\" is not a Kamereon endpoint the app uses (car adapter: hvac-status, battery-status, actions/hvac-start; KCM: ev/soc-levels)."
            );
        }

        if (version != contract.Version)
        {
            return Problem($"Kamereon {endpoint} is {contract.Version}, not {version}.");
        }

        if (account != credentials.AccountId)
        {
            return Problem("the account in the path is not the fake credential file's \"accound-id\".");
        }

        if (vin != credentials.Vin)
        {
            return Problem("the VIN in the path is not the fake credential file's \"vin\".");
        }

        var requested =
            HttpMethods.IsGet(request.Method) ? contract.Get
            : HttpMethods.IsPost(request.Method) ? contract.Post
            : null;
        if (requested is not { } operation)
        {
            var methods = (contract.Get, contract.Post) switch
            {
                (not null, not null) => "GET or POST",
                (not null, null) => "GET",
                _ => "POST",
            };
            return Problem($"Kamereon {endpoint} takes {methods}, not {request.Method}.");
        }

        if (request.Query.Count != 1 || !request.Query.TryGetValue("country", out var country) || country.Count != 1)
        {
            return Problem("Kamereon requests take exactly one query parameter, country.");
        }

        if (country.ToString() != credentials.Country)
        {
            return Problem(
                $"the country query must be the fake credential file's \"country\" ({credentials.Country})."
            );
        }

        var contentType = request.Headers.ContentType;
        if (contentType.Count != 1 || contentType.ToString() != KamereonMediaType)
        {
            return Problem(
                $"Kamereon requests carry Content-Type \"{KamereonMediaType}\" (no parameters, GETs included), not \"{contentType}\"."
            );
        }

        var apiKey = request.Headers["apikey"];
        if (apiKey.Count != 1 || apiKey.ToString() != credentials.KamereonApiKey)
        {
            return Problem("the apikey header must be the fake credential file's \"kamereon-api-key\".");
        }

        if (request.Headers["x-gigya-id_token"].Count != 1)
        {
            return Problem("Kamereon requests carry one x-gigya-id_token header with the JWT from Gigya.");
        }

        return operation switch
        {
            Operation.HvacStart => CheckHvacStart(body),
            Operation.SetLevels => CheckSetLevels(body),
            _ when body.Length == 0 => (operation, null),
            _ => Problem($"Kamereon {endpoint} {request.Method} takes no body."),
        };
    }

    // The JSON must match exactly; whitespace is not part of the contract.
    private static (Operation? Operation, string? Problem) CheckHvacStart(string body)
    {
        const string Shape =
            """{"data":{"type":"HvacStart","attributes":{"action":"stop"}}} or {"data":{"type":"HvacStart","attributes":{"action":"start","targetTemperature":<integer>}}}""";

        if (!TryParse(body, out var root, out var reason))
        {
            return Problem($"the hvac-start body is not JSON ({reason}).");
        }

        if (
            !HasExactly(root, "data")
            || !HasExactly(root.GetProperty("data"), "attributes", "type")
            || root.GetProperty("data").GetProperty("type") is not { ValueKind: JsonValueKind.String } type
            || type.GetString() != "HvacStart"
        )
        {
            return Problem($"the hvac-start body must be {Shape}.");
        }

        var attributes = root.GetProperty("data").GetProperty("attributes");
        if (HasExactly(attributes, "action") && IsString(attributes.GetProperty("action"), "stop"))
        {
            return (Operation.HvacStop, null);
        }

        if (
            !HasExactly(attributes, "action", "targetTemperature")
            || !IsString(attributes.GetProperty("action"), "start")
        )
        {
            return Problem($"the hvac-start body must be {Shape}.");
        }

        var temperature = attributes.GetProperty("targetTemperature");
        if (!IsInteger(temperature, out var degrees) || degrees is < MinTemperature or > MaxTemperature)
        {
            return Problem(
                $"targetTemperature must be an integer from {MinTemperature} to {MaxTemperature}, not {temperature.GetRawText()}."
            );
        }

        return (Operation.HvacStart, null);
    }

    private static (Operation? Operation, string? Problem) CheckSetLevels(string body)
    {
        if (!TryParse(body, out var root, out var reason))
        {
            return Problem($"the soc-levels body is not JSON ({reason}).");
        }

        if (!HasExactly(root, "socMin", "socTarget"))
        {
            return Problem("""the soc-levels body must be {"socMin":<integer>,"socTarget":<integer>}.""");
        }

        foreach (var (name, min, max) in new[] { ("socMin", 15, 45), ("socTarget", 55, 100) })
        {
            var level = root.GetProperty(name);
            if (!IsInteger(level, out var percent) || percent < min || percent > max || percent % LevelStep != 0)
            {
                return Problem(
                    $"{name} must be an integer from {min} to {max} in steps of {LevelStep}, not {level.GetRawText()}."
                );
            }
        }

        return (Operation.SetLevels, null);
    }

    private static bool TryParse(string body, out JsonElement root, out string reason)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            (root, reason) = (document.RootElement.Clone(), "");
            return true;
        }
        catch (JsonException ex)
        {
            (root, reason) = (default, ex.Message);
            return false;
        }
    }

    // Digits only: 21.0 and 2.1e1 are not what renault-api sends.
    private static bool IsInteger(JsonElement element, out int value)
    {
        value = 0;
        return element.ValueKind == JsonValueKind.Number
            && int.TryParse(element.GetRawText(), NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }

    private static bool HasExactly(JsonElement element, params string[] names) =>
        element.ValueKind == JsonValueKind.Object
        && element
            .EnumerateObject()
            .Select(property => property.Name)
            .Order(StringComparer.Ordinal)
            .SequenceEqual(names.Order(StringComparer.Ordinal));

    private static bool IsString(JsonElement element, string value) =>
        element.ValueKind == JsonValueKind.String && element.GetString() == value;

    private static (Operation? Operation, string? Problem) Problem(string reason) => (null, reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rejected {Method} {Path}: {Reason}")]
    private static partial void LogRejected(ILogger logger, string method, string path, string reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "{Method} {Path} → {Status}")]
    private static partial void LogServed(ILogger logger, string method, string path, int status);

    private sealed record Reply(int Status, string ContentType, string Body, bool IsRejection = false)
    {
        public static Reply Rejected(string reason) =>
            new(
                StatusCodes.Status400BadRequest,
                "text/plain; charset=utf-8",
                $"FakeRenault: {reason}",
                IsRejection: true
            );

        public static Reply Json(FixtureResponse fixture) =>
            new(fixture.Status, "application/json; charset=utf-8", fixture.Body);
    }
}
