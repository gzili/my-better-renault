# 0006 — Single-process hosting and self-contained deployment

- **Status:** Superseded by [0011](0011-single-process-hosting-readytorun-deploy.md)
- **Date:** 2026-12-02

## Context

The app runs on a Raspberry Pi 3B+ with 32-bit DietPi and 1 GB RAM. Building on the Pi is slow;
installing and upgrading runtimes there is maintenance. The SPA and API are small.

## Decision

- **One ASP.NET Core process** serves the API and the built SPA (`MapStaticAssets` + `index.html` fallback for non-`/api` paths).
- The SPA is built during `dotnet publish` by an MSBuild target (`pnpm install --frozen-lockfile && pnpm build` → `wwwroot`). No `.esproj`, no `SpaProxy`; in development Vite proxies `/api` to Kestrel.
- Publish **self-contained for `linux-arm`** on the Windows dev machine. No trimming, no ReadyToRun; Native AOT is unavailable for 32-bit ARM.
- Deploy with `scripts/deploy.ps1`: tar + scp, versioned release directories with an atomic `current` symlink (keep 3), restart through a narrow sudo rule, rollback by repointing the symlink.
- systemd (`Type=notify`, `UseSystemd()`), service user `my-better-renault`, `MemoryMax`, workstation GC, logs to journald.

## Alternatives considered

- **Framework-dependent publish.** Smaller output, but the .NET runtime must be installed and upgraded on the Pi.
- **Separate static file server / reverse proxy (nginx, Caddy).** Another service to run; `tailscale serve` already terminates TLS.
- **Visual Studio's React + ASP.NET Core template (`.esproj`, SpaProxy).** Opaque to agents and fiddly outside Visual Studio.
- **Building on the Pi.** Very slow on a 3B+ and requires SDKs there.
- **rsync.** Not available on the Windows dev machine; a single archive over scp is simple and fast enough.

## Consequences

- ~100 MB per release on disk; three releases kept.
- The Pi needs no .NET, Node or pnpm — only Python + the CLI ([ADR 0001](0001-integrate-via-renault-api-cli.md)).
- Windows `tar` drops the executable bit; the deploy script restores it.
- 32-bit ARM is the .NET platform most at risk of future deprecation; a 64-bit OS or hardware change would mean switching the RID to `linux-arm64`.
