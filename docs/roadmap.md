# Roadmap

Each milestone is a vertical slice an agent can finish and verify in one session. Work them in
order; a milestone is done when its "Done when" holds, `./scripts/check.ps1` passes, and the
doc specs it implemented are pruned ([Documentation rules](../AGENTS.md#documentation-rules)).

## M0 — Documentation ✅

This doc set: `AGENTS.md` files, product, architecture, CLI contract, deployment, roadmap, ADRs.

## M1 — Probes and fixtures ✅

The first captures from our car: HVAC status on and off, battery status unplugged, timestamps in
UTC. Closed without answering every question, because new features keep raising new ones: open
probes live in [the contract](renault-contract.md#open-probes), not in a milestone.

## M2 — Skeleton ✅

- `MyBetterRenault.slnx`, `global.json`, `Directory.Build.props`, `Directory.Packages.props`, `.editorconfig`, `.gitignore` (`*.log`, `scripts/deploy.local.json`, `appsettings.*.local.json`, `.claude/settings.local.json`, build outputs).
- `src/MyBetterRenault.Api` serving a placeholder SPA (static assets + fallback, `/api` 404 ProblemDetails), OpenAPI build-time generation, `UseSystemd()`, options validation for `Renault:CliPath`.
- `src/web`: Vite + React 19 + TS strict, Tailwind v4, shadcn init (dark-only, lucide), React Router (one route), TanStack Query client with global defaults, `openapi-fetch` client + `unwrap` + `ApiError`, ESLint/Prettier configs, Vitest + RTL + MSW + `vitest-axe` setup, `.nvmrc`, `packageManager`.
- MSBuild publish target building the SPA into `wwwroot`; Vite dev proxy.
- `tests/MyBetterRenault.Api.Tests`, `tests/FakeRenaultCli`, `tests/fixtures/`.
- `scripts/check.ps1` with `-Scope backend|frontend|all`.
- `.claude/settings.json`: allow `dotnet`, `pnpm`, `./scripts/check.ps1`, read-only `git`; **deny** `renault-api hvac`, `renault-api charge`, `renault-api http post` (including `uv run renault-api …` forms); `ssh`/`scp`/`deploy.ps1` not pre-approved. Hook: Prettier on edited `src/web` files.
- GitHub Actions: parallel backend, frontend and gitleaks jobs (gitleaks defaults + a Renault VIN pattern (`VF1…`) allowing only `VF1AAAAA000000000` + a long-decimal coordinate pattern; see `.gitleaks.toml`).

**Done when:** `check.ps1` passes locally and in CI; `dotnet publish -r linux-arm` produces a
runnable output containing the SPA.

## M3 — Backend: HVAC status ✅

`ICliProcessRunner` + `ProcessCliRunner` (semaphore, queue bound, timeout, kill tree,
cancellation), `CliErrorClassifier`, `LogRedactor`, `IRenaultClient` + `CliRenaultClient`
(status only), Kamereon DTOs, `HvacStatusMapping`, `GET /api/hvac/status`, ProblemDetails setup
with all codes the Renault client can raise. Test-first for mapping, classifier, redactor; `FakeRenaultCli` tests for the
runner; endpoint tests with fixture-driven fake runner.

## M4 — Backend: HVAC commands ✅

`StartHvacAsync`/`StopHvacAsync`, `POST /api/hvac/start` (validation, binding failures →
`validation`), `POST /api/hvac/stop`, commands not cancelled on disconnect.

Feature components are a shell plus a pure view
([ADR 0007](adr/0007-storybook-workbench-and-pure-views.md)). The frontend is split along that
line: M5 builds every HVAC view (design is subjective and needs your visual review); M6–M7 only
wire shells to the API and should need no design input.

## M5 — Frontend: HVAC views ✅

Every pure view, its stories (every UX state in [product.md](product.md)), `*.examples.ts` and
view tests (per-state rendering + axe). No queries, hooks, clock or `localStorage`; the views only
receive props.

- [x] HVAC control view, its stories, examples and tests; `CommandPhase` in `features/hvac/command-phase.ts`.
- [x] Start drawer (stepper, low-battery warning) and Stop drawer, with stories and tests.
- [x] Blocked screen, its stories and tests.
- [x] Refresh FAB view (`app/refresh-fab-view.tsx`), its stories and tests.

**Done when:** the user has reviewed every story and approved the design.

## M6 — Frontend: HVAC status wiring ✅

HVAC shell (status query), blocking errors → blocked screen, refresh FAB shell, home page composed
(battery card slot left for M8). The Start/Stop button does nothing until M7.

## M7 — Frontend: HVAC command wiring ✅

`command-machine.ts` (test-first, producing `CommandPhase`), `use-hvac-command.ts` polling loop,
the HVAC shell feeding the drawers (saved temperature, threshold) and saving the temperature on
Start. The battery level in the Start drawer is M8.

## M8 — Battery slice ✅

`GET /api/battery/status`, the battery card (view and shell) above the HVAC control, the refresh
FAB covering it, the battery level feeding the Start drawer's low-battery warning, and battery
refetched once at the end of each command.

## M9 — Deployment and PWA ✅

`scripts/deploy.ps1` (+ `-Rollback`), web manifest + app icon, first deployment. Installed on the
phone; a real start → confirmed → stop → confirmed cycle works.

## M10 — Native Renault client ✅

The backend calls Gigya and Kamereon over HTTP, and the CLI only logs in
([ADR 0009](adr/0009-native-renault-client-cli-only-logs-in.md)). Development runs against an HTTP
simulator ([ADR 0010](adr/0010-development-runs-against-a-simulated-renault.md)).

- [x] 1. Fixture migration: HTTP layout, mandatory `.meta.json`, upstream fixtures.
- [x] 2. Native client, unit-tested, not yet wired into DI.
- [x] 3. `tests/FakeRenault` HTTP simulator, not yet used by the API.
- [x] 4. Switch-over: wiring, `renault_not_configured`, CLI code removed, living docs updated.
- [x] 5. `/health` and the deploy smoke check.

**Result:** opening the app went from 7–8 s (two CLI calls in a row) to 0.2–0.9 s (both cards at
once), measured on the Pi on 2026-12-13 ([figures](renault-contract.md#observed-behaviour)).

Deployed and reading the real car since 2026-12-13; the first real start and stop through the
native client worked on 2026-12-21.

## M11 — Charge state ✅

The battery card says whether the car is plugged in and charging, and how long a charge has left:
`chargeState` and `chargeTimeRemaining` on `GET /api/battery/status`, and a charge line with a
state icon under the range. Built while the car is at the
repair shop, so only unplugged and charge ended are captured from our car
([mapping and evidence](renault-contract.md#charge-state)).

The states not yet seen on our car are an [open probe](renault-contract.md#open-probes); map what
the captures show.

## M12 — Battery levels ✅

Show and change the reserve level (below it, scheduled preconditioning no longer starts) and the
charge limit, as the official app does ([contract](renault-contract.md#battery-levels)).

- [x] Backend and simulated car: `GET` and `PUT /api/battery/levels`.
- [x] Real-car check: the write works (2026-12-21); what is left of the battery-levels [open probe](renault-contract.md#open-probes) doesn't block.
- [x] Frontend: the bolt action and the levels card ([product](product.md#battery-levels)).

**Done when:** a level changed in the app is confirmed on the simulated car and on the real one.

## M13 — Honest readings

Stop showing old or half-known values as current. All three came from the first days of real-car data.

- [ ] Hide the previous charge's remaining time: for the first ~2 minutes of a charge it shows as current ([contract](renault-contract.md#a-charge-in-progress)).
- [ ] Show `chargingStatus` 0.3 as a neutral "Plugged in, waiting for power" instead of an unknown state: true whether the car is still checking or the home charger tripped ([contract](renault-contract.md#charge-state)).
- [ ] Settle the climate card's "Internal" temperature. How is still open ([product question](product.md#open-questions)); decide it before building.

**Done when:** a new charge never shows the previous one's time, plugging in never shows an unknown state, and the temperature question is closed.

## Later (not scheduled)

| Idea | Trigger / notes |
|---|---|
| Treat a command's routing timeout as sent, not failed | The app reports a save that went through as failed. Seen in one episode only, never for HVAC. Trigger: it happens again, and the [open probe](renault-contract.md#open-probes) shows when it occurs and how long the change takes, which decides how long to keep polling ([contract](renault-contract.md#routing-timeout)) |
| Adaptive confirmation polling | Poll faster/slower by command type or car state. Caveat: no timestamp reliably tells whether the car is asleep ([contract](renault-contract.md#when-the-car-reports)) |
| Shorter manifest `short_name` | The launcher truncates "Better Renault" to "Better Ren…". "MBR" was rejected (reads as Master Boot Record); pick when a good name comes up |
| Light mode | Fill light token values + toggle; semantic-tokens rule keeps it cheap |
| E2E tests (Playwright) | When there is more than one screen |
| More features (schedules) | New slices under `Features/` |
| Gentler "start in N minutes" through a one-off EV programme | Instant HVAC seems to run at full power, and `startDateTime` is no way around it ([contract](renault-contract.md#kamereon-requests)). Idea: add a one-off `PRECONDITIONING` programme to `ev/settings` (GET, modify, POST, as renault-api's R5 charge-start does), then remove it. Unknowns: whether the car picks up a programme at short notice, whether programmes really draw less power, and that it rewrites the user's own weekly programmes |
| Charge now, to recover after the home charger cuts off | When the house load trips the charger, the car falls asleep and ignores the charger's later restart; the official app's "Charge now" times out on a sleeping car. Idea: a Charge now button doing the official app's settings write ([contract](renault-contract.md#charge-now)). First: read `ev/settings` once (read-only, outside today's allowance) and confirm the mechanism and the side effect. Unknowns: whether an unchanged write still wakes the car, and how to keep the user's weekly programmes (restore them after charging starts?) |
| Cloudflare Tunnel + Access instead of Tailscale | If VPN-on-phone becomes annoying |

## Rejected (with reasons — do not reintroduce without a new ADR)

| Idea | Why not |
|---|---|
| Python shim importing only the core library | Measured: saves only ~0.3 s of ~2.8 s; adds Python code and tooling to the repo |
| Long-running Python sidecar | Same latency win as a native client but adds a second service, protocol and supervision; native .NET is preferred |
| Using `renault-api status` for polling | 4 Renault calls per poll (incl. GPS) vs 1; slower and riskier for rate limits |
| Backend status cache / request coalescing | One user, one device; adds staleness bugs for no gain |
| Refetch on window focus / reconnect / drawer open | Minimise Renault calls; the refresh FAB is one tap away |
| Disabling HVAC start on low battery | The threshold rule is unverified and battery data may be old; warn instead |
| Server-side command confirmation (long request / SSE) | 60 s+ requests break on phones and proxies; stateless backend is simpler to test |
| App-level authentication | Network-level access control suffices for a single user |
| Wretch | `openapi-fetch` gives compile-time checking of paths, params, bodies and responses |
| FluentAssertions | Commercial licence since v8; plain `Assert` suffices |
