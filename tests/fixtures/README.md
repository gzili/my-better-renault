# Fixtures

HTTP responses shared by backend and frontend tests and the simulated car: sanitized captures from
our car under `<service>/`, and renault-api's own fixtures under `upstream/<service>/`. Every body
has a mandatory `.meta.json`. Naming, provenance and the sanitization procedure are in
[docs/renault-cli-contract.md](../../docs/renault-cli-contract.md#fixtures); `FixtureMetaTests`
enforces the meta format. Never invent fields or values.
