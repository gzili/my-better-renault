# 0005 — Frontend stack

- **Status:** Accepted
- **Date:** 2026-12-02

## Context

A single-screen, mobile-first SPA written entirely by AI agents, served by the backend. Choices
should be well known to agents, keep component code readable in the repo, and catch agent
mistakes at compile or lint time.

## Decision

- **React 19 + TypeScript (strict, `noUncheckedIndexedAccess`) + Vite**, pnpm, Node 26 LTS.
- **Tailwind CSS v4 + shadcn/ui** (Radix primitives, component code owned in the repo), **`lucide-react`** icons, `Drawer` for interactions. **Dark-only**, semantic tokens only.
- **React Router** in declarative mode (one route for now).
- **TanStack Query** for server state, with `staleTime: Infinity` and no automatic refetching.
- **`openapi-fetch`** typed by **`openapi-typescript`** output generated from the backend's build-time `openapi.json` (both committed), wrapped by one generic `unwrap()` that throws an `ApiError` with the ProblemDetails `code`.
- **Vitest + React Testing Library (queries by role) + MSW + `vitest-axe`**; ESLint (`typescript-eslint`, `react-hooks`, `jsx-a11y`) for correctness; Prettier for formatting.
- Minimal PWA: web manifest + icons, **no service worker**.

## Alternatives considered

- **Ant Design / MUI / Chakra.** Heavier, desktop/admin-oriented or runtime CSS-in-JS; less control over markup; agents edit library internals poorly.
- **Plain CSS / CSS modules / Emotion.** More hand-written styling for agents to keep consistent; Emotion-style runtime CSS-in-JS is declining.
- **Wretch.** Pleasant API, but response types are assertions; `openapi-fetch` checks paths, params, bodies and responses at compile time.
- **`openapi-react-query`.** Throws raw error bodies instead of our `ApiError` and ties query keys to URL paths.
- **React Router framework mode.** Brings its own build and data-loading layers that overlap with Vite and TanStack Query.
- **Service worker / offline caching.** Cached car status is actively misleading; update bugs are common.
- **System-preference theming.** Doubles the palettes to review for no v1 benefit.

## Consequences

- API changes flow backend → `openapi.json` → `schema.d.ts`; drift fails `check.ps1`.
- A light theme later only needs token values and a toggle.
- Accessibility largely comes from Radix and is enforced by lint, role-based tests and axe.
