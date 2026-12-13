# 0010 — Development runs against a simulated Renault over HTTP

- **Status:** Accepted
- **Date:** 2026-12-11
- **Supersedes:** [0008](0008-development-runs-against-a-simulated-car.md)

## Context

ADR 0008 made Development default to a simulated car by pointing `Renault:CliPath` at a fake CLI
that the API spawned. ADR 0009 removes the CLI from the app: the backend now calls Gigya and
Kamereon over HTTP, with URLs, keys and identifiers read from the CLI's credential file named by
`Renault:CredentialFile`. The fake therefore has to become an HTTP server.

What made 0008 work still holds:

- Agents run the app on their own to verify their work, and the UI sends commands. The backend
  makes the Renault calls itself, so Claude Code's deny rules never see them.
- Any launch that reaches real Renault can precondition the car.
- The user still wants a convenient final check against real Renault on the dev machine before a
  deploy.

## Decision

- **Development defaults to a simulated Renault.**
  - `appsettings.Development.json` points `Renault:CredentialFile` at a committed fake credential
    file with the same keys as the CLI's, so the app reads it exactly like the real one.
  - Its root URLs are loopback addresses of the simulator. It holds fake API keys and a fake login
    token, plus the sanitized VIN and `ACCOUNT_ID`.
  - `appsettings.json` has no `CredentialFile`. Production sets it explicitly (systemd unit), and
    startup fails without it.
- **Real Renault is a per-launch opt-in.**
  - The `real-car` launch profile (Rider) sets `Renault__CredentialFile` to the real file. Nothing
    persistent selects it: `appsettings.*.local.json` never sets `CredentialFile`.
  - Agents never use `real-car`, and never set `CredentialFile` themselves. That is a hard rule in
    `AGENTS.md`, not a deny rule.
- **The simulator is its own process:** `tests/FakeRenault`, a minimal ASP.NET Core app on
  `127.0.0.1:5090`.
  - It serves Gigya `accounts.getJWT` and the four Kamereon endpoints the app uses.
  - It is started before the API: `preview_start` `fake-renault` for agents, a compound run
    configuration in Rider.
  - The API contains no simulator code. The fake-CLI copy target, `FakeCarSetup` and
    `FakeCar:StateFile` go away.
- **It is a stateful car.**
  - State and scenario knobs live in a gitignored JSON file (`.fake-car/state.json`), re-read on
    every request and edited by hand to steer scenarios:
    - HVAC state;
    - pending command;
    - confirmation delay;
    - a car that ignores commands;
    - latency;
    - JWT lifetime;
    - queued failures.
  - Status responses serve the real fixtures verbatim; commands flip the state after a delay.
    Default latency is realistic.
  - A queued failure names the service it hits, the HTTP status and a fixture body. Upstream
    fixtures carry no status, so the entry states it.
  - **The simulator resets the state when it starts.** The car's state therefore survives API
    restarts (a `dotnet watch` rebuild keeps the scenario), and restarting the simulator resets
    it.
- **It issues JWTs with real `iat` and `exp` claims** and a configurable lifetime, so expiry,
  re-fetching and the 401 retry can be exercised in Development.
- **The simulator is strict.** It accepts exactly the requests of the Renault contract and answers
  anything else with a 400 naming the reason, which reaches the UI as `upstream_error`. It checks:
  - paths and API versions;
  - Gigya's form fields;
  - the `apikey` and `x-gigya-id_token` headers, which must be the fake file's key and a JWT it
    issued;
  - the `country` query;
  - command bodies.

  Its expectations are written from the contract doc, independently of the backend's code, so the
  two can disagree.
- **One simulator for Development and tests.**
  - The API's endpoint tests host it through `TestServer` and plug its handler into the API's
    HTTP clients.
  - Unit tests of the client use small stub handlers instead.
- **`/health` shows the target.** It reports whether the Renault URLs are loopback (simulated) or
  real. Before verifying in the browser, agents check that it says simulated.
- **E2E against the simulator is optional,** for seams the tests cannot see. It is not part of the
  definition of done.

## Alternatives considered

- **WireMock.Net.** Strengths:
  - strict request matching by default;
  - delays and faults built in;
  - an admin API.

  But the car's behaviour depends on state and on time (a command shows up in the status only
  after the confirmation delay, or never), while WireMock's scenarios advance on requests. We
  would write callbacks, which is today's simulator again inside a large dependency. Its
  record/proxy mode is one setting away from forwarding to real Renault.
- **An in-process `HttpMessageHandler` in Development builds.** No extra process, but simulator
  wiring compiled conditionally into the shipping project, and no real HTTP for anyone to inspect.
- **The API spawning the simulator, or hosting it on a second Kestrel port.** One start command,
  but process supervision (orphans and ports after `dotnet watch` restarts) or simulator wiring
  inside the API.
- **A startup guard refusing non-loopback Renault URLs in Development without a flag.** Production
  code for a dev-only concern. The per-launch profile is the opt-in, and `/health` makes the target
  visible.
- **Real Renault by default, simulator by flag or environment variable.** Relies on every launch
  remembering the flag; the failure mode is the car.
- **The real `CredentialFile` in `appsettings.Development.local.json`.** Per machine, not per
  launch: once it exists, every agent run reaches the car.
- **Claude Code deny rules for the `real-car` profile.** String matching is trivially bypassed;
  the `AGENTS.md` rule is what agents follow.
- **Separate ports for agent runs.** Would stop an agent's frontend from proxying to the user's
  `real-car` backend on the shared port 5080. Accepted gap: the user stops Rider before agent work,
  and agents stop if port 5080 is taken by a process they did not start.
- **Stateless scripted fake.** Cannot show a command being confirmed, the flow that most needs
  end-to-end checks.
- **A control endpoint or scenario presets.** More interface to maintain. Agents and the user edit
  JSON reliably, and knobs combine where presets do not.

## Consequences

- A contract change (a new endpoint, a new header) needs the simulator updated too; that is
  intended.
- The simulator is shaped for HVAC alone. When a domain arrives whose output depends on what was
  sent (e.g. charging programmes), split it into one module per domain (routes, state slice,
  responses). Build such responses by patching only the set fields into a real captured response.
  It stays dumb: it stores and reports back what was sent, and rejects only what the contract or
  captured Renault errors say is rejected. It never re-implements Renault's rules.
- Development needs two processes. Forgetting the simulator fails loudly: `upstream_error` in the
  UI, Degraded on `/health`.
- Port 5090 must be free on the dev machine; the fake credential file names it.
- Verification against the real car is always the user's step; agent summaries never claim it.
