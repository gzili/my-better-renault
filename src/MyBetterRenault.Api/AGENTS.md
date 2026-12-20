# Backend — AGENTS.md

Scoped rules for `src/MyBetterRenault.Api` and `tests/`. The root [AGENTS.md](../../AGENTS.md)
always applies too. Behaviour is specified in [docs/architecture.md](../../docs/architecture.md)
and [docs/renault-contract.md](../../docs/renault-contract.md).

## Structure (vertical slices)

- `Program.cs` is the composition root only: services, middleware, endpoint mapping.
- `Features/<Feature>/` holds a feature's endpoints (`MapGroup("/api/<feature>")`), request and response records, and its Kamereon → response mapping (`*Mapping.cs`). A new feature is a new folder.
- `Infrastructure/Renault/` holds everything that knows Renault exists: the `IRenaultClient` seam and `HttpRenaultClient`, the Gigya JWT source, the credential file, the `/health` check (`RenaultHealthCheck`), error classification, log redaction, Kamereon DTOs (`Kamereon/`), `RenaultOptions` and the DI registration (`RenaultSetup`). Nothing else talks to Renault.
- `Infrastructure/Errors/` holds the error codes (with their HTTP status) and the ProblemDetails setup, including the `RenaultException` handler.
- `Infrastructure/Validation/` holds validation attributes that aren't specific to a feature, even with a single user.
- No layer projects, no repositories, no MediatR-style handlers.
- Don't extract for symmetry: an options instance, helper or record stays in the class that uses it until a second class needs it. A similar extracted type elsewhere (`KamereonJson`) is not a reason.

What each component is responsible for: [architecture.md](../../docs/architecture.md#backend-components).

## Endpoints

- Minimal APIs with `MapGroup`, `TypedResults`, and explicit `.Produces…`/`.ProducesProblem` metadata so `openapi.json` is accurate.
- Request validation: `AddValidation()` + Data Annotations on request records (`[property: Range(…)]`, so both the validator and `openapi.json` see it). Request records must be **public**: the validation source generator silently skips internal types. Binding failures get the `validation` code too (`ProblemDetailsSetup`).
- Commands (`start`, `stop`, setting the battery levels) return `202 Accepted` with no body once Kamereon answers 2xx. The response body is logged, never parsed: an odd body must never turn an accepted command into an error the user retries.
- The SPA fallback never matches `/api`; unknown API routes become `not_found` via `UseStatusCodePages`. Don't reintroduce an `/api/{**path}` fallback endpoint: it outranks routing's 405/415.
- **Never return Kamereon types from an endpoint.** Map to the feature's response record.
- Our API says `stop`; Renault's request is the `stop` action on the `hvac-start` endpoint. That translation lives in `HttpRenaultClient` alone.

## Errors

Every error is `ProblemDetails` with a `code` extension from `ApiErrorCodes`. Which code, which
HTTP status and when each is raised: [architecture.md](../../docs/architecture.md#errors).
`RenaultException` carries the code from the Renault client to `RenaultExceptionHandler`; its
message is for logs only and never reaches the response; it names keys, never values. Which
Renault response gives which code is decided in one place, `RenaultErrorClassifier` (Kamereon) and
`GigyaJwtProvider` (Gigya), with the rules in [the contract](../../docs/renault-contract.md#errors).

## Renault client rules

The decisions are [ADR 0009](../../docs/adr/0009-native-renault-client-cli-only-logs-in.md); the
tests (`HttpRenaultClientTests`, `GigyaJwtProviderTests`, `CredentialFileTests`) are the spec.

- **Status reads never wait for each other**; they run concurrently. **Commands wait in one command queue** (`RenaultLimits.CommandQueueTimeout`, else `busy`), so a start and a stop never race. Changing the battery levels uses the same queue.
- **One operation timeout per operation** (`RenaultLimits.OperationTimeout`), covering the JWT fetch, the request and the retry → `upstream_timeout`. `HttpClient.Timeout` is infinite on both named clients; don't add another timeout. The limits are not configuration.
- **Cancellation:**
  - Status reads follow `HttpContext.RequestAborted`. The resulting `OperationCanceledException` is left to ASP.NET's exception handler middleware (status 499, no error log).
  - Commands **never** cancel on client disconnect — a half-sent command is the worst outcome. The `IRenaultClient` command methods take no token.
  - A shared JWT fetch is never aborted by one caller's cancellation; callers only stop waiting.
- **The only retry:** Kamereon rejects the JWT (`err.func.wired.unauthorized`) → invalidate that JWT, fetch a new one, retry once. Nothing else is retried in the backend: a command that failed otherwise may have reached the car.
- The named clients `Gigya` and `Kamereon` are each used by one consumer only (the login token and Gigya key never travel on the Kamereon client, the JWT and Kamereon key never on Gigya), and have their request loggers removed (`RemoveAllLoggers()`).
- The credential file is read-only for the app, re-read when its write time or length changes, and failures are never cached.
- Endpoint paths are one constant per endpoint (API versions differ per endpoint). The requests themselves are in [the contract](../../docs/renault-contract.md#kamereon-requests).
- No status caching, request coalescing or rate cap: the frontend's fetch triggers set the rate.

## Kamereon DTOs and mapping

- `Infrastructure/Renault/Kamereon/` records mirror Renault's wire format **exactly**: Renault's property names in PascalCase (read through `KamereonJson.Options`' camelCase policy; a name the policy can't produce gets `[JsonPropertyName]`), the `data.attributes` envelope as a generic `KamereonResponse<T>` (the KCM endpoint has none), every number `double` (Renault sends `15.0` where an integer is expected, and enum-like values as floats). They are read strictly; nullability follows [the parsing rule](../../docs/renault-contract.md#parsing). Fields that degrade instead (battery-status's charge fields) are still typed, only optional (`double? PlugStatus = null`).
- **Always read into typed records; never `JsonElement`, `JsonNode` or `object` fields to survive a type change.** A value observed as a number stays a number: Renault changing a field's type is not a realistic risk, and a wrong type is a broken contract (`unexpected_response`). What degrading guards against is a missing field (optional, nullable) and an unknown value (the mapping's `unknown` case).
- A request or response record, Kamereon's or our API's, holds the records for its nested JSON objects as nested types, named by their role in the parent (`KamereonErrorResponse.Error`), with an `Object` suffix only when that name would equal one of the parent's properties (`KamereonResponse<T>.DataObject Data`, `BatteryStatusResponse.ChargeTimeRemainingObject ChargeTimeRemaining`).
- JSON from Renault is read into records, not walked with `JsonDocument`/`TryGetProperty` chains.
- Strict reading (`RespectRequiredConstructorParameters`) requires every constructor parameter without a default, nullable ones included: an optional field needs `= null`.
- No interpretation in DTOs. All interpretation lives in the feature's `*Mapping.cs`; the mapping tests (e.g. `HvacStatusMappingTests`) are the spec.
- `IRenaultClient` returns the unwrapped, non-null Kamereon attributes for queries and `Task` for commands, and throws `RenaultException` with an `ApiErrorCodes` value on failure. `data.id` (the VIN) is never deserialized.

## Logging

- journald via `UseSystemd()`. No file logging, no HTTP request logging middleware, no OpenTelemetry.
- **Every Renault operation exactly once, at `Information`, or `Warning` if it failed** (`HttpRenaultClient`, `[LoggerMessage]`): operation (`hvac-status`, `hvac-start`, `hvac-stop`, `battery-status`, `soc-levels`, `soc-levels-set`), total, JWT and Kamereon durations (`JwtMs` is the time spent getting the JWT, cached or fetched), attempts, Kamereon's HTTP status and `errorCode`, our error code and the redacted reason (the `RenaultException` message), the redacted request body (commands), and the response body, success or error, as Renault sent it (unmapped fields included), redacted and truncated to 2 KB. The body is there so the logs show what the car reported on each confirmation poll, e.g. how many polls a command takes to confirm.
- **Every Gigya JWT fetch once** (`GigyaJwtProvider`): duration, outcome, granted lifetime, and on failure Gigya's `errorCode` and redacted `errorDetails`.
- The only other line of an operation: a JWT rejection that is retried gets its own `Warning` with the redacted body, because the operation line holds only the last response.
- **Never logged:** URLs (they hold the account ID and VIN), headers (API keys, the JWT), Gigya bodies (a success body is the token), credential-file values, the VIN (the envelope's `data.id` is masked by `LogRedactor`). `RenaultLoggingTests` enforces this across every log category.
- `LogRedactor` masks VINs, account/car path segments, tokens, e-mail addresses and sensitive key values; what it masks and deliberately keeps (UUIDs, the public Gigya `apikey`) is specified by `LogRedactorTests`, test-first. Add sanitized real Renault error bodies there when they are captured.

## Configuration

- `Renault:CredentialFile` is the only Renault setting: the CLI's credential file, absolute or relative to the content root, required, no default. URLs, API keys, account, VIN, locale and the login token come from that file — never add them to our config ([ADR 0009](../../docs/adr/0009-native-renault-client-cli-only-logs-in.md)).
- Kestrel listens on `http://127.0.0.1:5080` in production (set by `ASPNETCORE_URLS` in the systemd unit). Never bind to `0.0.0.0`.
- Development runs against the simulated Renault: `appsettings.Development.json` points `CredentialFile` at `tests/FakeRenault/fake-credentials.json`, whose URLs are the simulator's loopback port. The API contains no simulator code. The `real-car` launch profile is the user's per-launch opt-in to the real file ([ADR 0010](../../docs/adr/0010-development-runs-against-a-simulated-renault.md)).
- `appsettings.{Environment}.local.json` (gitignored) is an optional per-developer override. It never sets `CredentialFile`: it applies to every launch, agents' included.

## Build

- `openapi.json` is regenerated by every normal build and committed; `check.ps1` fails if the build changed it. Build-time generation runs the app, which is why `Program.cs` and the csproj have special cases for it (see the comments there).
- The SPA is built into `wwwroot` only on `dotnet publish` (or with `-p:BuildSpa=true`) by the `BuildSpa` target; no `.esproj`, no `SpaProxy` ([ADR 0011](../../docs/adr/0011-single-process-hosting-readytorun-deploy.md)).
- `dotnet test` runs on Microsoft.Testing.Platform (selected in `global.json`): `dotnet test --solution MyBetterRenault.slnx`.

## Tests (`tests/MyBetterRenault.Api.Tests`)

xUnit v3, plain `Assert` — no FluentAssertions, no Shouldly.

| Kind | What | Fake |
|---|---|---|
| Unit, test-first | `HvacStatusMapping`, `BatteryStatusMapping`, `BatteryLevelsMapping`, `RenaultErrorClassifier`, `CredentialFile`, `LogRedactor`, request validation | fixtures from `tests/fixtures/`, `TestCredentialFile` |
| Client | `HttpRenaultClient` and `GigyaJwtProvider`: exact requests, the retry, the queue, the operation timeout, JWT caching, logging (`RenaultLoggingTests` for the logging ban) | `StubHttpHandler` per named client, `FakeJwtSource`, `FakeTimeProvider`, `FakeLogger` |
| Endpoint | routes, status codes, ProblemDetails shape and `code`, binding failures, 202s, cancellation, and end to end through the client: success, the invisible 401 retry, `auth_required`, `renault_not_configured` | `ApiFactory`: the real DI graph against the simulated Renault (`ApiFactory.Renault`), one per test, with both named clients' requests observed (`GigyaRequests`, `KamereonRequests`); `ThrowingRenaultClient` for codes the simulator can't produce on demand; logs via `FakeLogger` (`ApiFactory.Logs`, asserted on structured properties) |
| Simulated Renault | `tests/FakeRenault`: contract strictness, JWT issuing and expiry, state, queued failures (`SimulatedRenault/`) | `FakeRenaultFactory` hosts it in-process with a temporary state file and a `FakeTimeProvider` |

- `ApiFactory` runs the app in the `Testing` environment (no Development or local settings) with the simulator's fake credential file; no test may use the real file or reach Renault.
- Compare JSON bodies with `JsonAssert.Equal`. Use `Assert.Equal` only where the exact text matters: logged and redacted bodies, captures served byte for byte, and numbers sent to Renault, which must stay integers (`JsonAssert` treats `21.0` and `21` as equal).
- Every wait on a signal or on a fake-clock outcome has a real-time limit (`WaitAsync(Guard, Ct)`), so a regression fails the test instead of hanging the run.
- Test names describe behaviour (`Status_passes_internal_temperature_through`), never contain real data.
