# 0002 — The CLI owns Renault configuration and authentication

- **Status:** Superseded by [0009](0009-native-renault-client-cli-only-logs-in.md)
- **Date:** 2026-12-02

## Context

The CLI needs a locale, a login token, an account ID and a VIN. They can live in the CLI's own
config store (set once with `renault-api login` and its settings) or in the .NET app's
configuration, passed as arguments on every call. There is one user and one car, and the priority
is a working app quickly.

## Decision

- The CLI owns **all** Renault configuration: locale, token, account ID, VIN. They are set once on the Pi as the service user `my-better-renault`.
- The app's only Renault setting is `Renault:CliPath`, validated on start.
- `http get` paths use the CLI's `{account_id}` and `{vin}` placeholders.
- The service runs as the same user that ran the login; its home (`/var/lib/my-better-renault`, mode 700) holds the token store.
- Re-login is a manual SSH step, surfaced in the UI via the `auth_required` blocked screen.

## Alternatives considered

- **.NET owns non-secret identifiers (account, VIN, locale), CLI owns auth.** Fail-fast validation and explicit multi-car support, at the cost of more config. Unnecessary for one car; it is additive later (pass `--account`/`--vin`) if needed.
- **.NET owns everything including credentials.** Reproducible from config, but the Renault password would live in a second place.

## Consequences

- No Renault secrets or identifiers in the app or the (public) repository.
- Misconfiguration surfaces only on the first call; the initial status load acts as the health check.
- Logging in as the wrong user is the classic failure mode (documented in deployment.md).
- A native client (roadmap) would supersede this: the app would then hold the token.
