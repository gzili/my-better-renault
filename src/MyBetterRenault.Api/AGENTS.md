# Backend — AGENTS.md

Scoped rules for `src/MyBetterRenault.Api` and `tests/`. The root [AGENTS.md](../../AGENTS.md)
always applies too. Behaviour is specified in [docs/architecture.md](../../docs/architecture.md)
and [docs/renault-cli-contract.md](../../docs/renault-cli-contract.md).

## Layout (vertical slices)

```
src/MyBetterRenault.Api/
├─ Program.cs                       composition root only: services, middleware, endpoint mapping
├─ openapi.json                     GENERATED at build — never edit, always commit
├─ Features/
│  ├─ Hvac/
│  │  ├─ HvacEndpoints.cs           MapGroup("/api/hvac"): GET status, POST start, POST stop
│  │  ├─ StartHvacRequest.cs        Data Annotations validation
│  │  ├─ HvacStatusResponse.cs      public response record
│  │  └─ HvacStatusMapping.cs       Kamereon DTO → response (rename, tolerant enum, nulls)
│  └─ Battery/
│     ├─ BatteryEndpoints.cs        MapGroup("/api/battery"): GET status
│     ├─ BatteryStatusResponse.cs
│     └─ BatteryStatusMapping.cs
└─ Infrastructure/
   ├─ Renault/
   │  ├─ IRenaultClient.cs          the seam: returns Kamereon DTOs as-is
   │  ├─ CliRenaultClient.cs        implementation over the renault-api CLI
   │  ├─ RenaultOptions.cs          Renault:CliPath, validated on start
   │  ├─ Kamereon/                  wire-format records (envelope + attributes)
   │  └─ Cli/
   │     ├─ ICliProcessRunner.cs    RunAsync(args, ct) → CliResult(exitCode, stdout, stderr, duration)
   │     ├─ ProcessCliRunner.cs     the only class that starts processes
   │     ├─ CliErrorClassifier.cs   exit code + stderr → error code
   │     └─ LogRedactor.cs
   └─ Errors/
      ├─ ApiErrorCodes.cs           string constants: the stable `code` values
      ├─ RenaultException.cs        carries an error code; thrown by the Renault client
      └─ ProblemDetailsSetup.cs     exception → ProblemDetails mapping, binding failures → validation
```

- A new feature gets a folder under `Features/`. Anything that knows Renault exists lives in
  `Infrastructure/Renault/`. Nothing else talks to the CLI.
- No Domain/Application/Infrastructure layer projects, no repositories, no MediatR-style handlers.

## Endpoints

- Minimal APIs with `MapGroup`, `TypedResults`, and explicit `.Produces…`/`.ProducesProblem` metadata so `openapi.json` is accurate.
- Request validation: `builder.Services.AddValidation()` + Data Annotations on request records (e.g. `[Range(18, 25)]` on an `int`). A JSON body that fails to bind (e.g. `21.5` for an `int`, malformed JSON, missing body) must also produce our `validation` ProblemDetails — not ASP.NET's default 400 shape.
- Commands (`start`, `stop`) return `202 Accepted` with no body once the CLI call succeeds.
- **Never return Kamereon types from an endpoint.** Map to the feature's response record.
- JSON: camelCase properties; enums as camelCase strings (`JsonStringEnumConverter` registered once, globally).
- Our API says `stop`; the CLI says `cancel`. Translate in `CliRenaultClient`.
- `/api/*` routes that don't exist return 404 ProblemDetails (`not_found`) — the SPA fallback must not swallow them (map the fallback only for non-`/api` paths).

## Error contract

Every error response is RFC 9457 `ProblemDetails` with an extension member `code` taken from
`ApiErrorCodes`. The frontend switches on `code`, never on status or message.

| `code` | HTTP | Raised when |
|---|---|---|
| `cli_unavailable` | 503 | CLI binary missing/not executable, or crashes before talking to Renault |
| `auth_required` | 503 | CLI reports not logged in / token expired |
| `busy` | 503 | Waited longer than the queue bound for the CLI semaphore |
| `rate_limited` | 429 | Renault rate-limited the request |
| `upstream_error` | 502 | Any other CLI/Renault failure, including unparseable output |
| `upstream_timeout` | 504 | CLI call exceeded the hard timeout and was killed |
| `validation` | 400 | Request failed binding or validation (include the errors dictionary) |
| `not_found` | 404 | Unknown `/api` route |
| `internal` | 500 | Unhandled exception (no details leaked) |

Classification of `auth_required` and `rate_limited` from stderr is **not yet specified** — it
will come from captured error fixtures (roadmap M1). Until then, any non-zero exit maps to
`upstream_error`, and a missing executable maps to `cli_unavailable`.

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

- `builder.Host.UseSystemd()` (journald-friendly levels; `Type=notify` readiness). No file logging, no HTTP request logging middleware, no OpenTelemetry.
- **Every CLI call at `Information`:** operation (`hvac-status`, `hvac-start`, `hvac-stop`, `battery-status`), the temperature argument when present, duration, exit code, classified error code.
- Failures at `Warning`/`Error`, including stderr **after redaction**, truncated to 2 KB.
- Never log stdout. On a parse failure, log only its length and the first 200 characters after redaction.
- `LogRedactor` masks: VIN-like strings (`[A-HJ-NPR-Z0-9]{17}`), path segments after `/accounts/` and `/cars/`, and JWT-like tokens (`eyJ…`). It is unit-tested, test-first.

## Configuration

- `Renault:CliPath` (required, validated with `ValidateOnStart`). The CLI owns account, VIN, locale and auth — never add those to our config.
- Kestrel listens on `http://127.0.0.1:5080` in production (set by `ASPNETCORE_URLS` in the systemd unit). Never bind to `0.0.0.0`.
- Workstation GC (`<ServerGarbageCollector>false</ServerGarbageCollector>`).

## SPA hosting

- `MapStaticAssets()` + fallback to `index.html` for non-`/api` paths (`MapApiNotFoundFallback` maps `/api/{**path}` first).
- The publish build runs `pnpm install --frozen-lockfile` and `pnpm build` in `src/web` via the `BuildSpa` MSBuild target and copies `dist/` into `wwwroot` (gitignored) before static web assets are discovered. It runs on `dotnet publish`, or on any build with `-p:BuildSpa=true`. No `.esproj`, no `SpaProxy`.
- In development the SPA runs on the Vite dev server, which proxies `/api` to Kestrel.

## OpenAPI

- `Microsoft.AspNetCore.OpenApi` + `Microsoft.Extensions.ApiDescription.Server` write `src/MyBetterRenault.Api/openapi.json` on build. It is committed; the backend check fails if the build changes it (`git diff --exit-code`).

## Project settings

- `Directory.Build.props`: `Nullable` enable, `TreatWarningsAsErrors`, `AnalysisLevel` `latest-recommended`, `ImplicitUsings` enable.
- `Directory.Packages.props`: central package management; versions only there.
- `global.json` pins the .NET 10 SDK and selects Microsoft.Testing.Platform for `dotnet test` (xUnit v3): run tests with `dotnet test --solution MyBetterRenault.slnx`.
- `InvariantGlobalization` is on (no culture-specific formatting; no libicu needed on the Pi).
- `appsettings.{Environment}.local.json` (gitignored) is loaded as an optional per-developer override.
- Build-time OpenAPI generation starts the app: `Program.cs` skips `ValidateOnStart` when the entry assembly is `GetDocument.Insider`, and generation is off for RID-specific builds (`-r linux-arm` cannot run here). Generation happens in the normal build that `check.ps1` runs; the check fails if it changed `openapi.json`.
- `ApiFactory` (tests) uses the `Testing` environment, so no Development or local settings files apply.

## Tests (`tests/MyBetterRenault.Api.Tests`)

xUnit v3, plain `Assert` — no FluentAssertions, no Shouldly.

| Kind | What | Fake |
|---|---|---|
| Unit, test-first | `HvacStatusMapping`, `BatteryStatusMapping`, `CliErrorClassifier`, `LogRedactor`, request validation | fixtures from `tests/fixtures/` |
| Endpoint | routes, status codes, ProblemDetails shape and `code`, binding failures, 202s | `WebApplicationFactory` with a fake `ICliProcessRunner` returning fixture stdout/stderr/exit codes |
| Process runner | timeout + process-tree kill, semaphore, queue bound, cancellation, stderr capture | `tests/FakeRenaultCli` console project, driven by arguments/environment variables |

- The test host always overrides `Renault:CliPath`; no test may reach the real CLI.
- Test names describe behaviour (`Status_maps_unknown_hvac_value_to_unknown`), never contain real data.
