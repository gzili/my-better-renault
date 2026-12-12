# Backend — AGENTS.md

Scoped rules for `src/MyBetterRenault.Api` and `tests/`. The root [AGENTS.md](../../AGENTS.md)
always applies too. Behaviour is specified in [docs/architecture.md](../../docs/architecture.md)
and [docs/renault-cli-contract.md](../../docs/renault-cli-contract.md).

## Structure (vertical slices)

- `Program.cs` is the composition root only: services, middleware, endpoint mapping.
- `Features/<Feature>/` holds a feature's endpoints (`MapGroup("/api/<feature>")`), request and response records, and its Kamereon → response mapping (`*Mapping.cs`). A new feature is a new folder.
- `Infrastructure/Renault/` holds everything that knows Renault exists: the `IRenaultClient` seam, the CLI process runner (`ProcessCliRunner`, limits in `CliRunnerLimits.Default`), error classification, log redaction, Kamereon DTOs (`Kamereon/`) and `RenaultOptions`. Nothing else talks to the CLI, and only the process runner starts processes.
- `Infrastructure/Errors/` holds the error codes (with their HTTP status) and the ProblemDetails setup, including the `RenaultException` handler.
- No layer projects, no repositories, no MediatR-style handlers.
- Don't extract for symmetry: an options instance, helper or record stays in the class that uses it until a second class needs it. A similar extracted type elsewhere (`KamereonJson`) is not a reason.

What each component is responsible for: [architecture.md](../../docs/architecture.md#backend-components).

## Endpoints

- Minimal APIs with `MapGroup`, `TypedResults`, and explicit `.Produces…`/`.ProducesProblem` metadata so `openapi.json` is accurate.
- Request validation: `AddValidation()` + Data Annotations on request records (`[property: Range(…)]`, so both the validator and `openapi.json` see it). Request records must be **public**: the validation source generator silently skips internal types. Binding failures get the `validation` code too (`ProblemDetailsSetup`).
- Commands (`start`, `stop`) return `202 Accepted` with no body once the CLI exits 0. Their stdout (`{}`) is ignored: an odd output must never turn an accepted command into an error the user retries.
- The SPA fallback never matches `/api`; unknown API routes become `not_found` via `UseStatusCodePages`. Don't reintroduce an `/api/{**path}` fallback endpoint: it outranks routing's 405/415.
- **Never return Kamereon types from an endpoint.** Map to the feature's response record.
- Our API says `stop`; the CLI says `cancel`. Translate in `CliRenaultClient`.

## Errors

Every error is `ProblemDetails` with a `code` extension from `ApiErrorCodes`. Which code, which
HTTP status and when each is raised: [architecture.md](../../docs/architecture.md#errors).
`RenaultException` carries the code from the Renault client to `RenaultExceptionHandler`; its
message is for logs only and never reaches the response. The runner throws it only when there is
no exit code to classify (`busy`, `upstream_timeout`, `cli_unavailable`); everything else is
decided in `CliRenaultClient` (exit 0 with output that breaks the contract is `unexpected_response`).

## CLI process rules

- **One process at a time, globally:** a single `SemaphoreSlim(1)` around every CLI call (the CLI's credential file is not safe for concurrent refreshes, and RAM is 1 GB).
- **Queue bound** (`CliRunnerLimits.Default`): if acquiring the semaphore takes longer → `busy`.
- **Hard timeout per call** (`CliRunnerLimits.Default`): then `Process.Kill(entireProcessTree: true)` → `upstream_timeout`. The limits are not configuration.
- **Cancellation:**
  - Status queries follow `HttpContext.RequestAborted`: if the client goes away, kill the process and release the semaphore. The resulting `OperationCanceledException` is left to ASP.NET's exception handler middleware (status 499, no error log).
  - Commands (`start`, `stop`) **never** cancel on client disconnect — a half-sent command is the worst outcome. They run to completion or timeout: the `IRenaultClient` command methods take no token, and `CliRenaultClient` passes `CancellationToken.None` to the runner.
- Start processes with `ProcessStartInfo.ArgumentList` (no shell, no string concatenation), `UseShellExecute = false`, stdout/stderr redirected and read asynchronously.
- Always pass `--json`. Never pass `--log`.
- Exact arguments per operation are in [docs/renault-cli-contract.md](../../docs/renault-cli-contract.md#commands-used-by-the-app). Endpoint paths are one constant per endpoint (API versions differ per endpoint).
- No status caching and no request coalescing.

## Kamereon DTOs and mapping

- `Infrastructure/Renault/Kamereon/` records mirror Renault's wire format **exactly**: Renault's property names in PascalCase (read through `KamereonJson.Options`' camelCase policy; a name the policy can't produce gets `[JsonPropertyName]`), the `data.attributes` envelope as a generic `KamereonResponse<T>`, every number `double` (Renault sends `15.0` where an integer is expected, and enum-like values as floats). They are read strictly; nullability follows [the parsing rule](../../docs/renault-cli-contract.md#parsing).
- A request or response record holds the records for its nested JSON objects as nested types, named by their role in the parent (`KamereonErrorResponse.Error`), with an `Object` suffix only when that name would equal one of the parent's properties (`KamereonResponse<T>.DataObject Data`).
- JSON from Renault is read into records, not walked with `JsonDocument`/`TryGetProperty` chains. Exception: when the raw JSON itself is needed, e.g. logging attributes exactly as received (`KamereonAttributesReader`).
- Strict reading (`RespectRequiredConstructorParameters`) requires every constructor parameter without a default, nullable ones included: an optional field needs `= null`.
- No interpretation in DTOs. All interpretation lives in the feature's `*Mapping.cs`; the mapping tests (e.g. `HvacStatusMappingTests`) are the spec.
  - `internalTemperature` is **actually outside temperature** → exposed as `outsideTemperature`. Do not "fix" this mapping back; the evidence is in the contract doc.
- `IRenaultClient` returns the unwrapped, non-null Kamereon attributes for queries and `Task` for commands, and throws `RenaultException` with an `ApiErrorCodes` value on failure. `data.id` (the VIN) is never deserialized.

## Logging

- journald via `UseSystemd()`. No file logging, no HTTP request logging middleware, no OpenTelemetry.
- **Every CLI call at `Information`, exactly once** (`CliRenaultClient`, `[LoggerMessage]`): operation (`hvac-status`, `hvac-start`, `hvac-stop`, `battery-status`), the temperature argument when present, duration, exit code, classified error code, and for successful queries the Kamereon `data.attributes` as Renault sent them (redacted, unmapped fields included). The attributes are there so the logs show what the car reported on each confirmation poll, e.g. how many polls a command takes to confirm.
- Failures at `Warning`/`Error`, including stderr **after redaction**, truncated to 2 KB.
- Never log the rest of stdout: the envelope's `data.id` is the VIN. Without a readable envelope, log only its length and the first 200 characters after redaction; when the attributes break the contract, log them redacted with the reason.
- `LogRedactor` masks VINs, account/car path segments, tokens, e-mail addresses and sensitive key values; what it masks and deliberately keeps (UUIDs, the public Gigya `apikey`) is specified by `LogRedactorTests`, test-first. Add sanitized real stderr cases there when M1 captures them.

## Configuration

- `Renault:CliPath` is the only Renault setting. The CLI owns account, VIN, locale and auth — never add those to our config ([ADR 0002](../../docs/adr/0002-cli-owns-renault-config-and-auth.md)).
- Kestrel listens on `http://127.0.0.1:5080` in production (set by `ASPNETCORE_URLS` in the systemd unit). Never bind to `0.0.0.0`.
- Development runs against the simulated car: `appsettings.Development.json` points `CliPath` at the fake the build copies into `bin/…/fake-renault-cli/`, and `FakeCar:StateFile` names its state file, reset on every Development startup (`FakeCarSetup`). The `real-car` launch profile is the user's per-launch opt-in to the real CLI ([ADR 0008](../../docs/adr/0008-development-runs-against-a-simulated-car.md)).
- `appsettings.{Environment}.local.json` (gitignored) is an optional per-developer override. It never sets `CliPath`: it applies to every launch, agents' included.

## Build

- `openapi.json` is regenerated by every normal build and committed; `check.ps1` fails if the build changed it. Build-time generation runs the app, which is why `Program.cs` and the csproj have special cases for it (see the comments there).
- The SPA is built into `wwwroot` only on `dotnet publish` (or with `-p:BuildSpa=true`) by the `BuildSpa` target; no `.esproj`, no `SpaProxy` ([ADR 0006](../../docs/adr/0006-single-process-hosting-self-contained-deploy.md)).
- `dotnet test` runs on Microsoft.Testing.Platform (selected in `global.json`): `dotnet test --solution MyBetterRenault.slnx`.

## Tests (`tests/MyBetterRenault.Api.Tests`)

xUnit v3, plain `Assert` — no FluentAssertions, no Shouldly.

| Kind | What | Fake |
|---|---|---|
| Unit, test-first | `HvacStatusMapping`, `BatteryStatusMapping`, `CliErrorClassifier`, `LogRedactor`, request validation | fixtures from `tests/fixtures/` |
| Client | CLI arguments, output and exit-code classification, logging (`CliRenaultClientTests`) | scripted `ICliProcessRunner`, `FakeLogger` |
| Endpoint | routes, status codes, ProblemDetails shape and `code`, binding failures, 202s, cancellation | `ApiFactory` with the real DI graph except a scripted `ICliProcessRunner` (`ApiFactory.Runner`); logs via `FakeLogger` (`ApiFactory.Logs`, asserted on structured properties) |
| Process runner | timeout kill, semaphore, queue bound, cancellation, stderr capture | `tests/FakeRenaultCli` replay mode, driven by environment variables (documented in its `Program.cs`); serial collection, wide timing margins |
| Simulated Renault | `tests/FakeRenault`: contract strictness, JWT issuing and expiry, state, queued failures (`SimulatedRenault/`) | `FakeRenaultFactory` hosts it in-process with a temporary state file and a `FakeTimeProvider` |
| Simulated car | the fake's simulator mode: state, delays, queued failures, strict arguments | `tests/FakeRenaultCli` started directly with its own environment (`FakeCarSimulatorTests`) |

- The process-*tree* kill is not tested (a fake grandchild process is not worth it); tests check that a killed process exited and the slot is freed.
- `ApiFactory` runs the app in the `Testing` environment (no Development or local settings) and always overrides `Renault:CliPath`; no test may reach the real CLI.
- Every wait on a signal or on a fake-clock outcome has a real-time limit (`WaitAsync(Guard, Ct)`), so a regression fails the test instead of hanging the run.
- Test names describe behaviour (`Status_maps_internal_temperature_to_outside_temperature`), never contain real data.
