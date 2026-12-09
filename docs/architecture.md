# Architecture

## Overview

```
┌──────────── phone (browser / installed PWA) ────────────┐
│ React SPA: TanStack Query, openapi-fetch                 │
└───────────────┬──────────────────────────────────────────┘
                │ HTTPS  https://<machine>.<tailnet>.ts.net
                ▼
┌──────────── Raspberry Pi 3B+ (DietPi, 32-bit) ───────────────────────────────┐
│ tailscale serve ──▶ 127.0.0.1:5080                                           │
│   ASP.NET Core (self-contained, systemd, user my-better-renault)             │
│   ├─ static SPA (wwwroot) + index.html fallback                              │
│   └─ /api/hvac/*, /api/battery/*                                             │
│        └─ IRenaultClient ─ CliRenaultClient ─ ProcessCliRunner (1 at a time) │
│                                   │ spawns                                   │
│                                   ▼                                          │
│                    renault-api --json …  (Python 3.13, uv tool)              │
│                    token store in /var/lib/my-better-renault                 │
└───────────────────────────────────┬──────────────────────────────────────────┘
                                    ▼
                    Renault cloud (Gigya auth, Kamereon API) ──▶ car
```

Key properties:

- **Stateless backend.** No database, no cache, no background jobs. Every request maps to one CLI call.
- **One CLI process at a time**, 30 s hard timeout each (~2.8 s typical on the Pi, of which ~2.2 s is Python start-up).
- **Network-level access control.** No app auth; Kestrel binds to localhost and only `tailscale serve` exposes it ([ADR 0003](adr/0003-network-level-access-control.md)).
- **The CLI owns all Renault configuration** (account, VIN, locale, token) ([ADR 0002](adr/0002-cli-owns-renault-config-and-auth.md)).

## Backend components

| Component | Responsibility |
|---|---|
| `Features/Hvac`, `Features/Battery` | Endpoints, request validation, response records, Kamereon → response mapping |
| `IRenaultClient` | The seam to Renault. Queries return the unwrapped Kamereon attributes (`data.attributes`) as-is; commands return nothing. Throws `RenaultException(code)` |
| `CliRenaultClient` | Builds CLI arguments per operation, runs them, classifies errors, deserializes stdout into Kamereon DTOs |
| `ProcessCliRunner` | Starts the process; semaphore, queue bound, timeout, process-tree kill, cancellation |
| `CliErrorClassifier` | Exit code + stderr → error code |
| `LogRedactor` | Masks VIN, account/car path segments and tokens before anything is logged |
| `ProblemDetailsSetup`, `RenaultExceptionHandler` | Map exceptions and binding failures to `ProblemDetails` with `code` |

A future `HttpRenaultClient` (native .NET port, see roadmap) would implement the same
`IRenaultClient` and reuse the same Kamereon DTOs, because both transports receive identical
Kamereon JSON ([ADR 0001](adr/0001-integrate-via-renault-api-cli.md)).

## HTTP API

All routes under `/api`. JSON is camelCase; enum values are camelCase strings.
`openapi.json` (generated at build) is the authoritative contract.

### `GET /api/hvac/status` → 200

Schema in `openapi.json`; behaviour pinned by `HvacStatusMappingTests` and
`HvacStatusEndpointTests`. What neither says:

- `lastUpdateTime` is Renault's change-driven timestamp, passed through: only compare it with other values of this same field ([why](renault-cli-contract.md#lastupdatetime-is-change-driven)).
- `outsideTemperature` comes from Renault's misnamed `internalTemperature`.
- `socThreshold`: battery % at or below which the car likely refuses HVAC.

### `POST /api/hvac/start`, `POST /api/hvac/stop` → 202 (no body)

Schema in `openapi.json`; behaviour pinned by `HvacCommandEndpointTests`. What neither says:

- `202` means Renault **accepted** the command, not that the car executed it; the frontend confirms by polling ([below](#command-confirmation)).
- The 18–25 range for `temperature` is our UI's choice; what Renault really accepts is an open M1 probe.
- Commands are never cancelled by a client disconnect (a half-sent command is the worst outcome).

### `GET /api/battery/status` → 200

Schema in `openapi.json`; behaviour pinned by `BatteryStatusMappingTests` and
`BatteryStatusEndpointTests`. What neither says:

- `lastUpdateTime` is Renault's change-driven battery timestamp, passed through: only compare it with other values of this same field, never with HVAC's.
- Values are passed through unrounded; the view formats them.

### Errors

Every error is RFC 9457 `ProblemDetails` with an extension member `code`. The frontend switches
on `code`, never on status or message. This table is the single source for the error contract;
the values are mirrored in `ApiErrorCodes.cs` and `api-error.ts`.

| `code` | HTTP | Raised when | Frontend behaviour |
|---|---|---|---|
| `cli_unavailable` | 503 | CLI binary missing/not executable, or crashes before talking to Renault | **Block** the app (blocked screen); never retried |
| `auth_required` | 503 | CLI reports not logged in / token expired | **Block** the app with the SSH recovery hint; never retried |
| `busy` | 503 | Waited longer than the queue bound for the CLI semaphore | Inline message; no retry |
| `rate_limited` | 429 | Renault rate-limited the request | Inline message; no retry |
| `upstream_error` | 502 | The CLI exited non-zero (any failure not classified above) | Inline message; queries retry once |
| `unexpected_response` | 502 | The CLI exited 0 but its output breaks the contract ([parsing](renault-cli-contract.md#parsing)) | Inline message; never retried (a contract break doesn't fix itself) |
| `upstream_timeout` | 504 | CLI call exceeded the hard timeout and was killed | Inline message; queries retry once |
| `validation` | 400 | Request failed binding or validation (validation failures carry the errors dictionary) | Inline (should not happen with our UI) |
| `not_found` | 404 | Unknown `/api` route | — |
| `internal` | 500 | Unhandled exception (no details leaked) | Inline generic error |

Statuses only a frontend bug can cause (405 wrong method, 415 non-JSON body) carry no `code`.

How stderr maps to `auth_required`/`rate_limited` is pending captured error fixtures (roadmap M1).
Until then, any non-zero exit maps to `upstream_error`, and a missing executable to `cli_unavailable`.

## Request flows

### Status

1. SPA `GET /api/hvac/status`.
2. Endpoint → `IRenaultClient.GetHvacStatusAsync(RequestAborted)`.
3. Runner waits for the semaphore (≤ 30 s, else `busy`), spawns `renault-api --json http get "<hvac-status path>"`, kills it after 30 s (`upstream_timeout`) or if the client disconnects.
4. Exit 0 → strictly deserialize `KamereonResponse<HvacStatusAttributes>` (else `unexpected_response`) → mapping → 200. Non-zero → classify → ProblemDetails.

### Commands

Same as status, but commands ignore client disconnect (they run to completion or timeout) and
return `202 Accepted` with no body once the CLI exits 0. A `202` means *Renault accepted the
command*, not that the car executed it.

## Command confirmation

The backend never waits for the car. The frontend confirms by polling status.

```
            tap Start/Stop in drawer
                     │ baseline := current lastUpdateTime, target := on/off
                     ▼
               ┌──────────┐  error (non-blocking)   ┌───────────────────────────┐
               │ sending  │────────────────────────▶│ previous state + error msg │
               └────┬─────┘                         └───────────────────────────┘
                    │ 202
                    ▼
               ┌────────────┐  every poll: wait 5 s after the previous poll settles,
               │ confirming │  then GET /api/hvac/status
               └────┬───────┘
     lastUpdateTime > baseline         60 s since the 202 without a match
     AND state == target                         │
                    │                            ▼
                    ▼                      ┌─────────────┐
               ┌───────────┐               │ unconfirmed │  shows last reported state + warning
               │ confirmed │               └─────────────┘
               └───────────┘
         both end states: invalidate battery status once
```

The transitions are pinned by
[`command-machine.test.ts`](../src/web/src/features/hvac/command-machine.test.ts), the polling
loop by [`use-hvac-command.test.tsx`](../src/web/src/features/hvac/use-hvac-command.test.tsx).
Why it works this way:

- **Baseline plus target state.** Renault's timestamp moves forward on any reported change, so "timestamp advanced" alone is not enough. Comparing two Renault timestamps of the same endpoint avoids clock skew with the Pi.
- **Cadence: a 5 s period from one call's start to the next, but never less than 2.5 s after a response.** Most of a CLI call is local (Python start-up, sometimes a token refresh or a cold disk cache); Renault is asked at its end. The period keeps Renault requests ~5 s apart on any machine (the Pi, the dev machine with the real CLI, a future native client), so ~12 polls per window. The floor counts from the response, i.e. from Renault's last answer, so a slow call never bunches the next request onto it; it is sized to the Pi's ~2.5 s calls so that spacing stays ~5 s there too. No catch-up: a slow call just costs a poll. The command's own call counts as the first "previous call".
- **Any successful status fetch counts**, including the refresh FAB's, both as a confirmation sample and for clearing a resting phase (fresh data makes its message obsolete).
- **Blocking errors drop the command's outcome** (the blocked screen does not say a command was accepted): that needs the token or the install to break within 60 s of a successful call, and Reload then shows the real status.
- Polling stops when the app is closed; reopening simply loads the real status.

## Frontend data fetching

Every fetch costs a ~2.8 s CLI call and a Renault request, so TanStack Query's automatic
refetching is switched off globally (`app/query-client.ts`) and data only moves on explicit
triggers.

**Fetch triggers — the complete list** (adding one requires asking the user):

1. Page load: HVAC status and battery status (no ordering; the backend serialises them).
2. The refresh FAB: both queries, with `cancelRefetch: false` so a tap during confirmation joins the in-flight poll instead of aborting it (an aborted request makes the backend kill that CLI process).
3. Confirmation polling (HVAC status only).
4. End of a command (`confirmed` or `unconfirmed`): battery status invalidated once.
5. Retry on a section whose first load failed: refetches that section's query only.

Accepted trade-offs: a page left open shows old data until refreshed ("checked X ago" makes this
visible); a refresh during confirmation may delay one poll by a CLI call.

## Cross-feature dependency

The HVAC control reads the battery query (for the low-battery warning in the Start drawer) and
invalidates it at the end of a command. Battery never reads HVAC. Battery errors never affect the
HVAC control — the warning is simply not shown.

## Logging

journald via `UseSystemd()`. Every CLI call is logged at `Information` (operation, temperature
argument, duration, exit code, error code, and a query's redacted Kamereon attributes). Failures
include redacted, truncated stderr. The rest of stdout is never logged. Details in the
[backend AGENTS.md](../src/MyBetterRenault.Api/AGENTS.md#logging).

## Security model

- The only security boundary is the network: Kestrel listens on `127.0.0.1` only; `tailscale serve` (later possibly a Cloudflare Tunnel with Cloudflare Access) is the only way in.
- Anyone who can reach the URL can start/stop HVAC and see the car's status. That is accepted for a single-user tailnet.
- Secrets: the CLI's token store lives in the service user's home (`/var/lib/my-better-renault`, mode 700). The app never sees the Renault password and holds no secrets itself.
- Logs are redacted before writing because they are likely to be pasted into agent chats.
