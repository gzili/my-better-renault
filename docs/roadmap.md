# Roadmap

Each milestone is a vertical slice an agent can finish and verify in one session. Work them in
order; a milestone is done when its "Done when" holds, `./scripts/check.ps1` passes, and the
doc specs it implemented are pruned ([Documentation rules](../AGENTS.md#documentation-rules)).

## M0 — Documentation ✅

This doc set: `AGENTS.md` files, product, architecture, CLI contract, deployment, roadmap, ADRs.

## M1 — Probes and fixtures (user-driven)

The user runs the commands; an agent sanitizes outputs into `tests/fixtures/` and updates
[renault-cli-contract.md](renault-cli-contract.md). Agents never send car commands themselves.

- [ ] Target temperature: `--log` shows `--temperature` in the request body; Renault's response to 17 and 26 (reveals the real accepted range); 18 vs 25 sessions to see whether the car honours it.
- [ ] Request bodies of `hvac start` and `hvac cancel` (sanitized, from `--log`).
- [ ] Battery timestamp: run `battery-status`, note the actual local time — is it local time labelled `Z`?
- [ ] Error fixtures: invalid/expired login, wrong VIN, Renault unavailable; rate limiting if it can be provoked safely.
- [ ] Broken install stderr: e.g. a venv with `renault-api` but without the `[cli]` extra (needs no car). Decides whether a crashing install maps to `cli_unavailable`.
- [ ] Success fixtures: `battery-status`, `hvac start`/`cancel` (`{}`). (`hvac-status` on/off: done.)

**Done when:** fixtures exist for every success case and at least the auth error; the contract's
"Errors" and "Open probes" sections are updated; the classifier rules for `auth_required` (and
`rate_limited` if captured) are written into the contract.

Not blocking M2–M3: they can start with success fixtures; the classifier is completed when error
fixtures land.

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

## M8 — Battery slice

Three sub-slices, each finished and checked on its own, in order (the view can run in parallel
with the backend).

- [ ] **Backend.** The M1 `battery-status` success fixture (user-captured, sanitized) in
  `tests/fixtures/`; Kamereon DTOs and the battery mapping (test-first); `GetBatteryStatusAsync` on
  `IRenaultClient`/`CliRenaultClient`; `GET /api/battery/status` with endpoint tests on the
  fixture-driven fake runner; `FakeRenaultCli` simulator serving the battery path from the fixture
  (with its state knobs documented in `Simulator.cs`); `openapi.json` and `schema.d.ts` regenerated.
- [ ] **Frontend: battery card view** (needs design input). Pure view, stories for every state
  (loading, loaded, partial/unknown values, failed first load with Retry, refreshing),
  `*.examples.ts`, view tests (per-state rendering + axe). Done when the user has approved the
  design in Storybook.
- [ ] **Frontend: battery wiring.** Battery status query and card shell in the home page's
  battery slot (above the HVAC control); the refresh FAB covers the battery query; the HVAC shell feeds the battery level to
  the Start drawer's existing low-battery warning; battery invalidated once at the end of a command
  (`confirmed` or `unconfirmed`). Smoke-tested against the simulated car.

## M9 — Deployment and PWA ✅

`scripts/deploy.ps1` (+ `-Rollback`), web manifest + app icon, first deployment. Installed on the
phone; a real start → confirmed → stop → confirmed cycle works.

## Later (not scheduled)

| Idea | Trigger / notes |
|---|---|
| **Native .NET Renault client** (`HttpRenaultClient`: Gigya auth + Kamereon over `HttpClient`) | When CLI latency (~2.8 s/call) annoys in daily use, or Python causes trouble on the Pi. Removes Python entirely; ~0.5 s per call. Supersedes ADRs 0001/0002; requires a token store in the app and tracking upstream `renault-api` fixes. Possibly introduce an `IKamereonClient` transport below it |
| Adaptive confirmation polling | Poll faster/slower by command type or car state. Caveat: timestamp age does not reliably indicate a sleeping car (change-driven reporting) |
| Battery timestamp display | After the M1 probe settles its timezone |
| Shorter manifest `short_name` | The launcher truncates "Better Renault" to "Better Ren…". "MBR" was rejected (reads as Master Boot Record); pick when a good name comes up |
| Light mode | Fill light token values + toggle; semantic-tokens rule keeps it cheap |
| E2E tests (Playwright) | When there is more than one screen |
| More features (charging state, schedules) | New slices under `Features/` |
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
