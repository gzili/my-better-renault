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
│        └─ IRenaultClient ─ HttpRenaultClient ─┬─ GigyaJwtProvider (JWT)       │
│                                               └─ CredentialFile (read-only)  │
│   renault-api CLI (Python, uv tool): login and settings only, run by hand    │
│     └─ writes ~/.credentials/renault-api.json in /var/lib/my-better-renault  │
└───────────────────────────────────┬──────────────────────────────────────────┘
                                    │ HTTPS
                                    ▼
                    Renault cloud (Gigya auth, Kamereon API) ──▶ car
```

Key properties:

- **Stateless backend.** No database, no cache, no background jobs. Every request maps to one Renault operation; the only state is the Gigya JWT held in memory ([ADR 0009](adr/0009-native-renault-client-cli-only-logs-in.md)).
- **Status reads run concurrently; commands queue among themselves.** Every operation has one 30 s operation timeout.
- **Network-level access control.** No app auth; Kestrel binds to localhost and only `tailscale serve` exposes it ([ADR 0003](adr/0003-network-level-access-control.md)).
- **The CLI owns login and Renault settings** (account, VIN, locale, login token). The app reads its credential file, `Renault:CredentialFile`, and never writes it ([ADR 0009](adr/0009-native-renault-client-cli-only-logs-in.md)).

## Backend components

| Component | Responsibility |
|---|---|
| `Features/Hvac`, `Features/Battery` | Endpoints, request validation, response records, Kamereon → response mapping |
| `IRenaultClient` | The seam to Renault. Queries return the Kamereon attributes as-is, without their envelope; commands return nothing. Throws `RenaultException(code)` |
| `HttpRenaultClient` | Kamereon requests per operation, strict reading of status responses, the command queue, the operation timeout, the retry after a rejected JWT, the operation log line |
| `GigyaJwtProvider` | Fetches the Gigya JWT, caches it in memory until shortly before it expires, one fetch at a time |
| `CredentialFile` | Reads the CLI's credential file, re-reading it whenever it changes |
| `RenaultErrorClassifier` | Kamereon HTTP status and `errorCode` → error code |
| `RenaultHealthCheck` | `/health`: the credential file, a Gigya JWT and the target, never Kamereon ([below](#health)) |
| `LogRedactor` | Masks VIN, account/car path segments and tokens before anything is logged |
| `ProblemDetailsSetup`, `RenaultExceptionHandler` | Map exceptions and binding failures to `ProblemDetails` with `code` |

## HTTP API

All routes under `/api` (except [`/health`](#health)). JSON is camelCase; enum values are camelCase strings.
`openapi.json` (generated at build) is the authoritative contract.

### `GET /api/hvac/status` → 200

Schema in `openapi.json`; behaviour pinned by `HvacStatusMappingTests` and
`HvacStatusEndpointTests`. What neither says:

- `lastUpdateTime` is Renault's event-driven timestamp, passed through: only compare it with other values of this same field ([why](renault-contract.md#when-the-car-reports)).
- `internalTemperature` is Renault's field, passed through under its name for now: [the cabin temperature at the last HVAC command](renault-contract.md#internaltemperature-the-cabin-sampled-on-hvac-commands). Renaming it is an [open product question](product.md#open-questions).
- `socThreshold`: battery % at or below which the car likely refuses HVAC.

### `POST /api/hvac/start`, `POST /api/hvac/stop` → 202 (no body)

Schema in `openapi.json`; behaviour pinned by `HvacCommandEndpointTests`. What neither says:

- `202` means Renault **accepted** the command, not that the car executed it; the frontend confirms by polling ([below](#command-confirmation)).
- The 18–25 range for `temperature` is our UI's choice; what Renault really accepts is an open probe.
- Commands are never cancelled by a client disconnect (a half-sent command is the worst outcome).

### `GET /api/battery/status` → 200

Schema in `openapi.json`; behaviour pinned by `BatteryStatusMappingTests` and
`BatteryStatusEndpointTests`. What neither says:

- `lastUpdateTime` is Renault's battery timestamp ([when it moves](renault-contract.md#when-the-car-reports)), passed through: only compare it with other values of this same field, never with HVAC's.
- Values are passed through unrounded; the view formats them.
- `chargeState` and `chargeTimeRemaining` never fail the read: Renault's charge fields degrade to `unknown` or a null remaining time ([why](renault-contract.md#parsing)).
- `chargeTimeRemaining` is the car's figure with the time it was reported, not an end time, so the frontend can later count it down or show an end time without an API change.

### `GET /api/battery/levels` → 200, `PUT /api/battery/levels` → 202 (no body)

The reserve level and the charge limit. Schema in `openapi.json`; behaviour pinned by
`BatteryLevelsMappingTests` and `BatteryLevelsEndpointTests`. What neither says:

- The `PUT` is a command like start and stop: it waits in the same queue, is never cancelled by a client disconnect, and its `202` means accepted, not applied.
- It always takes both levels, because Renault's request does. A client changing one sends the other as last read.
- Both levels go in steps of 5; `openapi.json` only has their ranges. Only the write is validated; the read passes on whatever the car has ([ranges](renault-contract.md#battery-levels)).
- `reserveLevel` and HVAC's `socThreshold` are separate values, [probably not linked](renault-contract.md#battery-levels).
- `lastUpdateTime` is there to confirm a change ([below](#command-confirmation)); only compare it with other values of this same field.

### Errors

Every error is RFC 9457 `ProblemDetails` with an extension member `code`. The frontend switches
on `code`, never on status or message. This table is the single source for the error contract;
the values are mirrored in `ApiErrorCodes.cs` and `api-error.ts`.

| `code` | HTTP | Raised when | Frontend behaviour |
|---|---|---|---|
| `renault_not_configured` | 503 | The credential file is missing, unreadable or not JSON, or lacks a setting other than the login token | **Block** the app (blocked screen pointing to `/health`); never retried |
| `auth_required` | 503 | The credential file has no login token, or Gigya rejects it (needs `renault-api login`) | **Block** the app with the SSH recovery hint; never retried |
| `busy` | 503 | A command waited longer than the command queue timeout for the previous one | Inline message; no retry |
| `rate_limited` | 429 | Kamereon reports its quota (`err.func.wired.overloaded`) | Inline message; no retry |
| `upstream_error` | 502 | Any other Gigya or Kamereon failure, a network failure, or a JWT rejected again right after a fresh fetch | Inline message; queries retry once |
| `unexpected_response` | 502 | A status read's 2xx breaks the contract ([parsing](renault-contract.md#parsing)) | Inline message; never retried (a contract break doesn't fix itself) |
| `upstream_timeout` | 504 | The operation (JWT fetch, request and retry) exceeded the operation timeout | Inline message; queries retry once |
| `validation` | 400 | Request failed binding or validation (validation failures carry the errors dictionary) | Inline (should not happen with our UI) |
| `not_found` | 404 | Unknown `/api` route | — |
| `internal` | 500 | Unhandled exception (no details leaked) | Inline generic error |

Statuses only a frontend bug can cause (405 wrong method, 415 non-JSON body) carry no `code`.

Which Renault responses map to which code: [renault-contract.md](renault-contract.md#errors). A
Kamereon rejection of the JWT is retried once, invisibly, with a freshly fetched one.

## `/health`

For `deploy.ps1`'s smoke check, for agents, and for the user when the app is blocked. ASP.NET
Core health checks, outside `/api` and `openapi.json`: the SPA never calls it. Behaviour pinned by
`HealthEndpointTests`.

- **It never calls Kamereon**, so it never reaches the car and anyone may call it at any time. It
  reads the credential file and gets a Gigya JWT through the shared provider, which costs nothing
  while one is cached. A file-only check would miss the likeliest post-deploy failure, a rejected
  login token ([ADR 0009](adr/0009-native-renault-client-cli-only-logs-in.md#health-endpoint)).
- **Unhealthy (503)** is the app's own problem, fixed on the Pi: `renault_not_configured` or
  `auth_required`. **Degraded (200)** is Gigya unreachable, timing out or failing otherwise:
  Renault's problem, which must not fail a deploy.
- **`target`** is `simulated` when both root URLs in the credential file are loopback (the
  simulator, [ADR 0010](adr/0010-development-runs-against-a-simulated-renault.md)), otherwise
  `real`; `null` when the file can't be read.
- **`reason`** is the same message the journal gets: it names keys and the file's path, never
  values. `code` is an [error code](#errors).

## Request flows

### Status

1. SPA `GET /api/hvac/status`.
2. Endpoint → `IRenaultClient.GetHvacStatusAsync(RequestAborted)`.
3. The client reads the credential file (if it changed), gets a JWT (cached, or fetched from Gigya), and sends one Kamereon `GET`. The operation timeout covers all of it (`upstream_timeout`); a client disconnect cancels it. Status reads never wait for each other.
4. 2xx → strictly read `data.attributes` (else `unexpected_response`) → mapping → 200. Kamereon rejects the JWT → drop it, fetch a new one, retry once. Anything else → classify → ProblemDetails.

### Commands

Same as status, but commands wait in the command queue (one at a time, else `busy`), ignore
client disconnect (they run to completion or timeout), and return `202 Accepted` with no body
once Kamereon answers 2xx. A `202` means *Renault accepted the command*, not that the car
executed it.

## Command confirmation

The backend never waits for the car. The frontend confirms by polling the command's status: HVAC
status for start and stop, the battery levels for a save. The cycle is the same for both (climate
shown):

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
         both end states: invalidate battery status once (climate only)
```

The transitions are pinned by
[`command-machine.test.ts`](../src/web/src/commands/command-machine.test.ts), the polling
loop by [`use-command.test.tsx`](../src/web/src/commands/use-command.test.tsx).
Why it works this way:

- **Baseline plus target values** (the on/off state, or both levels). Renault's timestamp moves forward on any reported change, so "timestamp advanced" alone is not enough. Comparing two Renault timestamps of the same endpoint avoids clock skew with the Pi.
- **Cadence: each poll starts 5 s after the previous response**, the command's own `202` included. Renault's status request is the last and shortest step of a call (~0.2 s); what makes a call slow is usually the JWT fetch or a new TLS connection before it. So the response marks when Renault was last asked, and shortening the wait after a slow call would gain almost nothing.
- **Any successful status fetch counts**, including the refresh FAB's, both as a confirmation sample and for clearing a resting phase (fresh data makes its message obsolete).
- **Blocking errors drop the command's outcome** (the blocked screen does not say a command was accepted): that needs the login or the credential file to break within 60 s of a successful call, and Reload then shows the real status.
- **Commands of different kinds are independent:** climate can start while a levels save waits for the car, each with its own polling. Making one wait for the other would block the main use case for up to a minute. Untested on the real car; a lost command would show as unconfirmed.
- **The levels share climate's 60 s window:** the first poll already confirms them ([contract](renault-contract.md#observed-behaviour)). Too short only costs a warning that a refresh clears.
- Polling stops when the app is closed; reopening simply loads the real status.

## Frontend data fetching

Every fetch is a Renault request, and one never gets anything newer than the [car's last report](renault-contract.md#where-status-data-comes-from), so TanStack Query's automatic
refetching is switched off globally (`app/query-client.ts`) and data only moves on explicit
triggers.

**Fetch triggers — the complete list** (adding one requires asking the user):

1. Page load: HVAC status and battery status (no ordering; they run in parallel).
2. The refresh FAB: every query on screen (battery levels only while their card is open), with `cancelRefetch: false` so a tap during confirmation joins the in-flight poll instead of aborting it (an aborted request wastes the Renault request the backend already sent).
3. Confirmation polling: only the status that confirms the command (HVAC status or battery levels).
4. End of a climate command (`confirmed` or `unconfirmed`): battery status invalidated once. Not after a levels save: it doesn't change the battery level.
5. Retry on a section whose first load failed: refetches that section's query only.
6. Opening the battery levels card: the first time, or when their last fetch failed. Not on page load, because the levels are rarely looked at; otherwise reopening shows the loaded ones.

Accepted trade-offs: a page left open shows old data until refreshed ("checked X ago" makes this
visible); a refresh during confirmation may delay one poll by a Renault call.

## Cross-feature dependency

The HVAC action button reads the battery query (for the low-battery warning in the Start drawer) and
invalidates it at the end of a command. Battery never reads HVAC. Battery errors never affect the
climate UI — the warning is simply not shown.

## Logging

journald via `UseSystemd()`. Every Renault operation is logged once, at `Information`, or `Warning` if
it failed (durations, attempts, Kamereon's status and `errorCode`, our error code and the reason,
the redacted request and response bodies), and every Gigya JWT fetch once. A JWT rejection that is
retried adds its own `Warning`. URLs, headers, Gigya bodies and credential-file values are never logged.
Details in the [backend AGENTS.md](../src/MyBetterRenault.Api/AGENTS.md#logging).

## Security model

- The only security boundary is the network: Kestrel listens on `127.0.0.1` only; `tailscale serve` (later possibly a Cloudflare Tunnel with Cloudflare Access) is the only way in.
- Anyone who can reach the URL can start/stop HVAC and see the car's status. That is accepted for a single-user tailnet.
- Secrets: the CLI's credential file, with the long-lived login token, lives in the service user's home (`/var/lib/my-better-renault`, mode 700). The app reads it and holds the short-lived JWT in memory only; it never sees the Renault password.
- Logs are redacted before writing because they are likely to be pasted into agent chats.
