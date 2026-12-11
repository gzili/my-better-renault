# 0008 — Development runs against a simulated car

- **Status:** Superseded by [0010](0010-development-runs-against-a-simulated-renault.md)
- **Date:** 2026-12-06

## Context

The real `renault-api` CLI is installed and logged in on the dev machine, and Development pointed
`Renault:CliPath` at it. Any `dotnet watch`, Rider run or agent preview therefore talked to the
real car: one click on Start would precondition it. Agents increasingly run the app on their own
to verify their work, and from M7 on the UI sends commands. The backend spawns the CLI itself, so
Claude Code's command deny rules never see those calls.

The user still wants a convenient final check against the real CLI on the dev machine before a
deploy.

## Decision

- **Development defaults to a simulated car.** `appsettings.Development.json` points `CliPath` at
  `tests/FakeRenaultCli`, which the API builds and copies into `bin/…/fake-renault-cli/` (never
  into publish output or RID-specific builds). There is no `CliPath` in `appsettings.json`;
  production sets it explicitly (systemd unit) and startup fails without it.
- **The real CLI is a per-launch opt-in:** the `real-car` launch profile (Rider) sets
  `Renault__CliPath=renault-api`. Nothing persistent selects it: `appsettings.*.local.json` never
  sets `CliPath`. Agents never use `real-car`; that is a hard rule in AGENTS.md, not a deny rule.
- **The fake is a stateful simulator** in the same executable as the process-runner tests' replay
  mode. State and scenario knobs live in a gitignored JSON file (`.fake-car/state.json`) that is
  re-read on every call and edited by hand to steer scenarios. Status output switches between real
  fixtures verbatim; commands flip the state after a delay. Default latency is realistic.
- **The API resets the state on every Development startup** and passes its path to the fake through
  the environment (`FakeCar:StateFile` → `FAKE_CLI_STATE_FILE`), so every launch starts from the same
  car and the path has one source.
- **The simulator is strict:** it accepts exactly the argument lists of the CLI contract and fails
  on anything else, so a backend that would send a wrong command fails locally.
- **E2E against the fake is optional,** for seams the tests cannot see; it is not part of the
  definition of done.

## Alternatives considered

- **Real CLI by default, fake by flag or environment variable.** Relies on every launch remembering
  the flag; the failure mode is the car.
- **Real `CliPath` in `appsettings.Development.local.json`.** Per machine, not per launch: once it
  exists, every agent run reaches the car.
- **Claude Code deny rules for the `real-car` profile.** String matching is trivially bypassed
  (`Renault__CliPath=… dotnet run`); the AGENTS.md rule is what agents follow.
- **A startup guard refusing the real CLI in Development without an explicit flag.** Production code
  for a dev-only concern; the per-launch profile is enough.
- **Separate ports for agent runs.** Would stop an agent's frontend from proxying to the user's
  `real-car` backend on the shared port 5080. Accepted gap: the user stops Rider before agent work,
  and agents stop if port 5080 is taken by a process they did not start.
- **Stateless scripted fake.** Cannot show a command being confirmed, the flow that most needs
  end-to-end checks.
- **Reset by an MSBuild target or by parent-process ID.** The startup reset is simpler; it only
  needs the `IsDevelopment()` branch the app already has.
- **A control command or scenario presets for the fake.** More interface to maintain; agents and the
  user edit JSON reliably, and knobs combine where presets do not.

## Consequences

- A contract change (new CLI flags, a new endpoint such as battery in M8) needs the simulator
  updated too; that is intended.
- The simulator is shaped for HVAC alone. When a domain arrives whose output depends on what was
  sent (e.g. charging programmes), split it into one module per domain (argument patterns, state
  slice, output) and build such output by patching only the set fields into a real captured
  response. It stays dumb: it stores and reports back what was sent, and rejects only what the CLI
  contract or captured Renault errors say is rejected. It never re-implements Renault's rules.
- Error scenarios beyond `upstream_error` (`auth_required`, `rate_limited`) need captured error
  output first (roadmap M1); until then the fake can only fail with an exit code.
- Building the API also builds a test project; the copy target and the `ProjectReference` must stay
  non-shipping.
- Verification against the real car is always the user's step; agent summaries never claim it.
