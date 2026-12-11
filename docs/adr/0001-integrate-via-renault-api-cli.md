# 0001 — Integrate with Renault through the `renault-api` CLI

- **Status:** Superseded by [0009](0009-native-renault-client-cli-only-logs-in.md)
- **Date:** 2026-12-02

## Context

Renault's APIs are private: Gigya (SAP Customer Data Cloud) for authentication, Kamereon for
vehicle data and actions. The community `renault-api` Python project implements both and ships a
CLI that was verified against the car: `hvac start` and `hvac cancel` work within seconds, and
`http get` returns raw Kamereon responses. The goal is a working app as fast as possible on a
Raspberry Pi 3B+, in a .NET + React stack.

## Decision

- The backend runs the `renault-api` CLI as a child process, **one call per request, one process at a time**, always with `--json`.
- Status reads use the generic `http get` with one endpoint-path constant per endpoint (there is no dedicated HVAC status command; endpoint API versions differ). Commands use the dedicated `hvac start --temperature N` and `hvac cancel` subcommands.
- The seam is **`IRenaultClient`** (`Infrastructure/Renault/`), implemented by `CliRenaultClient`. It returns **Kamereon DTOs as-is** (Renault's wire format) for queries; feature slices map them to public response types. The DTOs live in `Infrastructure/Renault/Kamereon/`.
- Process rules: global `SemaphoreSlim(1)`, 30 s queue bound (`busy`), 30 s hard timeout with process-tree kill (`upstream_timeout`), status calls cancel with the request, commands never cancel.

## Alternatives considered

- **Native .NET port of auth + API now.** Fastest at runtime (~0.5 s vs ~2.8 s per call) and removes Python, but more work up front and we would own maintenance when Renault rotates keys or endpoints. Deferred to the roadmap as the preferred later speed-up.
- **Python shim importing only the core library.** Measured saving ~0.3 s; not worth adding Python to the repo.
- **Long-running Python sidecar.** Removes start-up cost but adds a second service, a protocol and supervision; the native port achieves the same with one language.
- **`renault-api status`.** Four Renault calls per invocation including GPS; too heavy for polling and leaks location.
- **Generic `http post` for commands.** Would match a future native client exactly, but means hand-building JSON:API bodies; the dedicated subcommands are simpler for the MVP.
- **Per-feature gateways (`IHvacGateway`, `IBatteryGateway`) or a transport-level `IKamereonClient`.** Per-feature interfaces multiply with each transport; a transport interface requires `http post` for commands. One client per transport is the simplest seam for the MVP.

## Consequences

- ~2.8 s per call on the Pi (~2.2 s Python start-up). Calls are serialized, so two queries take ~5.6 s.
- Python 3, uv, `gcc` and `python3-dev` are runtime/provisioning dependencies on the Pi.
- Our parsers depend on the CLI's output; the CLI version is pinned and upgrades are deliberate.
- A native `HttpRenaultClient` can replace `CliRenaultClient` without touching features, reusing the Kamereon DTOs, because both transports receive identical Kamereon JSON.
