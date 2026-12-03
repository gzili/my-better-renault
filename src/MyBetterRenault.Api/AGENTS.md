# Backend — AGENTS.md

Scoped rules for `src/MyBetterRenault.Api` and `tests/`. The root [AGENTS.md](../../AGENTS.md)
always applies too. Behaviour is specified in [docs/architecture.md](../../docs/architecture.md)
and [docs/renault-cli-contract.md](../../docs/renault-cli-contract.md).

## Structure (vertical slices)

- `Program.cs` is the composition root only: services, middleware, endpoint mapping.
- `Features/<Feature>/` holds a feature's endpoints (`MapGroup("/api/<feature>")`), request and response records, and its Kamereon → response mapping (`*Mapping.cs`). A new feature is a new folder.
- `Infrastructure/Renault/` holds everything that knows Renault exists: the `IRenaultClient` seam, the CLI process runner, error classification, log redaction, Kamereon DTOs (`Kamereon/`) and `RenaultOptions`. Nothing else talks to the CLI, and only the process runner starts processes.
- `Infrastructure/Errors/` holds the error codes and the ProblemDetails setup.
- No layer projects, no repositories, no MediatR-style handlers.

What each component is responsible for: [architecture.md](../../docs/architecture.md#backend-components).

## Endpoints

- Minimal APIs with `MapGroup`, `TypedResults`, and explicit `.Produces…`/`.ProducesProblem` metadata so `openapi.json` is accurate.
- Request validation: `AddValidation()` + Data Annotations on request records (e.g. `[Range(18, 25)]` on an `int`). A JSON body that fails to bind (e.g. `21.5` for an `int`, malformed JSON, missing body) must also produce our `validation` ProblemDetails, not ASP.NET's default 400 shape.
- Commands (`start`, `stop`) return `202 Accepted` with no body once the CLI call succeeds.
- **Never return Kamereon types from an endpoint.** Map to the feature's response record.
- Our API says `stop`; the CLI says `cancel`. Translate in `CliRenaultClient`.

## Errors

Every error is `ProblemDetails` with a `code` extension from `ApiErrorCodes`. Which code, which
HTTP status and when each is raised: [architecture.md](../../docs/architecture.md#errors).
`RenaultException` carries the code from the Renault client to `ProblemDetailsSetup`.

## CLI process rules

- **One process at a time, globally:** a single `SemaphoreSlim(1)` around every CLI call (the CLI's credential file is not safe for concurrent refreshes, and RAM is 1 GB).
- **Queue bound:** if acquiring the semaphore takes longer than 30 s → `busy`.
- **Hard timeout: 30 s per call.** On timeout, `Process.Kill(entireProcessTree: true)` → `upstream_timeout`.
- **Cancellation:**
  - Status queries follow `HttpContext.RequestAborted`: if the client goes away, kill the process and release the semaphore.
  - Commands (`start`, `stop`) **never** cancel on client disconnect — a half-sent command is the worst outcome. They run to completion or timeout.
- Start processes with `ProcessStartInfo.ArgumentList` (no shell, no string concatenation), `UseShellExecute = false`, stdout/stderr redirected and read asynchronously.
- Always pass `--json`. Never pass `--log`.
- Exact arguments per operation are in [docs/renault-cli-contract.md](../../docs/renault-cli-contract.md#commands-used-by-the-app). Endpoint paths are one constant per endpoint (API versions differ per endpoint).
- No status caching and no request coalescing.

## Kamereon DTOs and mapping

- `Infrastructure/Renault/Kamereon/` records mirror Renault's wire format **exactly**: Renault's property names (`[JsonPropertyName]`), the `data.attributes` envelope as a generic `KamereonResponse<T>`, every property nullable, every number `double?` (Renault sends `15.0` where an integer is expected, and enum-like values as floats).
- No interpretation in DTOs. All interpretation lives in the feature's `*Mapping.cs`:
  - `hvacStatus`: `"on"` → `On`, `"off"` → `Off`, anything else (including null) → `Unknown`. Never throw.
  - `internalTemperature` is **actually outside temperature** → exposed as `outsideTemperature`. Do not "fix" this mapping back; the evidence is in the contract doc.
  - Missing fields → `null` in the response.
- `IRenaultClient` returns Kamereon DTOs for queries and `Task` for commands, and throws `RenaultException` with an `ApiErrorCodes` value on failure.

## Logging

- journald via `UseSystemd()`. No file logging, no HTTP request logging middleware, no OpenTelemetry.
- **Every CLI call at `Information`:** operation (`hvac-status`, `hvac-start`, `hvac-stop`, `battery-status`), the temperature argument when present, duration, exit code, classified error code.
- Failures at `Warning`/`Error`, including stderr **after redaction**, truncated to 2 KB.
- Never log stdout. On a parse failure, log only its length and the first 200 characters after redaction.
- `LogRedactor` masks: VIN-like strings (`[A-HJ-NPR-Z0-9]{17}`), path segments after `/accounts/` and `/cars/`, and JWT-like tokens (`eyJ…`). It is unit-tested, test-first.

## Configuration

- `Renault:CliPath` is the only Renault setting. The CLI owns account, VIN, locale and auth — never add those to our config ([ADR 0002](../../docs/adr/0002-cli-owns-renault-config-and-auth.md)).
- Kestrel listens on `http://127.0.0.1:5080` in production (set by `ASPNETCORE_URLS` in the systemd unit). Never bind to `0.0.0.0`.
- `appsettings.{Environment}.local.json` (gitignored) is an optional per-developer override, e.g. a real `CliPath` in development.

## Build

- `openapi.json` is regenerated by every normal build and committed; `check.ps1` fails if the build changed it. Build-time generation runs the app, which is why `Program.cs` and the csproj have special cases for it (see the comments there).
- The SPA is built into `wwwroot` only on `dotnet publish` (or with `-p:BuildSpa=true`) by the `BuildSpa` target; no `.esproj`, no `SpaProxy` ([ADR 0006](../../docs/adr/0006-single-process-hosting-self-contained-deploy.md)).
- `dotnet test` runs on Microsoft.Testing.Platform (selected in `global.json`): `dotnet test --solution MyBetterRenault.slnx`.

## Tests (`tests/MyBetterRenault.Api.Tests`)

xUnit v3, plain `Assert` — no FluentAssertions, no Shouldly.

| Kind | What | Fake |
|---|---|---|
| Unit, test-first | `HvacStatusMapping`, `BatteryStatusMapping`, `CliErrorClassifier`, `LogRedactor`, request validation | fixtures from `tests/fixtures/` |
| Endpoint | routes, status codes, ProblemDetails shape and `code`, binding failures, 202s | `ApiFactory` with a fake `ICliProcessRunner` returning fixture stdout/stderr/exit codes |
| Process runner | timeout + process-tree kill, semaphore, queue bound, cancellation, stderr capture | `tests/FakeRenaultCli`, driven by environment variables (documented in its `Program.cs`) |

- `ApiFactory` runs the app in the `Testing` environment (no Development or local settings) and always overrides `Renault:CliPath`; no test may reach the real CLI.
- Test names describe behaviour (`Status_maps_unknown_hvac_value_to_unknown`), never contain real data.
