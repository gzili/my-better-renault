# AGENTS.md

Entry point for AI agents working in this repository. Read it fully before any task.
Scoped rules live next to the code — read the one for the area you touch:

- Backend: [src/MyBetterRenault.Api/AGENTS.md](src/MyBetterRenault.Api/AGENTS.md)
- Frontend: [src/web/AGENTS.md](src/web/AGENTS.md)

## What this is

**My Better Renault** — a small self-hosted web app that controls the climate preconditioning
(HVAC) of one Renault 5 E-Tech and shows its battery level, replacing the official app whose
remote commands time out with "no vehicle response" even when the car obeys.

- ASP.NET Core backend that calls Renault's Gigya and Kamereon APIs over HTTP. The community [`renault-api`](https://github.com/hacf-fr/renault-api) Python CLI is only the login tool: it writes the credential file the backend reads.
- React SPA served by the same process.
- Runs on a Raspberry Pi 3B+ (32-bit DietPi, 1 GB RAM), reached through Tailscale.
- Single user, single car, no app-level auth — access is controlled by network exposure.

## Status

M0 and M2–M10 done, M1 probes still open, M11 (charge state) built against the simulator, M12 (battery levels) built against the simulator: the app runs on the Pi and is installed on the phone; the backend serves HVAC status, start and stop and battery status with the charge state, and reads and changes the reserve level and charge limit; the home page shows the
battery overview and the live HVAC status with the refresh FAB, starts and stops HVAC through the drawers and confirms the
outcome by polling, shows and saves the battery levels in a card behind the bolt button, and blocking errors replace it with the blocked screen. Implementation follows [docs/roadmap.md](docs/roadmap.md) milestone by milestone.

M10 (native Renault client) is deployed (2026-12-13): the app runs on the native client
everywhere, Development on the HTTP simulator, and `/health` backs the deploy smoke check. Status
reads work against the real car; the user's real start/stop cycle on the Pi is still open
([roadmap](docs/roadmap.md#m10--native-renault-client)).

## Map

| Path | Contents |
|---|---|
| [docs/product.md](docs/product.md) | Problem, v1 scope, UX states, copy, non-goals |
| [docs/architecture.md](docs/architecture.md) | Components, flows, HTTP API, error contract, fetch rules |
| [docs/renault-contract.md](docs/renault-contract.md) | Everything about Renault: the credential file, Gigya and Kamereon requests, payloads, quirks, error rules, fixtures |
| [docs/deployment.md](docs/deployment.md) | Pi provisioning, Tailscale, systemd, deploy and rollback |
| [docs/roadmap.md](docs/roadmap.md) | Milestones, open probes, later ideas, rejected ideas |
| [docs/adr/README.md](docs/adr/README.md) | Index of architecture decision records |
| `src/MyBetterRenault.Api/` | Backend; also serves the built SPA |
| `src/web/` | Frontend (Vite + React) |
| `tests/MyBetterRenault.Api.Tests/` | xUnit tests |
| `tests/FakeRenault/` | Simulated Renault over HTTP for Development and the endpoint tests ([ADR 0010](docs/adr/0010-development-runs-against-a-simulated-renault.md)), with the committed fake credential file |
| `tests/fixtures/` | HTTP response fixtures with provenance metas (our car's captures, renault-api's under `upstream/`), shared by backend and frontend tests and the simulated car |
| `scripts/` | `check.ps1`, `format-json.cs` (lays out JSON in C# raw strings, run by `check.ps1`), `deploy.ps1` (and its `deploy.example.json` template) |
| `.github/workflows/ci.yml`, `.gitleaks.toml` | CI: backend, frontend and secret-scanning jobs |
| `.claude/` | Shared Claude Code permissions (car commands denied), the Prettier hook, preview launch configs |

**Upstream knowledge:** [renault-api](https://github.com/hacf-fr/renault-api)'s source is the
reference for anything Renault: endpoints and quirks per model (`kamereon/models.py`), payloads,
fixtures, the official app's gateway (`docs/myr-gateway.rst`). If a clone is among your working
directories (the user adds it through the gitignored `.claude/settings.local.json`), read it before
planning a feature or checking an assumption, and name the commit or version you relied on.
Otherwise ask the user for it.

## Stack (settled — do not swap without asking)

- **Backend:** .NET 10, ASP.NET Core minimal APIs, built-in minimal-API validation (`AddValidation()` + Data Annotations), `ProblemDetails`, `Microsoft.AspNetCore.OpenApi` with build-time document generation, xUnit v3 with plain `Assert`, `Microsoft.Extensions.Diagnostics.Testing` (`FakeLogger`) for log assertions.
- **Frontend:** React 19, TypeScript (strict), Vite, React Router (declarative mode), TanStack Query, `openapi-fetch` + `openapi-typescript`, Tailwind CSS v4, shadcn/ui (Radix), `lucide-react`, Vitest + React Testing Library + MSW + `vitest-axe`, Storybook (workbench only, [ADR 0007](docs/adr/0007-storybook-workbench-and-pure-views.md)), ESLint, Prettier.
- **Tooling:** pnpm (pinned via `packageManager`), Node 26 LTS, `.slnx` solution, central package management, CSharpier for C# and project files (local .NET tool, pinned in `dotnet-tools.json`).

## Commands

All commands run from the repository root in PowerShell.

| Purpose | Command |
|---|---|
| Full check (definition of done); formats the code in place | `./scripts/check.ps1` |
| Scoped check while iterating | `./scripts/check.ps1 -Scope backend` / `-Scope frontend` |
| Run the simulated Renault (dev, start first) | `dotnet run --project tests/FakeRenault` (agents: `preview_start` `fake-renault`) |
| Run backend (dev, simulated car) | `dotnet watch --project src/MyBetterRenault.Api` (agents: `preview_start` `api`, see below) |
| Run frontend (dev, proxies `/api`) | `pnpm --dir src/web dev` (agents: `preview_start` `web`) |
| Run Storybook (component workbench) | `pnpm --dir src/web storybook` |
| Regenerate frontend API types | `pnpm --dir src/web api:generate` |
| Add a shadcn component | `pnpm --dir src/web dlx shadcn@latest add <name>` |
| Deploy to the Pi | `./scripts/deploy.ps1` — **only when the user asks** |

## Definition of done

1. `./scripts/check.ps1` (scope `all`) passes. Scoped runs are for iterating only.
2. New behaviour has tests; logic is written test-first (see Testing rules).
3. Generated files are regenerated, never hand-edited: `src/MyBetterRenault.Api/openapi.json`, `src/web/src/api/schema.d.ts`.
4. If behaviour or architecture changed, the living docs (`docs/*.md`, the `AGENTS.md` files) are updated in the same change, and doc specs that the change implemented are pruned (see Documentation rules).
5. The final summary states what changed, how it was verified, what was **not** verified, and any changed test expectation with its reason. Say whether the change was run against the simulated car; never claim it was verified against the real car — that is the user's step.

## Hard rules

### The car

- **Never run a `renault-api` command that acts on the car** (`hvac start`, `hvac cancel`, `charge …`, `http post …`, anything not read-only) unless the user asked for it in the current conversation. `.claude/settings.json` denies the common forms; the rule applies to every form (`uv run renault-api …`, full paths, scripts).
- Read-only `renault-api` calls only when the user asks (e.g. fixture capture). They are never pre-approved. Only the endpoints the app uses: `hvac-status`, `battery-status` and `soc-levels` via `http get`. **Never** `renault-api status`, location endpoints, or anything that returns GPS coordinates.
- The app never runs the CLI; only the user does, by hand, to log in.
- Tests never use the real credential file or reach Renault. The test host always points `Renault:CredentialFile` at the simulator's fake file and plugs the simulator into both HTTP clients.
- **The app you run is always the simulated car.** Never launch the backend with the `real-car` launch profile, and never set `Renault:CredentialFile` (or `Renault__CredentialFile`) anywhere: not in config files, `appsettings.*.local.json`, the environment or a command line. Only the `real-car` profile, run by the user, points it at the real file ([ADR 0010](docs/adr/0010-development-runs-against-a-simulated-renault.md)).
- **`/health` is free to call** (curl or the browser): it reads the credential file and at most fetches a Gigya JWT, never Kamereon, so it never reaches the car. `deploy.ps1`'s smoke check uses it too.
- Start the backend only through `preview_start` `api`. If it reports port 5080 taken by a process it didn't start, stop and tell the user: the frontend would proxy to a backend that may be on the real car. Never verify against a backend you didn't launch that way.

### Private data — this repository is public

Never write any of these into any file, commit message, or test name: VIN, Renault account ID,
e-mail, GPS coordinates, tailnet name or `*.ts.net` hostname, the Pi's IP or SSH host, tokens,
raw `--log` output. When the user pastes real output, sanitize it before it goes anywhere:

| Real value | Replace with |
|---|---|
| VIN | `VF1AAAAA000000000` |
| Account ID | `ACCOUNT_ID` |
| GPS coordinates, location blocks | remove entirely |
| Tokens, cookies, API keys | remove entirely |

Private deploy settings live in the gitignored `scripts/deploy.local.json`.

### Git

- By default, leave all changes uncommitted in the working tree; the user reviews them in their IDE.
- Create or switch branches, commit, or push **only when the user explicitly asks in the current
  conversation**, and only the operations they asked for. A request to commit does not imply a push.
- Never force-push or rewrite pushed history unless the user asks for exactly that.
- Commit messages follow the private-data rules above.

### Process

- Throwaway implementation plans go in the gitignored `.plans/` (e.g. `.plans/m3.md`). They are snapshots, never authoritative: where a plan and the living docs disagree, the docs win. Durable decisions move into the docs, ADRs or tests before the milestone is done.
- pnpm only. Never run `npm install`/`yarn`, never create `package-lock.json` or `yarn.lock`.
- Ask before adding a dependency that is not part of the stack above.
- `deploy.ps1`, `ssh`, `scp` to the Pi: only on explicit request.
- If a task would contradict an accepted ADR or a settled rule in these docs, **stop and ask** instead of deviating.
- Do not add data-fetch triggers beyond those listed in [docs/architecture.md](docs/architecture.md#frontend-data-fetching) without asking.

## Verifying against the simulated car

Optional. Use it for what the tests cannot see: the Vite proxy, real JSON over the wire, real HTTP
between the backend and the simulator, polling over real seconds. Smoke the path you changed (the
happy path, plus at most the scenario the change is about); don't replay the state matrix the
tests already cover.

- `preview_start` `fake-renault`, then `api`, then `web`, then drive the app in the browser pane.
  Without the simulator every call fails with `upstream_error`.
- Before driving the app, `http://127.0.0.1:5080/health` must say `"target":"simulated"`. Anything
  else: stop and tell the user.
- The car's state is `.fake-car/state.json` (gitignored). Starting the simulator resets it to the
  defaults (HVAC off); API restarts (`dotnet watch` rebuilds included) keep it.
- Steer scenarios by editing that file; each request re-reads it. The knobs (state, confirmation
  delay, a car that ignores commands, latency, JWT lifetime, queued failures per service) are
  documented on [`CarState`](tests/FakeRenault/CarState.cs).
- Requests take 500 ms, between real Kamereon's fast and slow cases. Set `"latencyMs": 0` for faster loops.
- The frontend retries a failed status query once: queue two `failNext` entries to see the error.
- The simulator answers anything outside the Renault contract with 400 and the reason (logged by
  the simulator, `upstream_error` in the UI); if that happens, the backend is sending something
  real Renault wouldn't get.

## Testing rules

- **Test-first for logic:** Kamereon → API mapping, Renault error classification, credential-file reading, JWT caching, log redaction, request validation, and the frontend command state machine. Write the failing test from the spec in these docs, then implement. UI layout and wiring are exempt.
- **Never change an existing test's expected values to make it pass** without calling it out explicitly, with the reason, in your summary.
- Fixtures are sanitized captures from our car, or renault-api's own fixtures under `tests/fixtures/upstream/`; never invent fields or values. If a fixture you need does not exist, ask the user to capture it.
- No end-to-end (Playwright) tests in v1.

## Documentation rules

Docs hold what the code cannot: intent, constraints, the reasons behind non-obvious choices,
rejected options, and facts about systems outside this repository (Renault, the CLI, the Pi).
Code, tests and tooling hold how things are built.

- **Litmus test for every line:** would an agent reading the code and tests get this wrong without it? If not, delete the line.
- **One home per fact.** Every other place links to it instead of restating it. Values that must exist in code (error codes, constants) are mirrored from their doc owner, not described again elsewhere.
- **Specs are temporary.** Detailed specs for unbuilt work (state tables, copy, JSON shapes, constant values) are fine until their milestone lands. When it lands, the tests become the spec (behavioural test names), and the doc keeps the intent, the non-obvious constraints and a link to the tests.
- **Don't describe what the code shows:** folder trees, file lists, config values, defaults, schemas. Describe the conventions that decide where new code goes.
- **Prefer enforcement to prose.** If lint, an analyzer, a test or `check.ps1` can enforce a rule, enforce it there with an error message that explains the fix, and drop the prose.
- **Keep the why.** A surprising choice an agent might "fix" back gets its reason in the doc that owns the fact, or as a comment at that spot in the code.
- **Code comments pass the same litmus test.** A comment says what the code at that spot cannot: a reason, a constraint, or a trap someone might "fix" (`public on purpose: the validation generator skips internal types`). Not:
  - what names and code already show (`StopHvacAsync` passing `"cancel"` needs no "stop means cancel");
  - a fact another place owns: state the reason once, where it is enforced (the `IRenaultClient` remarks, not every caller), or link to the doc that owns it.

## Architecture decision records

- For routine work the living docs are enough; do not read every ADR.
- Before changing something an ADR covers, read that ADR (via [the index](docs/adr/README.md)). Never act on a superseded ADR.
- Changing a decision means a **new** ADR that supersedes the old one **completely** (restating what still holds), the old one's status line updated, and the living docs updated in the same change.

## Cross-cutting conventions

- UI text is English and hard-coded (no i18n library).
- Our HTTP API speaks product language (`stop`), not Renault's (`cancel`); translation happens in the backend.
- Renault's field names never leak into our public API (`openapi.json` diffs make leaks visible).
  One deliberate exception: `internalTemperature`, passed through under Renault's name because what
  it measures is unsettled ([contract](docs/renault-contract.md#internaltemperature-meaning-unsettled)).
  Rename it only when the probe settles its meaning.
- Names say what a thing is or does in plain words, not jargon or abbreviations: `OperationTimeout`, not `Budget`; a JWT `fetch`, not `mint`; `IssuedAt`, not `Iat`. A name also says what kind of thing it is (`StrictJsonOptions`, not `StrictJson`). Wire DTOs keep the service's field names, except for opaque abbreviations, which get a readable name plus `[JsonPropertyName]`.
