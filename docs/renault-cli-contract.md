# Renault CLI contract

Everything the app relies on about the `renault-api` CLI and the Renault APIs behind it. This is
the only place Renault's quirks are documented; code comments link here.

All samples are sanitized: VIN → `VF1AAAAA000000000`, account ID → `ACCOUNT_ID`.

## Installation and version

| Item | Value |
|---|---|
| Package | `renault-api[cli]` (the `[cli]` extra is required — without it `click` is missing) |
| Pinned version | `0.6.3` — upgrades are deliberate (`uv tool upgrade`), because our parsers depend on the output |
| Python | system Python 3.13 on the Pi (`--python /usr/bin/python3`) |
| Install-time prerequisites on the Pi | `gcc`, `python3-dev` (`regex` has no 32-bit ARM wheel and compiles from source) |
| Executable | `/var/lib/my-better-renault/.local/bin/renault-api` (app setting `Renault:CliPath`) |

Provisioning steps are in [deployment.md](deployment.md#4-renault-api-cli).

## Configuration ownership

The CLI owns all Renault configuration ([ADR 0002](adr/0002-cli-owns-renault-config-and-auth.md)):
locale, login token (a long-lived token that acts as a refresh token — the password is not
stored), account ID and VIN are set once with `renault-api login` and the CLI's settings, as the
service user. The app passes no account, VIN or locale arguments. In `http get` paths the CLI
substitutes the `{account_id}` and `{vin}` placeholders from its own config.

## Global flags

- `--json`: always passed by the app. Output is real JSON.
- `--log`: **never** passed by the app. Writes raw request/response bodies (and possibly tokens) to a log file. Useful only for manual investigation (it is how the endpoint paths below were found).

## Commands used by the app

| Operation | CLI arguments | Renault endpoint | Success output |
|---|---|---|---|
| HVAC status | `--json http get "/commerce/v1/accounts/{account_id}/kamereon/kca/car-adapter/v1/cars/{vin}/hvac-status"` | `car-adapter/v1/…/hvac-status` | Kamereon envelope (below) |
| Battery status | `--json http get "/commerce/v1/accounts/{account_id}/kamereon/kca/car-adapter/v2/cars/{vin}/battery-status"` | `car-adapter/v2/…/battery-status` | Kamereon envelope (below) |
| HVAC start | `--json hvac start --temperature <N>` | unverified; capture with `--log` (M1 probe) | `{}` |
| HVAC stop | `--json hvac cancel` | unverified; capture with `--log` (M1 probe) | `{}` |

Notes:

- The simulated car (`tests/FakeRenaultCli`, [ADR 0008](adr/0008-development-runs-against-a-simulated-car.md)) accepts exactly these argument lists and rejects everything else. Change it together with this table.
- There is **no dedicated CLI command for HVAC status**; the generic `http get` is the documented route. One path constant per endpoint: **API versions differ per endpoint** (`v1` for HVAC, `v2` for battery).
- `--temperature` is **required** by `hvac start`. The app always sends it (18–25, whole degrees).
- Commands return `{}` — they carry no information, so the app ignores command stdout. Exit code 0 means Renault **accepted** the command, not that the car executed it.
- Commands are **idempotent** in practice: sending `cancel` twice returned `{}` both times.
- **Never used:** `renault-api status` (aggregates battery, cockpit, **location/GPS** and HVAC into one flattened object, ~4 Renault calls per invocation). The CLI also offers a generic `http post`; the app uses the dedicated `hvac` subcommands instead.

## HVAC status

Response (raw Kamereon envelope, as printed by `http get`):

```json
{
  "data": {
    "id": "VF1AAAAA000000000",
    "attributes": {
      "internalTemperature": -5.0,
      "hvacStatus": "on",
      "socThreshold": 15.0,
      "lastUpdateTime": "2026-12-01T06:24:22Z"
    }
  }
}
```

| Field | Meaning | Mapped to |
|---|---|---|
| `data.id` | VIN | not exposed |
| `hvacStatus` | `"on"` / `"off"`. No intermediate values observed (no "pending") | `state`; unexpected values → `unknown` |
| `internalTemperature` | **Actually the outside temperature** (see below) | `outsideTemperature` |
| `socThreshold` | Battery % threshold, sent as a float (`15.0`) | `socThreshold` |
| `lastUpdateTime` | UTC, whole seconds. When the car last reported a change (see below) | `lastUpdateTime` |

### `internalTemperature` is outside temperature

Evidence:

- After a drive, the value last reported at the moment of parking (when the cabin was warm) was -5.0 °C, matching the outside temperature.
- During a 7+ minute HVAC session the value did not change by even one degree, which cabin air would.

Do not "correct" the mapping back to cabin temperature.

### `lastUpdateTime` is change-driven

The car reports when something changes, not periodically:

| Observation | Values | `lastUpdateTime` |
|---|---|---|
| Temperature changed | `1.0 → 0.0`, off | advanced |
| Temperature changed | `-4.0 → -5.0`, on | advanced |
| Nothing changed for 7+ min while HVAC was on | `-5.0`, on | unchanged |
| Car asleep for ~2 days | unchanged | unchanged (2 days old) |
| One exception | nothing visible changed | advanced by 5 s |

Consequences:

- An old timestamp does **not** mean stale data — only that nothing changed. The UI says "last reported X ago" without a staleness warning.
- A successful command is a change, so it advances the timestamp. This is why confirmation requires *timestamp advanced AND state matches* ([architecture](architecture.md#command-confirmation)).
- Guessing whether the car is asleep from the timestamp age is unreliable.

## Battery status

```json
{
  "data": {
    "id": "VF1AAAAA000000000",
    "attributes": {
      "timestamp": "2026-11-30T14:42:22Z",
      "batteryLevel": 85,
      "batteryAutonomy": 241,
      "V2L_SystemStatusDisplay": 0,
      "plugStatus": 0,
      "chargingStatus": 0.0,
      "chargingRemainingTime": 2,
      "chargingRemainingTimeLastUpdateDateTime": "2026-11-30T09:03:14Z"
    }
  }
}
```

| Field | Meaning | Mapped to |
|---|---|---|
| `batteryLevel` | Battery % | `batteryLevel` |
| `batteryAutonomy` | Estimated range, km | `rangeKm` |
| `timestamp` | **Suspected local time labelled `Z`** (see below) | not exposed in v1 |
| `plugStatus`, `chargingStatus`, … | Enum-like values, sometimes floats (`chargingStatus: 0.2` = charge ended) | not used |

### Suspected timestamp bug

In one `renault-api status` run at about 09:03 local time (UTC+2), `battery-status.timestamp` was
`09:03:14Z` while the other endpoints reported real UTC (`06:58:05Z`), and the CLI rendered the
battery time as 11:03:14. That suggests Renault sends **local time with a `Z` suffix** for this
field. Until the M1 probe confirms or refutes it, the battery timestamp is not shown and nothing
depends on it.

**Rule:** never compare timestamps across endpoints, and never compare Renault timestamps with
the Pi's clock for logic.

## Observed behaviour

| Scenario | Observation |
|---|---|
| `hvac start` on a car asleep overnight | status flipped to `on` after ~10–30 s |
| `hvac cancel` | status flipped to `off` in < 10 s |
| HVAC left running | switched itself off within ~26 min (exact duration unknown) |
| Official app used in parallel | state changes appear in our status; the app must not assume it is the only controller |
| Remote HVAC running, driver enters car | cockpit shows climate as inactive; expected for remote preconditioning |

## Performance (Pi 3B+)

| Measurement | Time |
|---|---|
| Full `http get hvac-status` call | ~2.7–2.9 s (`user` ~2.2 s) |
| `import renault_api.cli.__main__` | ~2.4–2.7 s |
| `import renault_api.renault_client` (core only) | ~2.1–2.3 s |

~80 % of a call is Python import time, dominated by the core library's dependencies (`aiohttp`,
`marshmallow`, `typeguard`), not the CLI extras. A slimmer Python shim would save only ~0.3 s and
was rejected; only a native .NET client (see roadmap) removes the cost.

## Errors

**Not yet captured.** Needed (roadmap M1): stdout, stderr and exit code for an expired/invalid
login, a wrong VIN, Renault unavailable, rate limiting if it can be provoked safely, and a broken
install (e.g. a venv without the `[cli]` extra; needs no car). Until
then, the backend maps any non-zero exit to `upstream_error` and a missing executable to
`cli_unavailable`.

## Open probes (roadmap M1)

1. **Target temperature:** with `--log`, confirm `--temperature` is sent in the request body; check whether Renault rejects 17 and 26; run 18 vs 25 sessions and compare outside conditions/feel to see whether the car honours the target.
2. **Command request bodies:** record the sanitized JSON bodies sent for `hvac start` and `hvac cancel` (needed for a future native client).
3. **Battery timestamp:** run `battery-status` and note the actual local time to confirm the "local time labelled Z" theory.
4. **Error outputs:** as listed above.

## Fixtures

- Location: `tests/fixtures/`, shared by backend and frontend tests; the simulated car prints the `hvac-status` on/off captures verbatim.
- Naming: `<operation>.<scenario>.<stream>`, e.g. `hvac-status.on.stdout.json`, `hvac-status.unknown-value.stdout.json`, `hvac-start.auth-expired.stderr.txt`, with a sibling `.meta.json` (`{ "exitCode": 1, "capturedAt": "…", "cliVersion": "0.6.3" }`) when exit code or provenance matters.
- Real captures only, sanitized. Synthetic variants (e.g. an unknown `hvacStatus` value, missing fields) are allowed when derived from a real capture and named for what they test; never add fields that were not observed.
- Present so far: `hvac-status` on/off (real, CLI 0.6.3; the HVAC status sample above is the on capture, pretty-printed — the CLI prints one line) and two synthetic variants derived from them (`unknown-value`, `missing-fields`). No error captures yet.

### Capture and sanitization procedure

1. The user runs the CLI command (agents only run read-only commands when asked; never commands).
2. Replace the VIN with `VF1AAAAA000000000` and the account ID with `ACCOUNT_ID` everywhere, including URLs inside stderr/tracebacks.
3. Remove tokens, cookies, API keys, e-mail addresses and any GPS or location data.
4. Keep everything else byte-for-byte (field order, float formatting like `15.0`).
5. Note the CLI version in the `.meta.json`.
