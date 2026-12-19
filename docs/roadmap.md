# Roadmap

Each milestone is a vertical slice an agent can finish and verify in one session. Work them in
order; a milestone is done when its "Done when" holds, `./scripts/check.ps1` passes, and the
doc specs it implemented are pruned ([Documentation rules](../AGENTS.md#documentation-rules)).

## M0 — Documentation ✅

This doc set: `AGENTS.md` files, product, architecture, CLI contract, deployment, roadmap, ADRs.

## M1 — Probes and fixtures (user-driven)

The user runs the commands; an agent sanitizes outputs into `tests/fixtures/` and updates
[renault-contract.md](renault-contract.md). Agents never send car commands themselves.

Since M10 the app sends the requests itself, so the CLI-era probes (`--log` request bodies, the
broken-install stderr) are moot; the remaining ones are listed in
[the contract's open probes](renault-contract.md#open-probes).

- [ ] Target temperature: Renault's response to 17 and 26 (reveals the real accepted range); 18 vs 25 sessions to see whether the car honours it. Feature flags say it most likely doesn't ([capabilities](renault-contract.md#vehicle-capabilities)).
- [ ] `internalTemperature`: cabin or outside, and which events refresh it ([contract](renault-contract.md#internaltemperature-meaning-unsettled)). Decides the [product question](product.md#open-questions) on the card's label.
- [x] Battery timestamp: UTC.
- [ ] Error captures of our own (`curl`): a garbage JWT, a bogus login token, a wrong VIN, a missing `apikey`. Until then the error rules rest on renault-api's fixtures.
- [ ] Success fixtures: start and stop response bodies, from the app's log on the first real use. (`hvac-status` on/off, `battery-status` unplugged: done.)

**Done when:** fixtures exist for every success case and at least the auth errors; the contract's
"Errors" and "Open probes" sections are updated.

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

## M10 — Native Renault client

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

Open: deployed and reading the real car since 2026-12-13; the real start → confirmed → stop →
confirmed cycle waits until the car is back from the repair shop. The CLI rollback path
(`Renault__CliPath` in the Pi's unit) was retired without waiting for it, on 2026-12-13.

**Done when:** the simulated car passes a start → confirmed → stop → confirmed cycle with both
cards loading in parallel. The same cycle on the Pi is the open check above.

## M11 — Charge state

The battery card says whether the car is plugged in and charging, and how long a charge has left:
`chargeState` and `chargeTimeRemaining` on `GET /api/battery/status`, and a charge line with a
state icon under the range, only while plugged in. Built while the car is at the
repair shop, so only unplugged and charge ended are captured from our car
([mapping and evidence](renault-contract.md#charge-state)).

Open, once the car is back: the charge-state captures in
[the contract's open probes](renault-contract.md#open-probes), then mapping what they show.

**Done when:** the simulated car shows every charge state on the card, and the mapping, the
degrading charge fields and the remaining time are covered by tests.

## M12 — Battery levels

Show and change the reserve level (below it, scheduled preconditioning no longer starts) and the
charge limit, as the official app does ([contract](renault-contract.md#battery-levels)).

- [x] Backend and simulated car: `GET` and `PUT /api/battery/levels`.
- [ ] Real-car check: the battery-levels [open probe](renault-contract.md#open-probes), once the car is back.
- [ ] Frontend: its own control, not in the battery overview's stats row. Design and fetch triggers are still to be agreed.
  - A change is confirmed when `lastUpdateTime` has moved since before the save **and** both levels match what was sent, as for [HVAC commands](architecture.md#command-confirmation).
  - Save is disabled while nothing has changed: an unchanged save may never move the timestamp, so it could never confirm.

**Done when:** a level changed in the app is confirmed on the simulated car, and the real-car check is done.

## Later (not scheduled)

| Idea | Trigger / notes |
|---|---|
| Adaptive confirmation polling | Poll faster/slower by command type or car state. Caveat: timestamp age does not reliably indicate a sleeping car (change-driven reporting) |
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
