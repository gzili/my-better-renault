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

Frontend milestones (M5–M7) build each feature component as a shell plus a pure view, with view
stories and both test layers ([ADR 0007](adr/0007-storybook-workbench-and-pure-views.md)).

## M5 — Frontend: HVAC status

HVAC control showing status (skeleton, on/off/unknown/no-status states, outside temperature,
"last reported" and "checked" times), global blocking error handling + blocked screen, refresh
FAB, home page layout.

## M6 — Frontend: HVAC commands

`command-machine.ts` (test-first), `use-hvac-command.ts` polling loop, Start drawer (stepper,
last temperature in `localStorage`), Stop drawer, `aria-live` announcements, unconfirmed state and
copy.

## M7 — Battery slice

Backend `GET /api/battery/status` (mapping test-first), frontend battery card, low-battery warning
in the Start drawer, battery invalidation at the end of a command.

## M8 — Deployment and PWA

`scripts/deploy.ps1` (+ `-Rollback`, `deploy.example.json`), web manifest + app icon (custom,
simple, no Renault branding), first real deployment following [deployment.md](deployment.md).

**Done when:** the app runs on the Pi behind `tailscale serve`, is installable on the phone, and a
real start → confirmed → stop → confirmed cycle works (run by the user).

## Later (not scheduled)

| Idea | Trigger / notes |
|---|---|
| **Native .NET Renault client** (`HttpRenaultClient`: Gigya auth + Kamereon over `HttpClient`) | When CLI latency (~2.8 s/call) annoys in daily use, or Python causes trouble on the Pi. Removes Python entirely; ~0.5 s per call. Supersedes ADRs 0001/0002; requires a token store in the app and tracking upstream `renault-api` fixes. Possibly introduce an `IKamereonClient` transport below it |
| Adaptive confirmation polling | Poll faster/slower by command type or car state. Caveat: timestamp age does not reliably indicate a sleeping car (change-driven reporting) |
| Battery timestamp display | After the M1 probe settles its timezone |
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
