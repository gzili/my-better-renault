# Frontend — AGENTS.md

Scoped rules for `src/web`. The root [AGENTS.md](../../AGENTS.md) always applies too. Behaviour
is specified in [docs/product.md](../../docs/product.md) and
[docs/architecture.md](../../docs/architecture.md).

## Layout

```
src/web/
├─ index.html, vite.config.ts, tsconfig*.json, eslint.config.js, .prettierrc, components.json, package.json
├─ public/                       manifest.webmanifest, app icons (the only hand-made SVG/PNG assets)
└─ src/
   ├─ main.tsx                   mounts providers: QueryClientProvider, BrowserRouter
   ├─ app/
   │  ├─ app.tsx                 routes (one for now)
   │  ├─ query-client.ts         QueryClient with global defaults + global error handling
   │  ├─ blocked-state.ts        tiny external store: blocked error code or null
   │  └─ blocked-screen.tsx
   ├─ pages/
   │  └─ home-page.tsx           composes features + refresh FAB; layout only, no logic
   ├─ features/
   │  ├─ hvac/
   │  │  ├─ queries.ts           hvacStatusQuery, start/stop mutations
   │  │  ├─ command-machine.ts   pure reducer (+ command-machine.test.ts, written first)
   │  │  ├─ use-hvac-command.ts  hosts the reducer + polling loop
   │  │  ├─ hvac-control.tsx, start-drawer.tsx, stop-drawer.tsx
   │  └─ battery/
   │     ├─ queries.ts
   │     └─ battery-card.tsx
   ├─ api/
   │  ├─ client.ts               openapi-fetch client + middleware
   │  ├─ unwrap.ts               throws ApiError on error responses
   │  ├─ api-error.ts            ApiError carrying the ProblemDetails `code`
   │  └─ schema.d.ts             GENERATED from ../MyBetterRenault.Api/openapi.json — never edit
   ├─ components/
   │  ├─ ui/                     shadcn-generated (our code now; edit sparingly)
   │  └─ refresh-fab.tsx         shared app components
   ├─ lib/                       cn(), relative-time and Intl formatting
   └─ test/                      setup.ts, MSW handlers, fixture helpers
```

## Conventions

- **File names are kebab-case**, always (`hvac-control.tsx` exports `HvacControl`). Development is on Windows (case-insensitive) and CI on Linux (case-sensitive); lowercase-only names make case-rename bugs impossible.
- **Named exports only.** Default exports only where a tool requires them (`vite.config.ts`, `eslint.config.js`).
- **No barrel files** (`index.ts` re-exports). Import from the defining file.
- **Imports use the `@/` alias** (→ `src/`), never `../../`.
- **Cross-feature rule:** a feature may import another feature's `queries.ts` (e.g. HVAC reads `batteryStatusQuery`), never its components. Composition happens in `pages/`.
- Tests sit next to the code (`*.test.ts(x)`).
- TypeScript `strict` + `noUncheckedIndexedAccess`. No `any`; no non-null `!` to silence the compiler.

## API access

- All HTTP goes through `api/client.ts` (`openapi-fetch`, typed by `schema.d.ts`) wrapped in `unwrap()`. Components and hooks never call `fetch` directly.
- `unwrap()` throws `ApiError` (status + ProblemDetails `code`) on error responses, so TanStack Query sees failures.
- After a backend API change: rebuild the backend (regenerates `openapi.json`), then `pnpm api:generate`. Never hand-edit `schema.d.ts`.

## Server state (TanStack Query)

- Global defaults in `app/query-client.ts`: `staleTime: Infinity`, `refetchOnWindowFocus: false`, `refetchOnReconnect: false`.
- **Fetch triggers — the complete list:** page load, the refresh FAB, HVAC confirmation polling, and the battery invalidation at the end of a command. Do not add triggers (no focus refetch, no intervals, no refetch on drawer open) without asking.
- Query keys: `["hvac", "status"]`, `["battery", "status"]`.
- No load ordering between the two queries; each component shows its own skeleton.
- **Retries:** queries retry at most once, only for `upstream_error`/`upstream_timeout`. Never retry `cli_unavailable`, `auth_required`, `rate_limited`, `busy`, `validation`. Mutations never retry.
- **Global blocking errors:** `QueryCache`/`MutationCache` `onError` set the blocked state for `cli_unavailable` and `auth_required`; `app.tsx` then renders `blocked-screen.tsx` instead of the page (with the SSH recovery hint for `auth_required`).
- The refresh FAB calls `queryClient.refetchQueries({ queryKey: … }, { cancelRefetch: false })` for both queries — the default would abort an in-flight poll and the backend would kill that CLI process.

## HVAC command state machine

Specified in [docs/architecture.md](../../docs/architecture.md#command-confirmation) and
[docs/product.md](../../docs/product.md#hvac-control-states). Implementation rules:

- `command-machine.ts` is a **pure reducer** (no timers, no I/O) with an exhaustive discriminated-union state. Written test-first.
- `use-hvac-command.ts` hosts it with `useReducer` inside the HVAC control and runs the polling loop: the next poll is scheduled **5 s after the previous poll settles** (`setTimeout`, not `setInterval`/`refetchInterval`), for a window of 60 s measured from the `202`.
- Confirmation rule: `lastUpdateTime` strictly later than the baseline captured before sending **and** `state` equals the target. Compare parsed instants, never strings.
- On `confirmed` or `unconfirmed`, invalidate `["battery"]` once.
- Constants (`POLL_GAP_MS = 5000`, `CONFIRM_WINDOW_MS = 60000`, `MIN_TEMP = 18`, `MAX_TEMP = 25`, `DEFAULT_TEMP = 21`) live in one place in `features/hvac/`.
- Last chosen temperature: `localStorage` key `mbr.hvac.lastTemperature`; ignore values outside 18–25.
- There is no global provider for the command state; nothing outside the HVAC control needs to read it.

## UI

- shadcn/ui components in `components/ui/`, added with the shadcn CLI. Interactions use **`Drawer`** (bottom sheet), not `Dialog`.
- **Dark-only:** `class="dark"` on `<html>`, `color-scheme: dark`, dark `theme-color`. No theme toggle, no system detection.
- **Semantic tokens only** (`bg-background`, `text-muted-foreground`, `border-border`, …). Never raw palette colours (`bg-zinc-900`, `text-white`) — that keeps a future light mode cheap.
- Mobile-first single column, centred, max width ~480 px. Bottom padding so the FAB never covers content.
- Refresh FAB: bottom-right, icon-only (`RotateCw`), spins while `useIsFetching() > 0`.
- Skeletons for initial loads; never a blank screen.
- Times: relative ("last reported 5 min ago", "checked 2 h ago") via `Intl.RelativeTimeFormat` in the browser locale; a ticking hook re-renders them (it never fetches). Temperatures in °C.
- Icons: **`lucide-react` only.** No inline `<svg>` paths in components; if no suitable icon exists, ask. Size with Tailwind (`size-5`), colour via `currentColor`.
- PWA: `manifest.webmanifest` + icons only. **No service worker, no offline caching.**

## Accessibility (WCAG 2.2 AA in practice)

- Contrast AA (4.5:1 text, 3:1 UI). Information that matters is never in `text-muted-foreground`.
- Touch targets ≥ 44×44 px (HVAC control, stepper −/+, FAB, drawer buttons).
- State is never conveyed by colour alone — always text and/or icon.
- One `aria-live="polite"` region announces command phases ("Sending…", "Confirming…", "Climate control is on").
- Icon-only buttons have `aria-label`; decorative icons have `aria-hidden`. The stepper has a real label.
- Respect `prefers-reduced-motion` (`motion-safe:` / `motion-reduce:`).
- Do not replace Radix behaviour (focus trap, focus return, keyboard handling) with custom code.

## Tests

- Vitest + React Testing Library + MSW (network-level mocks, so the real `openapi-fetch` + `unwrap` + TanStack path runs).
- **Query by role and accessible name** (`getByRole("button", { name: "Start" })`). `getByTestId` is not allowed.
- Each key component test includes `expect(await axe(container)).toHaveNoViolations()` (`vitest-axe`).
- The command state machine is tested as a pure reducer; the polling hook with Vitest fake timers.
- MSW responses are built from `tests/fixtures/` shapes mapped to our API, never invented fields.

## Tooling

- pnpm only; Node version from `.nvmrc`.
- Version pins: TypeScript `~6.0` (`typescript-eslint` does not support TypeScript 7 yet) and ESLint 9 (`eslint-plugin-jsx-a11y` does not support ESLint 10 yet). Lift them when those packages catch up.
- shadcn: `radix-nova` style; `cn()` comes from shadcn's `cn` package (re-exported by `lib/utils.ts`). System font stack, no web fonts.
- Relative imports are a lint error (except in `components/ui/`); use `@/`.
- `vitest-axe` 0.1 only types the legacy `Vi` namespace; `src/test/vitest-axe.d.ts` registers its matcher with Vitest. axe's colour-contrast rule cannot run in jsdom (the "HTMLCanvasElement getContext" notice); check contrast by design.
- Prettier formats everything (a Claude Code hook runs it on edited files). ESLint is for correctness only: `typescript-eslint`, `eslint-plugin-react-hooks`, `eslint-plugin-jsx-a11y`; no stylistic rules.
- Scripts: `dev`, `build`, `test`, `lint`, `typecheck`, `format`, `format:check`, `api:generate`, `api:check` (regenerates `schema.d.ts` from the committed `openapi.json` and fails on any difference).
