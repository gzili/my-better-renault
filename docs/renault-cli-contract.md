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

Provisioning steps are in [deployment.md](deployment.md#5-renault-api-cli).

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

## Parsing

Strict by default. Every attribute the app reads is required, non-null and of the observed type,
and `hvacStatus` is `on` or `off`. Exit 0 with output that breaks this (not JSON, no
`data.attributes`, a missing, null or mistyped field, another `hvacStatus` value) is
`unexpected_response`. Attributes the app doesn't read are ignored, and logged like the rest.

Why: Renault's contract is stable in practice (car and app updates are rare). The only change
seen during the project was a field tied to a state (`chargingStatusLastUpdateDateTime`, present
only while plugged in), which the app doesn't read. Handling `null` for fields never seen missing
cost UI states, stories and tests for nothing. A real break should fail loudly on its card, not
be retried, and leave its evidence in the log (the redacted attributes and the reason).

A field becomes optional only with evidence: a real capture where it is absent, added to the
fixtures.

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
| `hvacStatus` | `"on"` / `"off"`. No intermediate values observed (no "pending") | `state`; any other value is `unexpected_response` |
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

The unplugged capture, pretty-printed:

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
| `timestamp` | UTC, whole seconds. When the car last reported a battery or charging change (plugging, charge end); change-driven like HVAC's `lastUpdateTime` | `lastUpdateTime` |
| `plugStatus`, `chargingStatus`, … | Enum-like values, sometimes floats (`chargingStatus: 0.2` = charge ended). Which fields are present varies with state (e.g. `chargingStatusLastUpdateDateTime` appeared only while plugged in) | not used |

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
3. **Error outputs:** as listed above.

## Fixtures

Fixtures are HTTP responses: a body plus a mandatory sibling `.meta.json` recording where it came
from ([ADR 0009](adr/0009-native-renault-client-cli-only-logs-in.md#fixtures)).
`FixtureMetaTests` enforces the meta format and the layout; its failure messages say what to fix.

- **Location:** `tests/fixtures/`, shared by backend and frontend tests; the simulated car prints the `kamereon/hvac-status` on/off and `kamereon/battery-status.unplugged` bodies verbatim.
- **Our captures:** `<service>/<operation>.<scenario>.json`, e.g. `kamereon/hvac-status.on.json`. Meta: `{ "source": "car", "status": 200, "capturedAt": "yyyy-MM-dd", "capturedWith": "…" }`. The current ones came through `renault-api http get --json`, which re-serializes Renault's body (one line, Python's float formatting), so they are not Renault's raw bytes.
- **renault-api's fixtures:** only under `upstream/<service>/`, copied byte-for-byte with `git show v<version>:<path>` from the pinned version. Meta: `{ "source": "upstream", "status": null, "upstream": { "version": "…", "path": "…" } }`. They record no HTTP status, so whoever serves one passes it (`Fixtures.Response(name, status)`). Our own capture of the same case replaces the upstream one.
- Never invent fields or values. No synthetic variants: tests that need broken output build it inline, where it is visibly made up.
- Present so far: `hvac-status` on/off and `battery-status` unplugged from our car (the samples above, pretty-printed); upstream Kamereon `unauthorized`, `quota-limit` and the `hvac-start` start/stop responses (the HTTP simulator serves them as command successes), Gigya `get-jwt` success and 403005 and 403013 (renault-api 0.6.3). No error captures of our own yet.

### Capture and sanitization procedure

1. The user captures the response (agents only run read-only commands when asked; never commands), with its HTTP status.
2. Replace the VIN with `VF1AAAAA000000000` and the account ID with `ACCOUNT_ID` everywhere, including URLs inside bodies and error messages.
3. Remove tokens (Gigya JWTs, `login_token`), cookies, API keys, e-mail addresses and any GPS or location data. Never keep request headers or the credential file.
4. Keep everything else byte-for-byte (field order, float formatting like `15.0`).
5. Write the `.meta.json`: status, capture date and the tool used (`curl`, the CLI and its version, the app's log).
6. Check upstream fixtures for private data the same way before adding them.
