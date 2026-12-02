# 0003 — Network-level access control, no app authentication

- **Status:** Accepted
- **Date:** 2026-12-02

## Context

The app is used by one person. Anyone who can reach it can start/stop HVAC and read the car's
status. Options are app-level auth or restricting who can reach the app at all.

## Decision

- No authentication in the app.
- Kestrel listens on `127.0.0.1:5080` only.
- The only way in is `tailscale serve` (HTTPS on the tailnet). A Cloudflare Tunnel with Cloudflare Access may replace it later; it would point at the same localhost port.

## Alternatives considered

- **App-level auth (cookie/passkey/OIDC).** Significant work and UX friction for a single user; duplicates what the network layer already provides.
- **Binding to the LAN without a VPN.** Any device on the LAN (guests, compromised IoT) could control the car.

## Consequences

- The localhost binding is a security-relevant setting, not a detail; it is stated in the backend rules and the systemd unit.
- HTTPS via Tailscale makes the PWA installable.
- The tailnet hostname appears in public Certificate Transparency logs; the machine name is kept generic.
- Moving to Cloudflare Access is an exposure change only; the app is unchanged.
