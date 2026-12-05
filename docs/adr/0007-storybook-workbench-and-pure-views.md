# 0007 — Storybook workbench and pure feature views

- **Status:** Accepted
- **Date:** 2026-12-05

## Context

The user wants to see every UI component and every UX state (HVAC on/off/unknown, command
phases, unconfirmed, drawers open) without driving the real app against the car. Feature
components read server state through TanStack Query, host the command reducer and read the clock
and `localStorage`, so as written they cannot be rendered in an arbitrary state. The behavioural
spec already lives in RTL tests (ADR 0005); a second spec location is not wanted.

## Decision

- **Storybook (`@storybook/react-vite`) as a visual workbench only.** Stories are not tests. The
  only gate is `storybook build` in `check.ps1`, so stories cannot rot. Installed manually with
  the minimal set (`storybook`, `@storybook/react-vite`, `eslint-plugin-storybook`); no addons.
- **Feature components split into a shell and a view.** The shell (`hvac-control.tsx`) calls the
  hooks; the view (`hvac-control-view.tsx`) takes plain props. Stories target views.
- **Views are pure:** no queries, clock or `localStorage`. The shell passes `now` and stored
  values in, so relative times render the same text in every story and test.
- **Views may hold ephemeral UI state** (drawer open, stepper value) but seed it from
  `default*` props, Radix style, so every visually distinct state is reachable through args.
- **Tests split by layer:** view tests own per-state rendering and axe; shell tests (MSW) cover
  wiring only. Views and their tests share `*.examples.ts` props.
- **What gets stories:** views (every UX state), shared components with more than one visual
  state, each shadcn primitive the app uses, and a colour-token overview. Not pages or shells.
- Autodocs off; stories render in the app's dark theme inside the app's page column at phone
  width.

## Alternatives considered

- **Storybook Vitest addon (stories as browser tests).** A second runner and spec location, and
  it needs Playwright, which is deferred (roadmap).
- **Connected stories with `msw-storybook-addon`.** Timing-driven states (unconfirmed after the
  polling window) are unreachable without story-only hooks, and its service-worker file would
  ship in the production build (ADR 0005: no service worker).
- **`storybook init`.** Scaffolds sample stories, docs, onboarding, Vitest and Chromatic addons
  that would all be removed again.
- **Accessibility addon.** Not needed now (it could check contrast, which jsdom axe cannot); can
  be added without a new ADR.
- **Ladle.** Lighter, Vite-native, same story format; but less familiar to agents, a small
  maintainer base, and no path to accessibility or test addons.

## Consequences

- Feature milestones build a shell, a view, view stories and both test layers.
- Example props are illustrative values in our API types, unlike `tests/fixtures/`, which holds
  only real captured output.
- A story can still show something wrong; only its compilation is checked.
