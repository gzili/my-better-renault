# Product

## Problem

The official My Renault app sends a remote command (e.g. start climate preconditioning), spins
for about 90 seconds and then reports "no vehicle response" — even though the car obeyed within
seconds. There is no way to stop preconditioning from the app at all. The underlying Renault
APIs, reached through the community `renault-api` CLI, respond within seconds and can both start
and cancel HVAC.

## User

One person, one car (Renault 5 E-Tech), mostly on a phone, often outdoors in winter, often
one-handed. Technical, comfortable with SSH for rare maintenance.

## Goals

1. Start and stop climate preconditioning reliably.
2. Always tell the truth about what is known: *sent*, *accepted by Renault*, *confirmed by the car*, or *not yet reported by the car*.
3. Show the battery level and range, because they decide whether preconditioning is possible and worth it.
4. Be fast to open and use with one thumb.

## v1 scope

- HVAC status, start (with a target temperature), stop.
- Battery level and estimated range.
- Blocking screen for misconfiguration (CLI missing, not logged in).
- Installable to the home screen (web manifest only).

## Non-goals (v1)

- Charging control, charge schedules, HVAC schedules, location, mileage, notifications.
- Multiple cars or users, app-level authentication.
- Offline support, background refresh, push updates.
- Light mode, localisation.

## Screen

A single page, single centred column, dark-only:

1. **Battery card** — battery level (%) and estimated range (km). No timestamp in v1 (Renault's battery timestamp is suspected to be mislabelled; see the [contract](renault-cli-contract.md#battery-status)).
2. **HVAC control** — the current state (on / off), the outside temperature as secondary info, "last reported X ago" (car's timestamp) and "checked X ago" (when the page last fetched). Tapping it opens the matching drawer.
3. **Refresh FAB** — bottom-right, refetches battery and HVAC status.

Each section loads independently with its own skeleton.

## HVAC control states

| State | Shows | Tap does |
|---|---|---|
| Loading | skeleton | nothing |
| **Off** | "Off", outside temperature, last reported / checked | opens the **Start drawer** |
| **On** | "On", outside temperature, last reported / checked | opens the **Stop drawer** |
| **Sending** | progress, "Sending…" | disabled |
| **Confirming** | progress, "Waiting for the car…" | disabled |
| **Confirmed** | the new state, announced once | back to On/Off behaviour |
| **Unconfirmed** | the **last reported** state with a warning badge + message | works from the last reported state (commands are idempotent, so repeating is safe) |
| **Unknown** (unexpected value from Renault) | "Unknown" + Retry | disabled; Retry refetches status |
| **No status** (first load failed, non-blocking error) | error message + Retry | disabled; Retry refetches status |

Command failures (non-blocking error from start/stop) return the control to its previous state
with an inline error message.

## Drawers

**Start drawer**
- Title: "Start climate control"
- Temperature stepper, whole degrees, **18–25 °C**. Default: last used value (stored on the device), otherwise 21 °C.
- Battery warning when battery level ≤ the car's threshold (`socThreshold`, 15 % observed): "Battery {level}% is at or below the car's {threshold}% limit for climate control. The car will likely refuse." The Start button stays enabled.
- Buttons: **Start**, Cancel.

**Stop drawer**
- Title: "Stop climate control?"
- Buttons: **Stop**, Cancel.

## Copy

| Situation | Text |
|---|---|
| Sending | "Sending…" |
| Confirming | "Waiting for the car…" |
| Confirmed (start) | "Climate control is on" |
| Confirmed (stop) | "Climate control is off" |
| Unconfirmed | "Renault accepted the command, but the car hasn't reported back within 60 s. The status shown may be out of date — refresh to check." + if `socThreshold` known: "If the battery is at or below {threshold}%, the car may refuse climate control." |
| Blocked: `auth_required` | "Not logged in to Renault. On the Pi, run `renault-api login` as the service user (see the deployment guide)." |
| Blocked: `cli_unavailable` | "The Renault CLI is not available on the server. Check the installation (see the deployment guide)." |
| `busy` | "The server is busy with another request. Try again in a moment." |
| `rate_limited` | "Renault is limiting requests. Wait a minute and try again." |
| `upstream_error` / `upstream_timeout` | "Couldn't reach the car through Renault. Try again." |

## Timing expectations

- Status and battery appear within ~3–6 s of opening (each CLI call takes ~2.8 s on the Pi and they run one at a time).
- A command is sent within ~3–5 s.
- Confirmation typically arrives 10–30 s after sending; the app gives up waiting after 60 s and says so honestly.

## Success criteria

- Starting HVAC from a sleeping car shows *confirmed* within ~40 s in the typical case.
- The app never claims success or failure it doesn't know.
- No fetches happen beyond the explicit triggers in [architecture.md](architecture.md#frontend-data-fetching).
