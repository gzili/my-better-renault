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
  **The car most likely ignores it:** flag 806 is absent ([capabilities](#vehicle-capabilities)),
  and a session at 18 warmed the cabin to 23 °C ([open probe](#open-probes)).
- The renault-api CLI's `hvac start --at` sends `startDateTime` (a "ready by" time). Never sent
  by the app: flag 723 is off, so it would be ignored or rejected, and nothing suggests it changes
  heating power.
- On this car the temperature that does exist is `preconditioningTemperature` in the KCM
  `ev/settings` document, which also holds the weekly programmes (`PRECONDITIONING`,
  `CHARGE_AND_PRECONDITIONING`). Shape known only from renault-api's fixtures
  (`vehicle_kcm_data/ev-settings.*.json`); not used by the app.
- Stop is the `stop` action on the `hvac-start` endpoint: what renault-api 0.6.3 sends for this car's model (`R5E1VE`, `kca-stop` mode), verified with the CLI in M9. Hard-coded: there is one car.
- A 2xx on a command means Renault **accepted** it, not that the car executed it, and a 504 doesn't mean it failed ([routing timeout](#routing-timeout)). Commands are **idempotent** in practice: stopping twice succeeded both times.
- **Never used:** `renault-api status` or any location endpoint (GPS).
- The simulated Renault (`tests/FakeRenault`, [ADR 0010](adr/0010-development-runs-against-a-simulated-renault.md)) accepts exactly these requests and rejects everything else. Change it together with this section.

## Parsing

Strict by default. Every attribute the app reads is required, non-null and of the observed type,
and `hvacStatus` is `on` or `off`. A status read's 2xx that breaks this (not JSON, no
`data.attributes` where the endpoint has that envelope, a missing, null or mistyped field, another
`hvacStatus` value) is `unexpected_response`. Attributes the app doesn't read are ignored, and
logged like the rest.

Why: Renault's contract is stable in practice (car and app updates are rare). The only changes
seen during the project were two added fields, `chargingRemainingTimeLastUpdateDateTime` and
`chargingStatusLastUpdateDateTime`. Handling `null` for fields
never seen missing cost UI states, stories and tests for nothing. A real break should fail loudly
on its card, not be retried, and leave its evidence in the log (the redacted body and the
reason).

A field becomes optional only with evidence: a real capture where it is absent, added to the
fixtures.

**The exception: battery-status's charge fields degrade instead.** `plugStatus`, `chargingStatus`,
`chargingRemainingTime` and the update times of the last two may be missing or null, and
any code may be unknown: the read still succeeds. An unknown charge state or a missing remaining time
([charge state](#charge-state)) is logged as a `Warning`. The battery's
own fields (`timestamp`, `batteryLevel`, `batteryAutonomy`) stay strict, and so does every field's
type: a charge field of another type is `unexpected_response` (a changed type is not a realistic
risk; a missing field or a new code is). Why: the charge state is
secondary to the level and range, and the full set of values is not known for this car (several
are known only from other models, some are deliberately unmapped), so an unexpected one must not
take the battery level down with it. The warning is the prompt to capture and map it.

## Where status data comes from

**Likely model, not proven:** the car sends a report when something happens, stamped with its own
clock, and Renault stores the latest value of each field. A status read returns that copy and never
asks the car. So refreshing more often gets nothing newer than the car's last report, and doesn't
wake the car. The evidence:

- Reads lag behind an awake car: `chargingRemainingTime` was two weeks old while the car's screen
  showed the right one.
- Reads are as fast after ~14 hours of quiet as with the car awake.
- renault-api knows separate refresh commands (`actions/refresh-battery-status` and others, never
  sent by the app).

The copy could still be in the car's telematics unit, and [battery levels](#battery-levels) may work
differently; an [open probe](#open-probes) would settle both.

**Rule:** never compare timestamps across endpoints, and never compare Renault timestamps with the
Pi's clock for logic. hvac-status's and battery-status's ran 8–9 s fast on 2026-12-21 and 12-22, so a
read can return a time still in the future; soc-levels' didn't. The Pi's own clock can drift too
([deployment](deployment.md#8-time-sync)).

### When the car reports

Seen on 2026-12-21 and 12-22 (– = didn't move):

| Event | hvac-status `lastUpdateTime` | battery-status `timestamp` |
|---|---|---|
| Unlock | moves | moves, the same second |
| Driving | – | moves |
| Sitting in the parked car | – | – |
| Switching off or getting out (not told apart) | moves | not seen |
| Charge flap, plugging in or out, a new charging status | – | moves |
| Battery level changes by 1 % (charging, remote HVAC) | – | moves |
| HVAC start or stop taking effect | moves; a stop can report twice, 5 s apart | only a start while plugged in |
| Battery-levels write | – | only while plugged in, ~8 s later |
| Lock | moves | moves, 6 s later; then silence |

- An old timestamp does **not** mean stale data, only that nothing happened. The UI says "last reported X ago" without a staleness warning.
- An HVAC command moves `lastUpdateTime`. This is why confirmation requires *timestamp advanced AND state matches* ([architecture](architecture.md#command-confirmation)).
- **No timestamp tells whether the car is asleep.** A fresh battery `timestamp` means awake, but an old one means nothing: it was minutes old with HVAC running. Nor does a missing battery report mean that a command didn't reach the car.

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
| `internalTemperature` | Cabin temperature, sampled only on HVAC commands ([below](#internaltemperature-the-cabin-sampled-on-hvac-commands)) | `internalTemperature`, verbatim |
| `socThreshold` | Battery % threshold, sent as a float (`15.0`) | `socThreshold` |
| `lastUpdateTime` | UTC, whole seconds. [When the car last reported](#when-the-car-reports) | `lastUpdateTime` |

### `internalTemperature`: the cabin, sampled on HVAC commands

Measured around an HVAC start or stop command and, as far as seen, at no other time. The app still
passes it through under Renault's name; renaming it is a [product question](product.md#open-questions).

- **It is the cabin, not the outside:** 7.0 at a start and 23.0 at the stop 8 minutes later
  (2026-12-21); 3.0 and 21.0 the next day, 4 minutes apart. Older readings that matched the outside
  temperature came from cold-morning starts, when the cabin is as cold.
- **It goes stale:** it didn't move while HVAC ran, and one value stood for two weeks of drives,
  locks and remote wakes. A fresh `lastUpdateTime` does not mean a fresh temperature.
- **After a stop, the new value can come in a second report:** on 12-22 `off` first came with the
  start's 3.0, then 21.0 in a report stamped 5 s later. Confirmation polling ends at the first `off`,
  so the app can show the old temperature until the next refresh.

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
| `timestamp` | UTC, whole seconds. [When the car last reported](#when-the-car-reports) | `lastUpdateTime` |
| `plugStatus`, `chargingStatus` | Enum-like codes, `chargingStatus` as floats | `chargeState` ([below](#charge-state)) |
| `chargingRemainingTime` | Minutes left, as of `chargingRemainingTimeLastUpdateDateTime`. **Outlives the charge**, up to the first minutes of the next one ([below](#a-charge-in-progress)) | `chargeTimeRemaining.minutes`, only while charging and not older than the charging status |
| `chargingRemainingTimeLastUpdateDateTime` | UTC, when the remaining time was reported. Missing from renault-api's 2025 Renault 5 fixture | `chargeTimeRemaining.reportedAt`; `timestamp` when missing |
| `chargingStatusLastUpdateDateTime` | UTC. When the charging status was last reported, not last changed: remote wakes while plugged in re-report it. First seen on 2026-12-21; unknown to renault-api | not exposed; tells a [stale remaining time](#a-charge-in-progress) |
| `V2L_SystemStatusDisplay` | Only ever `0`; meaning unknown (maybe this car's V2L reporting) | not used |

`chargingInstantaneousPower`, `batteryTemperature`, `batteryAvailableEnergy` and
`batteryCapacity` appear in renault-api's fixtures of older models, never in a Renault 5 body.

### Charge state

`plugStatus` and `chargingStatus` become one `chargeState`; the codes' meanings come from
renault-api's `PlugState` and `ChargeState` enums (v0.6.4-7-ga143645, `kamereon/enums.py`), whose
V2L/V2G values its maintainer checked against the official app's APK. Spec:
`BatteryStatusMappingTests`.

| Car reports | `chargeState` | Evidence on this car |
|---|---|---|
| `plugStatus` 0, whatever `chargingStatus` says | `unplugged` | captured |
| `plugStatus` −1 (plug error) | `problem` | none |
| plugged, `chargingStatus` 1.0 | `charging` | captured |
| plugged, 0.2 | `complete` | captured |
| plugged, 0.1 (waiting for a planned charge) | `scheduled` | captured |
| plugged, 0.3 (waiting for current) | `waitingForPower` | captured |
| plugged, 0.0 | `notCharging` | none |
| plugged, −1.0 (renault-api: "error" on the ZE50, "not charging" on older cars) | `problem` | none |
| anything else, or missing | `unknown` | — |

**0.3 is deliberately neutral.** A normal charge reports it for ~8 s after plugging in, while the car
shows "Checking in progress". A home charger that trips mid-charge reports it too, at once, and it
stays (`battery-status.charger-tripped.json`). Only how long it lasts tells the two apart.

Deliberately `unknown`:

- **0.4 (charge flap open)** is not a fault. Seen only unplugged, which is already `unplugged`.
- **−1.4 (V2L connected)**, seen on a Dacia Spring; this car might report V2L through
  `V2L_SystemStatusDisplay` instead.
- −1.1 (unavailable), the V2G codes (this car has no V2G), `plugStatus` −2147483648 (unknown).

Remote HVAC while plugged in runs from the wall without counting as a charge: `chargingStatus` stayed
0.1 while the level rose.

#### A charge in progress

Two home charges: 26 → 60 % with a limit of 60 (2026-12-22), and 36 → 57 % with a limit of 80, cut
short by a charger trip (12-23):

- **The remaining time is stale at first.** For 1–2 minutes after `chargingStatus` became 1.0 the body
  still held the previous charge's (`battery-status.charging-just-started.json`). Its update time being
  older than `chargingStatusLastUpdateDateTime` gives it away, so the app then shows no remaining time;
  without either update time it can't tell, and shows the figure. The right one came with the first 1 %
  level change, and moved with each one after that. A remote wake mid-charge might re-report the status
  alone (not seen); the time would then disappear until the next level change.
- **It was too long throughout:** on 12-22 137 minutes when 87 were left (the car's screen said the
  same), 106 when 60 were, 9 when 2.5 were. It follows the charging power without matching it: on 12-23
  it stood at ~145 for 24 minutes, when the charger dropped from 11 to ~7 kW, then fell by 50 in the 14
  in which full power came back.
- **The charge stops at the end of the limit's 1 % step,** here 2.5 minutes after the level first read
  60. The remaining time isn't reset: it stayed at 9.

## Battery levels

Two levels the driver sets in the official app, read and written through `ev/soc-levels`. Our
capture, with no envelope around it:

```json
{"lastEnergyUpdateTimestamp": "2026-12-07T20:31:44Z", "socMin": 15, "socTarget": 80}
```

| Field | Meaning | Mapped to |
|---|---|---|
| `socMin` | The reserve: below it, scheduled preconditioning no longer starts. Whether it also stops a manual HVAC start is untested | `reserveLevel` |
| `socTarget` | Charging stops at this battery % ([at the end of that step](#a-charge-in-progress)) | `chargeLimit` |
| `lastEnergyUpdateTimestamp` | UTC, whole seconds. When the levels last changed; whether Renault or the car sets it is unknown (see below) | `lastUpdateTime` |

- **Accepted values:** `socMin` 15–45, `socTarget` 55–100, both in steps of 5. renault-api's `const.py` (v0.6.4-7-ga143645) has them as the mobile apps' constraints, adding that Renault's API checks poorly; the official app offers the same for our car. So the app validates writes itself, and passes reads through unchecked.
- **The write works on our car:** a save made from the driver's seat appeared live on the car's screen. The first confirmation poll already reads the new levels, even after ~14 hours of quiet.
- **What a confirmed save proves is open.** After a 2xx the timestamp is the same second as the reply, asleep or awake. Either Renault stamps the change when it stores it, before the car has it (the reply's `CREATED` suggests a queued command), or the car's telematics unit stays reachable and applies it without waking the rest. An [open probe](#open-probes) would tell.
- **The timestamp moves when a level changes,** not with drives, wake-ups or HVAC sessions. Whether a charge or saving unchanged levels moves it is an [open probe](#open-probes).
- **`socThreshold` ([HVAC status](#hvac-status)) is not `socMin`.** Raising our `socMin` from 15 to 20 left `socThreshold` at 15. A Dacia Spring also reported 30 with a `socMin` of 20 (renault-api#2419). So the app doesn't derive one from the other.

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
  ours they work (start, stop and the battery-levels write are verified). Any future command relies on this.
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
write. Not used by the app.

- **Mechanism**, captured from the official app on a Scenic E-Tech (same generation)
  ([renault-api#1348](https://github.com/hacf-fr/renault-api/issues/1348)): `GET
  {kamereon-root-url}/commerce/v1/accounts/{accound-id}/kamereon/kcm/v1/vehicles/{vin}/ev/settings`,
  set every `programs[].programActivationStatus` to `false`, POST the whole document back. That
  woke the car and started charging when plugged in. The dedicated `kcm/.../charge/start` in the
  APK returned 403 there.
- renault-api 0.6.3's `charge start` does the same for `R5E1VE` (`charge-start-via-settings`).
  The dedicated `charge/pause-resume` endpoint is mapped only for the older Dacia Spring, which
  fits flag 833 being off.
- **Side effect:** it switches off every weekly programme; the official app warns about it.
- **It didn't rescue a charge after a charger error** (2026-12-23, once). Load balancing had paused the
  charge, and the charger ended in "abnormal communication signals". The official app said the charge
  would start shortly, but it didn't. Rebooting the charger with the car locked failed too; unlocking
  the car and rebooting the charger again worked, without replugging. So the charger probably fails
  against a sleeping car. Whether a remote wake does the same is an [open probe](#open-probes).
- **Unknown:** with no programme active, the POST equals the stored document; whether Renault
  still pushes it to the car (and wakes it) or drops it as unchanged.
- The official app's timeout on a sleeping car proves nothing, as with HVAC: check
  `battery-status` a few minutes later.

## Observed behaviour

| Scenario | Observation |
|---|---|
| HVAC start | takes effect in ~10–30 s, also after a night's sleep; confirmed by the 5th poll at the latest |
| HVAC stop | takes effect in ~8–12 s |
| HVAC left running | switched itself off within ~26 min (exact duration unknown) |
| Official app used in parallel | state changes appear in our status; the app must not assume it is the only controller |
| Remote HVAC running, driver enters car | cockpit shows climate as inactive; expected for remote preconditioning |
| Status read from the Pi (2026-12-13) | ~0.2 s on a reused connection; ~0.5–0.9 s when a new one is needed. .NET drops idle pooled connections after 1 minute, so opening the app after a pause is slow and confirmation polling (every ~5 s) is fast. The app adds ~1 ms, or ~0.15–0.35 s on the first requests after a restart (first-use setup; ~0.4–0.5 s before ReadyToRun, [ADR 0011](adr/0011-single-process-hosting-readytorun-deploy.md)) |
| Gigya JWT fetch from the Pi (2026-12-13 to 12-22) | ~0.4–0.9 s on a new connection; ~1.2–2.1 s as the process's first HTTPS request after a restart (with or without ReadyToRun), and also after hours idle in the same process. A deploy pays the first in the smoke check's `/health`; a plain restart or reboot leaves it to the first page load |
| Battery-levels write | confirmed by the first poll, or a [routing timeout](#routing-timeout) after ~5 s |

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
| Any other non-2xx (HTML 502s included, and the [routing timeout](#routing-timeout)), network failures | `upstream_error` |
| The operation timeout exceeded | `upstream_timeout` |
| A status read's 2xx that breaks [the parsing rule](#parsing) | `unexpected_response` |

**Not yet captured from our car** (see [open probes](#open-probes)): the HTTP statuses of
`unauthorized` and `overloaded`, a wrong VIN, a missing `apikey`.

### Routing timeout

HTTP 504 with `err.tech.wired.routing` / `timeout` after ~5 s in Kamereon
(`kamereon/routing-timeout.json`). **The change can still go through:** on 2026-12-21 two
battery-levels writes, 2.5 minutes apart, both got it, and the levels changed ~15 s after the second
was sent. The cause is unknown. A long sleep alone isn't it: the car had been quiet for ~2 h 20 min,
but a write after ~14 h got a 2xx.

Today it is `upstream_error`, so the app reports a save that worked as failed. Left that way until it is
better understood ([roadmap](roadmap.md#later-not-scheduled)).

## Open probes

Unanswered questions about Renault or the car. Add one when a feature raises it. Once it is
answered, move the answer to the section it concerns and delete the probe.

1. **Target temperature:** whether Renault rejects 17 and 26, and whether the car honours the target. The flags predict it doesn't, and a session at 18 left the cabin at 23. Compare two sessions of the same length in similar weather, at 18 and 25: [`internalTemperature`](#internaltemperature-the-cabin-sampled-on-hvac-commands) a few seconds after the stop is the cabin reading, though a sensor near the vents may read high, so check by feel or a thermometer too.
   If it is ignored: set an extreme `preconditioningTemperature` in the official app's programme screen and do an instant start, to see whether instant HVAC uses that value instead.
2. **Error captures:** a garbage JWT against `hvac-status`, a bogus `login_token` against `accounts.getJWT`, a wrong VIN, a missing `apikey` (statuses and bodies).
3. **Charge states:** `battery-status` with a V2L adapter, if one is used.
4. **Scheduled preconditioning:** whether it refreshes `internalTemperature`.
5. **Battery levels:** save the current levels again: does the timestamp move? Also note whether a charge moves it.
6. **What works without the car:** while it has no mobile signal (an underground garage), start HVAC to check that the car really is unreachable, read all three statuses, then save new levels. Reads that still work are served from Renault's [stored copy](#where-status-data-comes-from). If the levels' timestamp moves anyway, Renault sets it without the car, and a confirmed save doesn't prove delivery. If the save times out, or the timestamp waits for the signal, it depends on the car.
7. **When a command gets a routing timeout:** if one shows up again, don't retry: read `soc-levels` (or `hvac-status`) every few seconds for 3 minutes, and note when the change appears and how long the car had been quiet. Whether HVAC start/stop gets it too.
8. **Recovering a charge remotely:** with the charger in the error above and the car locked, start HVAC, wait for it to be confirmed, then reboot the charger while it runs. Does the charge start?

## Fixtures

Fixtures are HTTP responses: a body plus a mandatory sibling `.meta.json` recording where it came
from ([ADR 0009](adr/0009-native-renault-client-cli-only-logs-in.md#fixtures)).
`FixtureMetaTests` enforces the meta format and the layout; its failure messages say what to fix.

- **Location:** `tests/fixtures/`, shared by backend and frontend tests; the simulated Renault serves them verbatim, with the meta's status, except that after a command takes effect it patches `hvac-status`'s `lastUpdateTime` to that moment (the captures' own timestamps never move, so a stop could not confirm) or `soc-levels` to the new levels and that moment, and its `charge` knob patches the charge fields over the unplugged capture (few charge states are captured).
- **Our captures:** `<service>/<operation>.<scenario>.json`, e.g. `kamereon/hvac-status.on.json`; errors by their meaning, e.g. `kamereon/routing-timeout.json`. Meta: `{ "source": "car", "status": 200, "capturedAt": "yyyy-MM-dd", "capturedWith": "…" }`. Those taken through `renault-api http get --json` are re-serialized (one line, Python's float formatting), so they are not Renault's raw bytes. Those from the app's log are Renault's body as received, with only the VIN masked; the log truncates bodies at 2 KB.
- **renault-api's fixtures:** only under `upstream/<service>/`, copied byte-for-byte with `git show v<version>:<path>` from the pinned version. Meta: `{ "source": "upstream", "status": null, "upstream": { "version": "…", "path": "…" } }`. They record no HTTP status, so whoever serves one passes it (`Fixtures.Response(name, status)`). Our own capture of the same case replaces the upstream one.
- Never invent fields or values. No synthetic variants: tests that need broken output build it inline, where it is visibly made up.
- renault-api's `battery-status.charging.json` stays next to our own: it has no `chargingRemainingTimeLastUpdateDateTime`, which ours all have.

### Capture and sanitization procedure

1. The user captures the response (agents only run read-only commands when asked; never commands), with its HTTP status.
2. Replace the VIN with `VF1AAAAA000000000` and the account ID with `ACCOUNT_ID` everywhere, including URLs inside bodies and error messages.
3. Remove tokens (Gigya JWTs, `login_token`), cookies, API keys, e-mail addresses and any GPS or location data. Never keep request headers or the credential file.
4. Keep everything else byte-for-byte (field order, float formatting like `15.0`).
5. Write the `.meta.json`: status, capture date and the tool used (`curl`, the CLI and its version, the app's log).
6. Check upstream fixtures for private data the same way before adding them.
