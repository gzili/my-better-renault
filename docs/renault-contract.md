# Renault contract

Everything the app relies on about Renault's APIs (Gigya for auth, Kamereon for the car) and the
`renault-api` CLI that logs in. This is the only place Renault's quirks are documented; code
comments link here. The requests copy what renault-api (pinned version below) sends
([ADR 0009](adr/0009-native-renault-client-cli-only-logs-in.md)).

All samples are sanitized: VIN → `VF1AAAAA000000000`, account ID → `ACCOUNT_ID`.

## Installation and version

| Item | Value |
|---|---|
| Package | `renault-api[cli]` (the `[cli]` extra is required — without it `click` is missing) |
| Pinned version | `0.6.3` — upgrades are deliberate (`uv tool upgrade`): the app reads the credential file the CLI writes, so check its keys after an upgrade. The pin doesn't limit which upstream version agents read for knowledge |
| Python | system Python 3.13 on the Pi (`--python /usr/bin/python3`) |
| Install-time prerequisites on the Pi | `gcc`, `python3-dev` (`regex` has no 32-bit ARM wheel and compiles from source) |
| Used for | `renault-api login` and `renault-api settings`, by hand, as the service user. The app never runs it |

Provisioning steps are in [deployment.md](deployment.md#5-renault-api-cli).

## Credential file

`~/.credentials/renault-api.json`, written by the CLI, read-only for the app (app setting
`Renault:CredentialFile`). A flat JSON object of strings.

| Key | Written by | Used for |
|---|---|---|
| `gigya-root-url`, `gigya-api-key` | every CLI run, for the configured locale | the Gigya JWT fetch |
| `kamereon-root-url`, `kamereon-api-key` | every CLI run, for the configured locale | Kamereon requests |
| `country` | every CLI run, for the configured locale | the `country` query of every Kamereon request |
| `gigya_login_token` | `renault-api login` | the Gigya JWT fetch; long-lived, acts as a refresh token (the password is never stored) |
| `accound-id` (sic, the CLI's spelling) | `renault-api settings`, or answering yes to the CLI's "save?" prompt | Kamereon paths |
| `vin` | the same | Kamereon paths |

The app ignores every other key (`locale`, the CLI's own `gigya_jwt`, `gigya_person_id`, device
IDs, …). A missing login token is `auth_required`; anything else missing or unreadable is
`renault_not_configured`.

**The "save?" trap:** the CLI asks whether to save the account and VIN it used, and the default is
**no**. Answer yes, or run `renault-api settings`, or the app has no account or VIN.

## Gigya JWT fetch

- `POST {gigya-root-url}/accounts.getJWT`, form-encoded: `ApiKey`, `login_token`,
  `fields=data.personId,data.gigyaDataCenter`, `expiration=900`.
- Success: `errorCode: 0` (a number) and the JWT in `id_token`. The JWT's payload has numeric `iat`
  and `exp`; `exp − iat` was observed as 900 s on the Pi (the requested `expiration` is honoured).
  The app keeps the JWT in memory and fetches a new one 60 s before `exp − iat` runs out.
- Errors: `errorCode` ≠ 0, whatever the HTTP status (renault-api checks the code first).
  `403005` and `403013` reject the login token (fixtures under `upstream/gigya/`).

## Kamereon requests

- Two bases: the car adapter, `{kca}` = `{kamereon}/kca/car-adapter`, and KCM, `{kcm}` =
  `{kamereon}/kcm`, where `{kamereon}` = `{kamereon-root-url}/commerce/v1/accounts/{accound-id}/kamereon`.
- Every request carries the query `country={country}` and the headers
  `Content-Type: application/vnd.api+json` (GETs included, with an empty body), `apikey:
  {kamereon-api-key}` and `x-gigya-id_token: {jwt}`.
- Errors: `errors[0].errorCode` in the body; renault-api checks it before the HTTP status.

| Operation | Request | Success |
|---|---|---|
| HVAC status | `GET {kca}/v1/cars/{vin}/hvac-status` | Kamereon envelope (below) |
| Battery status | `GET {kca}/v2/cars/{vin}/battery-status` | Kamereon envelope (below) |
| HVAC start | `POST {kca}/v1/cars/{vin}/actions/hvac-start` with `{"data":{"type":"HvacStart","attributes":{"action":"start","targetTemperature":21}}}` | 2xx; body logged, not parsed |
| HVAC stop | the same URL with `{"data":{"type":"HvacStart","attributes":{"action":"stop"}}}` | 2xx; body logged, not parsed |
| Battery levels | `GET {kcm}/v1/vehicles/{vin}/ev/soc-levels` | a flat object, no envelope ([below](#battery-levels)) |
| Set battery levels | `POST` to the same URL with `{"socMin":20,"socTarget":80}`, always both | 2xx; body logged, not parsed |

Notes:

- **API versions differ per endpoint** (`v1` for HVAC, `v2` for battery): one path constant per endpoint.
- `targetTemperature` is an integer, like the CLI sends it. The app always sends one (18–25).
  **The car most likely ignores it:** flag 806 is absent ([capabilities](#vehicle-capabilities)).
- The renault-api CLI's `hvac start --at` sends `startDateTime` (a "ready by" time). Never sent
  by the app: flag 723 is off, so it would be ignored or rejected, and nothing suggests it changes
  heating power.
- On this car the temperature that does exist is `preconditioningTemperature` in the KCM
  `ev/settings` document, which also holds the weekly programmes (`PRECONDITIONING`,
  `CHARGE_AND_PRECONDITIONING`). Shape known only from renault-api's fixtures
  (`vehicle_kcm_data/ev-settings.*.json`); not used by the app.
- Stop is the `stop` action on the `hvac-start` endpoint: what renault-api 0.6.3 sends for this car's model (`R5E1VE`, `kca-stop` mode), verified with the CLI in M9. Hard-coded: there is one car.
- A 2xx on a command means Renault **accepted** it, not that the car executed it. Commands are **idempotent** in practice: stopping twice succeeded both times.
- No capture of our own command responses yet; the simulator serves renault-api's (`upstream/kamereon/hvac-start.*.json`, `soc-levels.set.json`).
- **Never used:** `renault-api status` or any location endpoint (GPS).
- The simulated Renault (`tests/FakeRenault`, [ADR 0010](adr/0010-development-runs-against-a-simulated-renault.md)) accepts exactly these requests and rejects everything else. Change it together with this section.

## Parsing

Strict by default. Every attribute the app reads is required, non-null and of the observed type,
and `hvacStatus` is `on` or `off`. A status read's 2xx that breaks this (not JSON, no
`data.attributes` where the endpoint has that envelope, a missing, null or mistyped field, another
`hvacStatus` value) is `unexpected_response`. Attributes the app doesn't read are ignored, and
logged like the rest.

Why: Renault's contract is stable in practice (car and app updates are rare). The only change
seen during the project was `chargingRemainingTimeLastUpdateDateTime`, absent from renault-api's
2025 Renault 5 fixture and present in its 2026 one and in our captures. Handling `null` for fields
never seen missing cost UI states, stories and tests for nothing. A real break should fail loudly
on its card, not be retried, and leave its evidence in the log (the redacted body and the
reason).

A field becomes optional only with evidence: a real capture where it is absent, added to the
fixtures.

**The exception: battery-status's charge fields degrade instead.** `plugStatus`, `chargingStatus`,
`chargingRemainingTime` and `chargingRemainingTimeLastUpdateDateTime` may be missing or null, and
any code may be unknown: the read still succeeds, with the charge state `unknown`
or no remaining time ([charge state](#charge-state)), and a `Warning` with the raw values. The battery's
own fields (`timestamp`, `batteryLevel`, `batteryAutonomy`) stay strict, and so does every field's
type: a charge field of another type is `unexpected_response` (a changed type is not a realistic
risk; a missing field or a new code is). Why: the charge state is
secondary to the level and range, and the full set of values is not known for this car (several
are known only from other models, some are deliberately unmapped), so an unexpected one must not
take the battery level down with it. The warning is the prompt to capture and map it.

## HVAC status

Response (the Kamereon envelope, as captured through the CLI's `http get`):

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
| `internalTemperature` | **Unsettled:** cabin or outside, and not re-measured on every report (see below) | `internalTemperature`, verbatim |
| `socThreshold` | Battery % threshold, sent as a float (`15.0`) | `socThreshold` |
| `lastUpdateTime` | UTC, whole seconds. When the car last reported a change (see below) | `lastUpdateTime` |

### `internalTemperature`: meaning unsettled

The early evidence pointed to the outside temperature; later observations contradict it, and
show that the value is not re-measured on every report. So the app passes it through under
Renault's name and labels it "Internal", claiming no meaning it doesn't know. Once
[the probe](#open-probes) settles it, rename the field and its label together
([product question](product.md#open-questions)).

Points to the outside temperature:

- After a drive, the value last reported at the moment of parking (when the cabin was warm) was -5.0 °C, matching the outside temperature.
- During a 7+ minute HVAC session the value did not change by even one degree, which cabin air would.
- On a cold morning, the report sent when a ~26 min HVAC session ended said -4.0.

Points to the cabin, or to a sensor warmed by the car:

- About an hour after a drive, a high value while it was near 0 °C outside.
- 12.0 in every report from 2026-12-06 to 12-18: an evening parked at home, the street next to a repair shop from the 7th, then several moves into and inside the shop, and seemingly back on the street on the 18th, at 5 °C or less outside. The car's moves and wake-ups advanced `lastUpdateTime`; the value never changed.
- The name. Older ZOEs send a separate `externalTemperature` (renault-api fixtures), and a Scenic E-Tech reported `internalTemperature: 41` at rest through the MyRenault app gateway (renault-api `docs/myr-gateway.rst`).

Not re-measured on every report:

- The report for an HVAC start repeated 4.0 from two days earlier.
- The 2026-12-06 → 12-18 reports above.
- It does change sometimes ([`lastUpdateTime`](#lastupdatetime-is-change-driven) table), so some events refresh it, but drives apparently don't. A fresh `lastUpdateTime` therefore does not mean a fresh temperature.

**Leading theory:** the timestamp advances whenever the car wakes, but the temperature is only
measured while manually started HVAC runs. Not settled; it doesn't explain the `1.0 → 0.0` change while off
([table](#lastupdatetime-is-change-driven)), or the HVAC start that repeated a two-day-old 4.0.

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
| `plugStatus`, `chargingStatus` | Enum-like codes, `chargingStatus` as floats | `chargeState` ([below](#charge-state)) |
| `chargingRemainingTime` | Minutes left, as of `chargingRemainingTimeLastUpdateDateTime`. **Outlives the charge:** the unplugged capture, hours later, still says 2 (from the morning's charge) | `chargeTimeRemaining.minutes`, only while charging |
| `chargingRemainingTimeLastUpdateDateTime` | UTC, when the remaining time was reported. Missing from renault-api's 2025 Renault 5 fixture | `chargeTimeRemaining.reportedAt`; `timestamp` when missing |
| `V2L_SystemStatusDisplay` | Only ever `0`; meaning unknown (maybe this car's V2L reporting) | not used |

`chargingInstantaneousPower`, `batteryTemperature`, `batteryAvailableEnergy` and
`batteryCapacity` appear in renault-api's fixtures of older models, never in a Renault 5 body.

**Rule:** never compare timestamps across endpoints, and never compare Renault timestamps with
the Pi's clock for logic.

### Charge state

`plugStatus` and `chargingStatus` become one `chargeState`; the codes' meanings come from
renault-api's `PlugState` and `ChargeState` enums (v0.6.4-7-ga143645, `kamereon/enums.py`), whose
V2L/V2G values its maintainer checked against the official app's APK. Spec:
`BatteryStatusMappingTests`.

| Car reports | `chargeState` | Evidence on this car |
|---|---|---|
| `plugStatus` 0, whatever `chargingStatus` says | `unplugged` | captured |
| `plugStatus` −1 (plug error) | `problem` | none |
| plugged, `chargingStatus` 1.0 | `charging` | none (another model's body only) |
| plugged, 0.2 | `complete` | captured |
| plugged, 0.1 (waiting for a planned charge) | `scheduled` | none |
| plugged, 0.0 | `notCharging` | none |
| plugged, −1.0 (renault-api: "error" on the ZE50, "not charging" on older cars) | `problem` | none |
| anything else, or missing | `unknown` | — |

Deliberately `unknown` until captured:

- **0.3 (waiting for current)** might be how a tripped home charger or a pending programme
  reports; neither "problem" nor "fine" can be claimed without seeing it.
- **0.4 (charge flap open)** is not a fault; unplugged with the flap open is already `unplugged`.
- **−1.4 (V2L connected)**, seen on a Dacia Spring; this car might report V2L through
  `V2L_SystemStatusDisplay` instead.
- −1.1 (unavailable), the V2G codes (this car has no V2G), `plugStatus` −2147483648 (unknown).

**Unknown on this car:** whether a charge in progress reports 1.0 and a remaining time that moves,
and whether a charge programme (flags 954/955) reports 0.1. Captures to take are in the
[open probes](#open-probes).

## Battery levels

Two levels the driver sets in the official app, read and written through `ev/soc-levels`. Our
capture, with no envelope around it:

```json
{"lastEnergyUpdateTimestamp": "2026-12-07T20:31:44Z", "socMin": 15, "socTarget": 80}
```

| Field | Meaning | Mapped to |
|---|---|---|
| `socMin` | The reserve: below it, scheduled preconditioning no longer starts. Whether it also stops a manual HVAC start is untested | `reserveLevel` |
| `socTarget` | Charging stops at this battery % | `chargeLimit` |
| `lastEnergyUpdateTimestamp` | UTC, whole seconds. When the levels were last changed (see below) | `lastUpdateTime` |

- **Accepted values:** `socMin` 15–45, `socTarget` 55–100, both in steps of 5. renault-api's `const.py` (v0.6.4-7-ga143645) has them as the mobile apps' constraints, adding that Renault's API checks poorly; the official app offers the same for our car. So the app validates writes itself, and passes reads through unchecked.
- **The write is not verified on our car yet.** The request is renault-api's `set_battery_soc`, which maps `soc-levels` for `R5E1VE`; another Renault 5 owner reports changing the levels with plain `curl` ([renault-api#1443](https://github.com/hacf-fr/renault-api/issues/1443)).
- **How long a change takes is unknown.** renault-api's CLI says "up to a few minutes", without a source; the official app reports success within seconds, which may only mean accepted.
- **The timestamp moves when a level changes:** the capture's is the moment the user changed only the charge limit in the official app, and twelve days of moves and wake-ups at the repair shop, which did advance `hvac-status`'s `lastUpdateTime`, left it alone. Whether charging or saving unchanged levels moves it is an [open probe](#open-probes).
- **`socThreshold` ([HVAC status](#hvac-status)) is probably not `socMin`.** Both are 15 on our car, but a Dacia Spring reported 30 with a `socMin` of 20 (renault-api#2419), and one Renault 5 had a `socMin` of 20 (renault-api#1613) and a `socThreshold` of 15 six days later (renault-api#1625). So the app doesn't derive one from the other.

## Vehicle capabilities

What Renault's backend enables for our car, as the official app sees it. Read 2026-12-13 from
the MyRenault app gateway, which the app never calls:
`GET https://apis.renault.com/myr/api/v1/accounts/{accound-id}/connected-vehicles?country={country}&vin={vin}`,
with the same `apikey` and `x-gigya-id_token` as Kamereon. The flags are in
`vehicleLinks[].connectedStatus`. Re-read them after a car software update or before building a
new feature. The response also holds vehicle details: never commit it.

Ids are decoded in renault-api's
[`docs/myr-gateway.rst`](https://github.com/hacf-fr/renault-api/blob/main/docs/myr-gateway.rst)
(from the app's APK); meanings below are theirs. A flag says the official app offers the
feature, not that a Kamereon endpoint works: the endpoints per model are renault-api's
`kamereon/models.py`.

- **`remoteSecurityProtocol: JWT`.** On `SRP` cars Renault refuses direct Kamereon commands; on
  ours they work (start and stop are verified). Any future command relies on this.
- **Activated** (`services`, 34 ids): 4, 12, 21, 97, 107, 200, 202, 315, 323, 344, 345, 362,
  366, 419, 724, 729, 730, 740, 748, 815, 818, 830, 847, 920, 927, 954, 955, 956, 957, 2852,
  3001, 3002, 3204, 3302. Every other id in `applicableFeatures` is deactivated.

Decoded flags relevant to possible features:

| Id | Meaning | Our car |
|---|---|---|
| 366 | Instant HVAC (`actions/hvac-start`) | on |
| 806 | Instant HVAC with adjustable temperature (needs 366) | **absent**: the official app shows no temperature |
| 723 | Delayed HVAC | off |
| 308 | HVAC schedule (old style) | absent |
| 954 / 955 | Preconditioning inside the EV programmes / scheduled charge programmes | on |
| 97 | Horn and lights | on |
| 12 | Find my car (location: never used by this app) | on |
| 362 | Battery status, range on the map | on |
| 202 | Mileage | on |
| 344 | Charge history | on |
| 345 | Battery health (SOH) | on |
| 740 | V2L (vehicle-to-load) | on |
| 725 | Charge schedule | off |
| 833 | Pause/resume instant charging (`kcm/.../charge/pause-resume`) | off: see [Charge now](#charge-now) |
| 2021 | Remote lock/unlock | off |
| 820 | Connected maintenance / alerts | off |
| 801 | Virtual key pairing | off |

### Charge now

The official app's "Charge now" on this car is most likely not a charge command but a settings
write. Not used by the app; not verified on our car.

- **Mechanism**, captured from the official app on a Scenic E-Tech (same generation)
  ([renault-api#1348](https://github.com/hacf-fr/renault-api/issues/1348)): `GET
  {kamereon-root-url}/commerce/v1/accounts/{accound-id}/kamereon/kcm/v1/vehicles/{vin}/ev/settings`,
  set every `programs[].programActivationStatus` to `false`, POST the whole document back. That
  woke the car and started charging when plugged in. The dedicated `kcm/.../charge/start` in the
  APK returned 403 there.
- renault-api 0.6.3's `charge start` does the same for `R5E1VE` (`charge-start-via-settings`).
  The dedicated `charge/pause-resume` endpoint is mapped only for the older Dacia Spring, which
  fits flag 833 being off.
- **Side effect:** it switches off every weekly programme, `PRECONDITIONING` ones included. Cheap
  check without a probe: after a "Charge now" in the official app, see whether the schedules are
  off.
- **Unknown:** with no programme active, the POST equals the stored document; whether Renault
  still pushes it to the car (and wakes it) or drops it as unchanged.
- The official app's timeout on a sleeping car proves nothing, as with HVAC: check
  `battery-status` a few minutes later.

## Observed behaviour

| Scenario | Observation |
|---|---|
| Start on a car asleep overnight | status flipped to `on` after ~10–30 s |
| Stop | status flipped to `off` in < 10 s |
| HVAC left running | switched itself off within ~26 min (exact duration unknown) |
| Official app used in parallel | state changes appear in our status; the app must not assume it is the only controller |
| Remote HVAC running, driver enters car | cockpit shows climate as inactive; expected for remote preconditioning |
| Status read from the Pi (2026-12-13) | ~0.2 s on a reused connection; ~0.5–0.9 s when a new one is needed. .NET drops idle pooled connections after 1 minute, so opening the app after a pause is slow and confirmation polling (every ~5 s) is fast. The app adds ~1 ms, or ~0.15–0.35 s on the first requests after a restart (first-use setup; ~0.4–0.5 s before ReadyToRun, [ADR 0011](adr/0011-single-process-hosting-readytorun-deploy.md)) |
| Gigya JWT fetch from the Pi (2026-12-13) | ~0.4 s on a new connection, ~1.6–1.7 s as the process's first HTTPS request after a restart, with or without ReadyToRun (probably one-time TLS setup). A deploy pays it in the smoke check's `/health`; a plain restart or reboot leaves it to the first page load |

## Errors

Classification, in order, keyed on Renault's error codes, not HTTP statuses (no source records
the statuses that come with them). Rules exist only for observed responses (our captures or
renault-api's fixtures). The tests are the spec: `RenaultErrorClassifierTests`,
`GigyaJwtProviderTests`, `CredentialFileTests`.

| Response | Code |
|---|---|
| Credential file missing, unreadable, not JSON, or a setting missing | `renault_not_configured` |
| No login token in the file; Gigya `errorCode` 403005 or 403013 | `auth_required` |
| Any other Gigya `errorCode` ≠ 0, a non-JSON Gigya response, a JWT without usable `iat`/`exp` | `upstream_error` |
| Kamereon `err.func.wired.unauthorized` on a non-2xx | fetch a new JWT and retry once; rejected again → `upstream_error` |
| Kamereon `err.func.wired.overloaded` on a non-2xx | `rate_limited` |
| Any other non-2xx (HTML 502s included), network failures | `upstream_error` |
| The operation timeout exceeded | `upstream_timeout` |
| A status read's 2xx that breaks [the parsing rule](#parsing) | `unexpected_response` |

**Not yet captured from our car** (see [open probes](#open-probes)): the HTTP statuses of these
errors, a wrong VIN, a missing `apikey`.

## Open probes

Unanswered questions about Renault or the car. Add one when a feature raises it. Once it is
answered, move the answer to the section it concerns and delete the probe.

1. **Target temperature:** whether Renault rejects 17 and 26; 18 vs 25 sessions compared on outside conditions and feel, to see whether the car honours the target. The flags predict it doesn't. The API can't settle it ([`internalTemperature` is unsettled](#internaltemperature-meaning-unsettled)), so judge the cabin by feel or a thermometer.
   If it is ignored: set an extreme `preconditioningTemperature` in the official app's programme screen and do an instant start, to see whether instant HVAC uses that value instead.
2. **First real start and stop through the native client** (car back from the shop): a start → confirmed → stop → confirmed cycle on the Pi; so far only the CLI's commands are verified on the car. Keep both response bodies from the app's log for fixtures.
3. **Error captures:** a garbage JWT against `hvac-status`, a bogus `login_token` against `accounts.getJWT`, a wrong VIN, a missing `apikey` (statuses and bodies).
4. **Charge states** (car back from the shop): `battery-status` during a charge (twice, minutes apart: does `chargingRemainingTime` move?), with a charge programme pending, after the home charger tripped mid-charge, and with a V2L adapter if one is used.
5. **What `internalTemperature` measures and when it refreshes:** at each report (`lastUpdateTime` advanced), note the value, the dashboard's outside temperature, a cabin thermometer and what just happened (drive ended, HVAC started or ended, charging, nothing). The moments that tell cabin from outside: right after parking from a long drive in the cold, the end of a cold-morning HVAC session, a cold car in the sun. Also check whether the official app shows the value anywhere, and under what name.
6. **Battery levels** (car back from the shop): `PUT` a reserve of 20 and a limit of 80 through the app, then re-read until both values and the timestamp change, noting how long it takes. Compare with the official app and the car's screen, and see whether `socThreshold` moved too. Then save the same levels again: does the timestamp move? Keep Renault's reply from the app's log for a fixture. Also note whether a charge moves the timestamp.

## Fixtures

Fixtures are HTTP responses: a body plus a mandatory sibling `.meta.json` recording where it came
from ([ADR 0009](adr/0009-native-renault-client-cli-only-logs-in.md#fixtures)).
`FixtureMetaTests` enforces the meta format and the layout; its failure messages say what to fix.

- **Location:** `tests/fixtures/`, shared by backend and frontend tests; the simulated Renault serves them verbatim, with the meta's status, except that after a command takes effect it patches `hvac-status`'s `lastUpdateTime` to that moment (the captures' own timestamps never move, so a stop could not confirm) or `soc-levels` to the new levels and that moment, and its `charge` knob patches the charge fields over the unplugged capture (only two charge states are captured).
- **Our captures:** `<service>/<operation>.<scenario>.json`, e.g. `kamereon/hvac-status.on.json`. Meta: `{ "source": "car", "status": 200, "capturedAt": "yyyy-MM-dd", "capturedWith": "…" }`. The current ones came through `renault-api http get --json`, which re-serializes Renault's body (one line, Python's float formatting), so they are not Renault's raw bytes.
- **renault-api's fixtures:** only under `upstream/<service>/`, copied byte-for-byte with `git show v<version>:<path>` from the pinned version. Meta: `{ "source": "upstream", "status": null, "upstream": { "version": "…", "path": "…" } }`. They record no HTTP status, so whoever serves one passes it (`Fixtures.Response(name, status)`). Our own capture of the same case replaces the upstream one.
- Never invent fields or values. No synthetic variants: tests that need broken output build it inline, where it is visibly made up.
- Present so far: `hvac-status` on/off and `battery-status` unplugged and charge ended from our car (the samples above, pretty-printed; charge ended's attributes came from the CLI's `status --json`, inside the unplugged capture's envelope) and `soc-levels`; upstream `battery-status` charging (another model's, VIN replaced); upstream Kamereon `unauthorized`, `quota-limit` and the `hvac-start` start/stop and `soc-levels` write responses (the HTTP simulator serves them as command successes), Gigya `get-jwt` success and 403005 and 403013 (renault-api 0.6.3). No error captures of our own yet.

### Capture and sanitization procedure

1. The user captures the response (agents only run read-only commands when asked; never commands), with its HTTP status.
2. Replace the VIN with `VF1AAAAA000000000` and the account ID with `ACCOUNT_ID` everywhere, including URLs inside bodies and error messages.
3. Remove tokens (Gigya JWTs, `login_token`), cookies, API keys, e-mail addresses and any GPS or location data. Never keep request headers or the credential file.
4. Keep everything else byte-for-byte (field order, float formatting like `15.0`).
5. Write the `.meta.json`: status, capture date and the tool used (`curl`, the CLI and its version, the app's log).
6. Check upstream fixtures for private data the same way before adding them.
