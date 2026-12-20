# 0009 — Native .NET Renault client; the CLI only logs in

- **Status:** Accepted
- **Date:** 2026-12-11
- **Supersedes:** [0001](0001-integrate-via-renault-api-cli.md), [0002](0002-cli-owns-renault-config-and-auth.md)

## Context

The app reaches Renault by running the `renault-api` CLI once per request, one process at a time
(ADR 0001), and the CLI owns all Renault configuration and authentication (ADR 0002). In daily use
a call now spends 3.5–4 s in the CLI instead of the ~2.8 s first measured. The home page's two
status reads are serialized behind the process semaphore, so a load or refresh takes 7–8 s.

Most of that time is local: Python start-up, plus a Gigya JWT fetch whenever the JWT cached in the
CLI's credential file is older than its 15 minutes, which is nearly every first load. The requests
themselves are simple:

- **Gigya** `accounts.getJWT` turns the long-lived login token into a short-lived JWT. The
  requested `expiration=900` is honoured (observed: `exp − iat` = 900).
- **Kamereon** is plain HTTPS with an API key and that JWT in headers, returning the same JSON the
  CLI prints.

renault-api serializes only JWT fetches and runs Kamereon requests concurrently. The one-process
rule exists because of the CLI: every process rewrites the credential file (non-atomic,
truncating `open("w")`) when it stores a fresh JWT, and the Pi has 1 GB of RAM.

Login is the hard part of authentication: password, email two-factor challenge, remembered-device
IDs. Locale, account and VIN selection are one-time interactive steps. The CLI does all of these
well and stores the result in `~/.credentials/renault-api.json`. On every run it also writes the
locale's Gigya and Kamereon root URLs and API keys and the `country` into that file. It saves the
account ID and VIN only if the user answers yes to its "save?" prompt (default no) or runs
`renault-api settings`.

## Decision

**The backend talks to Gigya and Kamereon over `HttpClient`; the CLI is only the login tool.**

### Scope

- `HttpRenaultClient` implements `IRenaultClient` for all four operations (HVAC status, battery
  status, HVAC start, HVAC stop) and replaces `CliRenaultClient` and the process runner. Feature
  slices are unchanged: queries still return the Kamereon attributes (Renault's wire format,
  identical to what the CLI printed), and slices map them to public responses.
- **The CLI owns login and selection.** The user runs `renault-api login` (including two-factor)
  and the locale, account and VIN settings once, as the service user, over SSH. The CLI stays
  installed and version-pinned on the Pi for that purpose only; the app never runs it.

### Configuration: the CLI's credential file, read-only

- The file's location is the app's only Renault setting, `Renault:CredentialFile` (required, no
  default), replacing `Renault:CliPath`. No default on purpose: a dev machine must never silently
  pick up a real file from the user's home.
- The app reads `gigya-root-url`, `gigya-api-key`, `kamereon-root-url`, `kamereon-api-key`,
  `country`, `gigya_login_token`, `accound-id` (the CLI's misspelling) and `vin`, ignores every
  other key, including the CLI's own `gigya_jwt`, and **never writes the file**.
- **Change detection on every use:** before using its snapshot, the app compares the file's last
  write time and length with the snapshot's and reads it again if either differs. A re-login or a
  settings fix takes effect on the next call, with no restart and no rejected round trip first.
- Failed reads are never cached; the next call tries again. A changed login token drops the cached
  JWT.
- Torn reads (the app reading while the CLI truncates and rewrites the file) get no special
  handling: rare, and they cost one blocked screen that Reload clears.

### Error codes

`cli_unavailable` is replaced, because the two remaining failures need different fixes:

- **`auth_required`:** the login token is missing, or Gigya rejects it (`errorCode` 403005 or
  403013, whatever the HTTP status). The fix is `renault-api login`.
- **`renault_not_configured`:** the file is missing or unreadable, isn't JSON, or lacks any other
  required key. The fix is in the logs or `/health`: a wrong path, the wrong user's home, unsaved
  settings, or a CLI upgrade that changed what it stores, which needs a code change.

Classification, in order. Rules exist only for observed responses: our own captures, or
renault-api's fixtures.

- Any other Gigya `errorCode` ≠ 0, or a non-JSON Gigya response → `upstream_error`.
- Kamereon `err.func.wired.unauthorized` on a non-2xx → drop the JWT, fetch a new one, retry once (below).
  Rejected again with a fresh JWT → `upstream_error`: Gigya just accepted the token, so re-login
  is not the obvious fix, and a blocking code would trap a transient glitch.
- Kamereon `err.func.wired.overloaded` on a non-2xx → `rate_limited`.
- Any other non-2xx (including non-JSON bodies such as an HTML 502) and network failures →
  `upstream_error`.
- The operation timeout exceeded → `upstream_timeout`.
- A read's 2xx without a Kamereon envelope, or with attributes that fail strict reading →
  `unexpected_response`. A command's 2xx is success; its body is logged, not parsed.

Rules key on the Kamereon `errorCode`, not the HTTP status. renault-api checks the code first, and
no source records the statuses that come with these codes.

### JWT

- Fetched with `accounts.getJWT` (`expiration=900`) and held in memory only.
- Its lifetime is the token's `exp − iat`, measured from the fetch on the app's monotonic clock
  (`TimeProvider`), and it is treated as stale 60 s early. Both claims come from Gigya's clock, so
  skew between Gigya and the Pi cancels out, and the Pi's clock jumping at boot doesn't matter. A
  token without `iat` or `exp` is a failed fetch (`upstream_error`).
- Fetching is single-flight. Concurrent callers await one shared fetch, which no single caller's
  cancellation aborts.
- `Invalidate(jwt)` drops the cached JWT only if it is still the rejected one, so two concurrent
  401s cause one fetch.
- **The 401 retry** happens once, for reads and commands alike. A request rejected by the auth
  check never reached the car adapter, so retrying a command cannot send it twice. No other
  failure is retried in the backend; for a command, it may have reached the car.

### Concurrency and limits

- Status reads run concurrently with no queue.
- Commands go through one command queue among themselves; waiting longer than 30 s → `busy`. A start and a
  stop never race.
- Each operation gets **one 30 s operation timeout**, covering the JWT fetch, the request and the retry →
  `upstream_timeout`. `HttpClient.Timeout` is infinite, so the operation timeout is the only timeout.
- Status reads cancel with the HTTP request. Commands never cancel: a half-sent command is the
  worst outcome.
- No rate cap, status caching or request coalescing in the backend. The frontend's closed list of
  fetch triggers and its polling cadence set the request rate.

### HTTP clients and endpoints

- Two named `HttpClient`s, `Gigya` and `Kamereon`, each created only by its one consumer.
  - The login token and Gigya API key can be sent only on the `Gigya` client, the JWT and
    Kamereon API key only on the `Kamereon` client.
  - Their protocols differ: Gigya is a form-encoded POST with errors inside the body, Kamereon is
    JSON:API with HTTP statuses.
- There is one path constant per endpoint, because API versions differ per endpoint.
- Stop is a POST to the `hvac-start` action endpoint with `"action": "stop"`. That is what
  renault-api (pinned 0.6.3) sends for this car's model `R5E1VE`, verified in M9. It is
  hard-coded: there is one car, so there is no model-code lookup.
- Start sends `targetTemperature` as an integer, like the CLI.
- Our HTTP API keeps product language (`stop`).

### Logging

- `IHttpClientFactory`'s request loggers are removed from both clients: Renault URLs contain the
  account ID and VIN, and headers carry the API key and JWT.
- **One line per operation, `Information` or, if it failed, `Warning`:**
  - the operation;
  - total, JWT and Kamereon durations;
  - the number of attempts;
  - Kamereon's HTTP status and `errorCode`;
  - our error code and the redacted reason;
  - the request body if there is one, redacted;
  - the last response body, success or error, redacted and truncated.

  The request body replaces the old `temperature` field, so each operation logs exactly its own
  arguments.
- **One line per Gigya JWT fetch:** duration, outcome, and the granted lifetime.
- **A separate `Warning` for a JWT rejection that is retried:** the redacted, truncated Kamereon
  error body, which the operation line has no room for. Gigya bodies are never
  logged, because success bodies are the token; Gigya's `errorCode` and `errorDetails` are logged
  as fields instead.
- **Never logged:** URLs, headers, the credential file's values, the login token, the JWT. A test
  enforces this across every log category during a full JWT fetch, 401 and retry sequence.

### Health endpoint

`/health` (ASP.NET Core health checks, outside `/api`) runs three steps:

1. Checks the credential file.
2. Gets a JWT through the shared provider: free if one is cached, at most one Gigya call per
   lifetime otherwise.
3. Reports whether the Renault URLs are loopback (the simulator, ADR 0010) or real.

It never calls Kamereon, so nothing reaches the car, and agents may call it.

- `renault_not_configured` and `auth_required` make it Unhealthy.
- A Gigya outage makes it Degraded, so a Renault outage doesn't fail a deploy.

The deploy smoke check uses it, so a deploy that cannot authenticate fails visibly.

### Fixtures

Fixtures are HTTP responses. Each body has a mandatory `.meta.json`:

- the source: our car, or upstream renault-api;
- the HTTP status: `null` for upstream fixtures, which record none, so whoever serves them picks a
  status visibly;
- the capture date and tool, or the upstream version and path.

renault-api's own fixtures are allowed, marked as upstream and kept apart from ours. That project
is the one we build on, and its fixtures were observed by someone. Invented values remain
forbidden. A test enforces the meta format.

## Alternatives considered

- **Keep the CLI, tune it.** A slimmer Python shim saves ~0.3 s (measured); a long-running Python
  sidecar removes start-up but adds a second service, a protocol and supervision. Neither fixes
  serialized reads cheaply.
- **Native reads, CLI commands.** Commands are rare, and the CLI's command path is the verified
  one. Rejected: two transports with two error classifiers, the Python call path stays, and the
  CLI's stop adds a vehicle-details round trip for a lookup we can hard-code. A CLI fallback for
  native commands was rejected too: falling back after an ambiguous failure could send a command
  twice.
- **Native login too (password, two-factor, device IDs).** Removes Python entirely, but the
  password or a two-factor flow would need a home in the app. Login is rare and the CLI does it
  well.
- **Non-secret settings in the app's configuration, only the token from the CLI's file.** The same
  values in two places that can drift apart, while the CLI already refreshes them on every run.
- **An app-owned copy of the login token.** Every re-login would need a manual copy, and
  forgetting it fails silently until the token expires.
- **Hard-code Renault URLs and API keys in the app.** They are public constants in renault-api, but
  the CLI's file already holds them per locale. Keeping one source means a CLI upgrade, not an app
  change, handles a key rotation.
- **Write the fetched JWT back to the credential file** to share it with the CLI. Saves an
  occasional Gigya call for manual CLI use, but reintroduces the write race with the CLI's own
  non-atomic writes.
- **Re-read the file only after Gigya rejects the token.** Misses settings fixes, which Gigya never
  rejects, and costs a failed round trip after a re-login, if the old token is even revoked.
- **`FileSystemWatcher`.** Same freshness as checking on use, but multiple events per write, uneven
  filesystem support, and disposal to manage.
- **Retry a torn read after a short delay.** Too unlikely to justify the code.
- **One blocking code for every credential problem.** Simpler, but "run login" and "check the
  configuration, maybe change code" are different fixes.
- **Assume the requested 900 s JWT lifetime.** It is honoured today, but `exp − iat` costs a few
  lines and stays correct if Gigya grants less.
- **Key the 401 retry on the HTTP status.** No observed status backs it, and renault-api itself
  decides on the code.
- **Treat a second 401 with a fresh JWT as `auth_required`.** Blocks the app over what is more
  likely a Kamereon glitch, with a fix that wouldn't help.
- **A per-call timeout, or separate read and command timeouts.** A per-call 30 s lets one
  operation take ~2 minutes across JWT fetch and retry. Separate values add tuning without a measured
  need.
- **Keep a global semaphore for reads, or another backend rate cap.** The semaphore's reasons were
  the credential file and process RAM, and neither applies to in-memory HTTP calls. A cap would be
  a second rate policy next to the frontend's.
- **One shared `HttpClient`.** Nothing would keep Kamereon credentials off Gigya requests, and
  tests of the Kamereon client would have to fake Gigya too.
- **A file-only health check.** Misses the most likely post-deploy failure, a rejected login token.
- **Port renault-api's model-code endpoint table.** Generality for cars we don't have.

## Consequences

- A status read is one HTTPS round trip (plus a Gigya call every ~14 minutes), and the home page's
  two reads run in parallel. The frontend's polling is unchanged: its 5 s period governs, and the
  floor after a response only matters for slow calls.
- The app holds a Renault secret at runtime (the JWT, in memory) and reads the login token from
  disk. The service user's home stays mode 700. Nothing Renault-specific enters the repository or
  the app's configuration besides the file path.
- We now own the Gigya and Kamereon request details. Upstream renault-api releases must be watched
  for changes to auth, headers or endpoint versions, not just for CLI upgrades.
- Logging in as the wrong user remains the classic failure mode: the app then reads the wrong
  home's file, or none (`renault_not_configured`).
- Python, uv and the CLI stay on the Pi, for login only.
- `cli_unavailable` leaves the public error contract and the frontend; `renault_not_configured`
  joins it as a blocking code.
- Development can no longer simulate the car through `Renault:CliPath`: ADR 0010 replaces ADR 0008
  with an HTTP simulator.
- Error fixtures are now HTTP responses (Gigya and Kamereon bodies with status codes) instead of
  CLI stderr. They are easier to capture safely, and the command response bodies become visible.
- **Transition on the Pi:** during the switch, the systemd unit sets both `Renault__CliPath` and
  `Renault__CredentialFile`, so a rollback to a CLI release still starts. The deploy smoke check
  passes releases without `/health` for the same reason. `Renault__CliPath` is removed once the
  native release has proven itself.
