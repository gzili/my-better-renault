# 0011 — Single-process hosting and self-contained ReadyToRun deployment

- **Status:** Accepted
- **Date:** 2026-12-13
- **Supersedes:** [0006](0006-single-process-hosting-self-contained-deploy.md)

## Context

The app runs on a Raspberry Pi 3B+ with 32-bit DietPi and 1 GB RAM. Building on the Pi is slow;
installing and upgrading runtimes there is maintenance. The SPA and API are small.

0006 ruled out ReadyToRun as an untested saving. Once the native Renault client
([ADR 0009](0009-native-renault-client-cli-only-logs-in.md)) removed the CLI's seconds, compiling
on first use became visible: the first requests after a restart take ~0.4–0.5 s longer
([measured](../renault-contract.md#observed-behaviour)). ReadyToRun keeps all IL and metadata, so
unlike trimming or Native AOT it cannot break reflection; the runtime falls back to the JIT for
any method it can't use precompiled.

## Decision

- **One ASP.NET Core process** serves the API and the built SPA (`MapStaticAssets` + `index.html` fallback for non-`/api` paths).
- The SPA is built during `dotnet publish` by an MSBuild target (`pnpm install --frozen-lockfile && pnpm build` → `wwwroot`). No `.esproj`, no `SpaProxy`; in development Vite proxies `/api` to Kestrel.
- Publish **self-contained for `linux-arm`** on the Windows dev machine, **with ReadyToRun** (cross-compiled by Crossgen2 there). No trimming; Native AOT is unavailable for 32-bit ARM.
- Deploy with `scripts/deploy.ps1`: an archive streamed over `ssh`, versioned release directories with an atomic `current` symlink (keep 3), restart through a narrow sudo rule, rollback by repointing the symlink.
- systemd (`Type=notify`, `UseSystemd()`), service user `my-better-renault`, `MemoryMax`, workstation GC, logs to journald.

## Alternatives considered

- **No ReadyToRun (0006).** Every restart pays JIT compilation on the Pi's slow cores, on the first page load after it.
- **Trimming.** Saves disk, not startup time, and risks removing code reached only through reflection.
- **`System.Text.Json` source generation.** Removes serializer setup on first use, which ReadyToRun cannot precompile fully; more code to keep in step with strict reading. Reconsider if ReadyToRun leaves a noticeable gap.
- **A warm-up request at startup.** Warming the Kamereon path means calling Renault on every restart.
- **Framework-dependent publish.** Smaller output, but the .NET runtime must be installed and upgraded on the Pi.
- **Separate static file server / reverse proxy (nginx, Caddy).** Another service to run; `tailscale serve` already terminates TLS.
- **Visual Studio's React + ASP.NET Core template (`.esproj`, SpaProxy).** Opaque to agents and fiddly outside Visual Studio.
- **Building on the Pi.** Very slow on a 3B+ and requires SDKs there.
- **rsync.** Not available on the Windows dev machine; a single archive is simple and fast enough.

## Consequences

- ~100 MB per release on disk; three releases kept. ReadyToRun only grows our own and NuGet assemblies (the framework already ships precompiled): the app assembly goes from ~130 KB to ~310 KB.
- Generic code instantiated over our types across assembly boundaries (e.g. serializers for our records) may still compile on first use, so part of the first-request cost can remain.
- The Pi needs no .NET, Node or pnpm — only Python and the CLI to log in ([ADR 0009](0009-native-renault-client-cli-only-logs-in.md)).
- Windows `tar` drops the executable bit; the deploy script restores it.
- 32-bit ARM is the .NET platform most at risk of future deprecation; a 64-bit OS or hardware change would mean switching the RID to `linux-arm64`.
