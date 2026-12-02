# 0004 — Stateless backend with client-driven command confirmation

- **Status:** Accepted
- **Date:** 2026-12-02

## Context

A successful `hvac start`/`cancel` only means Renault accepted the command. Whether the car acted
is visible later in `hvac-status` (observed 10–30 s from a sleeping car). `lastUpdateTime` is
change-driven: it advances when the car reports any change, not on a schedule. The official app's
failure mode is a long-held request that ends in a false "no vehicle response".

## Decision

- Commands return `202 Accepted` (no body) as soon as the CLI succeeds. The backend keeps no state, cache or background jobs.
- The frontend confirms by polling `GET /api/hvac/status`: the next poll 5 s after the previous one settles, for 60 s after the `202`.
- **Confirmed** = `lastUpdateTime` strictly later than the baseline captured before sending **and** `state` equals the target. Otherwise, after 60 s: **unconfirmed**, showing the last reported state with an honest message.
- Frontend fetches happen only on load, the refresh FAB, confirmation polling, and a single battery invalidation at the end of a command. No focus/reconnect refetch.

## Alternatives considered

- **Backend waits for confirmation (long request).** Re-creates the official app's problem; breaks on phone sleep and proxy timeouts (Cloudflare ~100 s).
- **Server-sent events / background jobs with state.** More moving parts than one user needs; harder to test.
- **Confirm on state alone.** False confirmations when the state already matched (stale status, repeated commands).
- **Confirm on timestamp alone.** False confirmations, because the timestamp also advances on unrelated changes (e.g. temperature).
- **Fixed-rate polling (`refetchInterval`).** Slow CLI calls (~2.8 s) would stack up behind the backend semaphore.

## Consequences

- Closing the app mid-confirmation loses the confirmation state; reopening loads the real status.
- A command sent from stale UI state (e.g. stopping HVAC that already stopped itself) may end `unconfirmed`, because a no-op may not advance the timestamp; the copy says the status may be out of date.
- The confirmation logic is a pure reducer in the frontend and is tested with fake timers.
