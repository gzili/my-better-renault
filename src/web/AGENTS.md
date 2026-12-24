# Frontend — AGENTS.md

Scoped rules for `src/web`. The root [AGENTS.md](../../AGENTS.md) always applies too. Behaviour
is specified in [docs/product.md](../../docs/product.md) and
[docs/architecture.md](../../docs/architecture.md).

## Structure

- `src/main.tsx` mounts the providers (`QueryClientProvider`, `BrowserRouter`) and nothing else.
- `src/app/` holds app-wide concerns: routes, the query client, the blocked state and blocked screen, the refresh FAB.
- `src/pages/` composes features into screens: no logic of its own. A page may call a feature's hook to share its state between that feature's components (`useHvacCommand`, `useBatteryLevelsCommand`).
- `src/features/<feature>/` holds a feature's components, hooks and logic. Its `queries.ts` (query options and mutations) is the only file other features may import. Feature components are split into shell and view (see [Views and stories](#views-and-stories)).
- `src/commands/` holds what every "send, then wait for the car" command shares: the state machine, the polling hook, the outcome alert and the progress copy. Features depend on it, never the reverse (its tests borrow climate's queries).
- `src/api/` holds the `openapi-fetch` client, `unwrap()`, `ApiError` and the generated `schema.d.ts`.
- `src/components/ui/` is shadcn-generated (our code now; edit sparingly); `src/components/` holds shared app components.
- `src/lib/` holds small helpers (`cn()`, time and number formatting); `src/test/` holds test setup and MSW.
- `public/` holds the web manifest and app icons, the only hand-made SVG/PNG assets, plus Renault's images in the gitignored `renault/` ([why](../../docs/deployment.md#car-illustration)).

## Conventions

- **Cross-feature rule:** a feature may import another feature's `queries.ts` (e.g. HVAC reads the battery query), never its components. Composition happens in `pages/`.
- Tests sit next to the code (`*.test.ts(x)`).
- Enforced by tooling, so not repeated here: kebab-case file and folder names, named exports only, no barrel (`index`) files, `@/` imports instead of relative paths, no direct `fetch`, no inline `<svg>`, exhaustive `switch` over unions, no `any`, no non-null `!`, no `getByTestId`, no raw palette colours (see `eslint.config.js` and `tsconfig.app.json`).

## API access

- All HTTP goes through `api/client.ts` wrapped in `unwrap()`.
- After a backend API change: rebuild the backend (regenerates `openapi.json`), then `pnpm api:generate`. Never hand-edit `schema.d.ts`.

## Server state (TanStack Query)

- Fetch triggers are a closed list: [architecture.md](../../docs/architecture.md#frontend-data-fetching). Global defaults and the retry policy live in `app/query-client.ts`; per-code blocking and retry behaviour is in [the error table](../../docs/architecture.md#errors).
- Query keys: `["hvac", "status"]`, `["battery", "status"]`, `["battery", "levels"]`.
- `BatteryLevelsCard` must only be mounted while its card is open: the mount is the fetch trigger. Its query never expires from the cache (`gcTime`), or reopening would fetch again.
- No load ordering between queries; each component shows its own skeleton.
- **Global blocking errors:** `QueryCache`/`MutationCache` `onError` set the blocked state (`app/blocked-state.ts`, one instance per app, created in `main.tsx`) for blocking codes; `app.tsx` then renders the blocked screen instead of the page. Shells never show blocking codes (`toDisplayErrorCode` returns `null`).

## Command state machine

The behaviour (states, confirmation rule, cadence, window) is specified in
[architecture.md](../../docs/architecture.md#command-confirmation) and
[product.md](../../docs/product.md#climate-states). Implementation rules:

- `command-machine.ts` is a **pure reducer** (no timers, no I/O) with an exhaustive discriminated-union state. Written test-first; its tests are the detailed spec once it exists.
- `use-command.ts` hosts it with `useReducer` and runs the polling loop with a `setTimeout` chain, never `setInterval`/`refetchInterval`. Those fire at a fixed rate from mount; TanStack absorbs ticks that land during an in-flight fetch, so the gap after a slow Renault call jitters instead of being measured from the response.
- Compare parsed instants, never timestamp strings.
- A feature adds a command with a module-level `CommandDefinition` and a thin hook around `useCommand` (`use-hvac-command.ts`), which owns the feature's extra effects. `matchesCommand` compares values only; the machine owns the timestamp half of the rule, so no feature can forget it.
- Each command is independent: its own machine, polling loop and status query.
- Timing constants live in `commands/command-constants.ts`, temperature constants in `features/hvac/hvac-constants.ts`; their values come from the docs above.
- Last chosen temperature: `localStorage` key `mbr.hvac.lastTemperature`, written by the button shell when Start is tapped (not on stepper changes or Cancel); ignore values outside the allowed range.
- The button shell (`hvac-button.tsx`) feeds both drawers (saved temperature, battery level, threshold). Drawers must not read queries themselves: a drawer mounts on open, and mounting a `useQuery` whose last fetch failed refetches, which would add a fetch trigger.
- `HomePage` calls each command hook (`useHvacCommand`, `useBatteryLevelsCommand`) **once** and passes it down to that feature's button and card. Never call it a second time: each call is its own state machine and polling loop. One layer of props doesn't justify a provider.

## Views and stories

Why: [ADR 0007](../../docs/adr/0007-storybook-workbench-and-pure-views.md). Storybook is a workbench, not a test runner.

- A feature component that uses hooks for data or outside state is a **shell** (`hvac-card.tsx`) rendering a **view** (`hvac-card-view.tsx`) that takes plain props. A component that needs no such hooks is already a view: it gets no shell and no `-view` suffix (`start-drawer.tsx`), but the same stories, examples and tests.
- **Views are pure:** no queries, no clock, no `localStorage`. The shell passes `now` (from the ticking hook) and stored values in.
- Views may keep ephemeral UI state (stepper value), seeded from `default*` props (`defaultTemperature`), so every visually distinct state is reachable through props. A drawer's open state is controlled (`open`/`onOpenChange`) because the button that opens it lives in another view.
- Stories sit next to the component (`*.stories.tsx`) for: every view, one story per UX state; shared components with more than one visual state; each `components/ui/` primitive the app uses (one grid of variants). No stories for pages or shells.
- `*.examples.ts` holds example props shared by a view's stories and tests: our API types, illustrative values, never Renault field names. Unlike `tests/fixtures/`, these are not captured output. Times are offsets from a fixed `EXAMPLE_NOW`.
- `.storybook/preview.tsx` already renders every story dark, inside `PageColumn`, at phone width; stories add no theme or layout wrappers. A screen that renders its own `PageColumn` (the blocked screen) sets `parameters: { pageColumn: false }`.
- Autodocs is off. A story with an open `Drawer` portals to `<body>`; that is expected.

## UI

- shadcn/ui components in `components/ui/`, added with the shadcn CLI. Interactions use **`Drawer`** (bottom sheet), not `Dialog`.
- **Dark-only:** `class="dark"` on `<html>`, `color-scheme: dark`, dark `theme-color`. No theme toggle, no system detection. Semantic tokens only (`bg-background`, `text-muted-foreground`, …) keep a future light mode cheap.
- Mobile-first single column (`components/page-column.tsx`), shared by pages and the Storybook preview.
- Refresh FAB: view and shell in `app/` (it refetches both features, so it belongs to neither). Shows the shared busy icon (`Spinner`, as the action button) while `useIsFetching() > 0`; never disabled.
- Skeletons for initial loads; never a blank screen.
- Times and numbers are formatted with the `"en"` locale, not the browser's: the copy is hard-coded English, and a browser locale would mix languages in one line. Relative times come from `lib/format-time-ago.ts`; a ticking hook re-renders them (it never fetches). Temperatures in °C.
- Icons: **`lucide-react`**. An icon it lacks goes in `components/icons/`, built with Lucide's `createLucideIcon` and naming its source and licence; ask before adding one. Size with Tailwind (`size-5`), colour via `currentColor`. The battery meter is not an icon: it is built from `div`s because it fills to the level, which Lucide's stepped batteries can't.
- PWA: `manifest.webmanifest` + icons only. **No service worker, no offline caching.**

## Accessibility baseline

The only user is sighted and uses the app indoors, so the baseline is ordinary platform norms plus what role-based tests need. Screen-reader-only work (live announcements, `sr-only` text) is out of scope.

- Contrast AA (4.5:1 text, 3:1 UI).
- Touch targets ≥ 44×44 px (action button, stepper −/+, FAB, drawer buttons).
- State is never conveyed by colour alone — always text and/or icon.
- Icon-only buttons have `aria-label`; decorative icons have `aria-hidden`. The stepper has a real label.
- No `prefers-reduced-motion` handling (`motion-safe:` / `motion-reduce:`): the user wants motion and never sets it. Don't add it or mention it in plans.
- Do not replace Radix behaviour (focus trap, focus return, keyboard handling) with custom code.

## Tests

- Vitest + React Testing Library + MSW (network-level mocks, so the real `openapi-fetch` + `unwrap` + TanStack path runs).
- **One owner per fact:** view tests (props from `*.examples.ts`) own per-state rendering and the axe check; shell tests (MSW) cover wiring only: data reaches the view (loading, loaded, error) and actions reach the API.
- Query by role and accessible name (`getByRole("button", { name: "Start" })`).
- Each key component test includes `expect(await axe(container)).toHaveNoViolations()`. axe's colour-contrast rule cannot run in jsdom (the "HTMLCanvasElement getContext" notice); contrast is checked by design.
- The command state machine is tested as a pure reducer; the polling hook with Vitest fake timers.
- MSW responses are built from `tests/fixtures/` shapes mapped to our API, never invented fields (`test/api-handlers.ts`). Shell tests render through `test/render-with-app-providers.tsx`, which uses the production query client.

## Tooling

- pnpm only; Node version from `.nvmrc`.
- Version pin: TypeScript `~6.0` (`typescript-eslint` and `openapi-typescript` do not work on TypeScript 7 yet). Lift it when both catch up.
- `eslint-plugin-jsx-a11y` does not declare ESLint 10 support yet, but its rules work on it. Ignore its peer warning on install; do not downgrade ESLint or add a peer exception for it.
- shadcn: `radix-nova` style; `cn()` comes from shadcn's `cn` package (re-exported by `lib/utils.ts`). System font stack, no web fonts.
- `vitest-axe` 0.1 only types the legacy `Vi` namespace; `src/test/vitest-axe.d.ts` registers its matcher with Vitest.
- Prettier formats everything (a Claude Code hook runs it on edited files), including import order (`@ianvs/prettier-plugin-sort-imports`) and Tailwind class order, also inside `cn()`/`cva()` (`prettier-plugin-tailwindcss`); don't order either by hand. The import plugin only sorts: `prettier-plugin-organize-imports` was rejected because it deletes not-yet-used imports between edits, and `noUnusedLocals` already reports unused ones. ESLint is for correctness only; no stylistic rules.
- `pnpm-workspace.yaml` denies esbuild's install script (`allowBuilds`): pnpm fails installs on unreviewed build scripts, and Storybook's esbuild runs from its prebuilt platform package without it.
- `pnpm api:check` fails when `schema.d.ts` doesn't match the committed `openapi.json`.
