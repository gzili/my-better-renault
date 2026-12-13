# Architecture decision records

ADRs record **why** a decision was made and what was rejected. The living docs
(`docs/*.md`, the `AGENTS.md` files) describe **how things are now**.

## Rules

- ADRs are append-only. An accepted ADR's content never changes; only its status line may be updated to `Superseded by NNNN`, or its wording aligned after a rename, without changing any decision.
- A changed decision gets a **new** ADR that supersedes the old one **completely** — it restates whatever still holds, so the newest ADR is always self-contained. No partial amendments.
- Accepting a new ADR updates the affected living docs in the same change.
- Agents: don't read ADRs for routine work. Read the relevant accepted ADR before changing something it covers. Never act on a superseded ADR. If a task would contradict an accepted ADR, stop and ask.

## Format

`NNNN-short-title.md` with sections: Status, Date, Context, Decision, Alternatives considered,
Consequences.

## Index

| # | Title | Status |
|---|---|---|
| [0001](0001-integrate-via-renault-api-cli.md) | Integrate with Renault through the `renault-api` CLI | Superseded by 0009 |
| [0002](0002-cli-owns-renault-config-and-auth.md) | The CLI owns Renault configuration and authentication | Superseded by 0009 |
| [0003](0003-network-level-access-control.md) | Network-level access control, no app authentication | Accepted |
| [0004](0004-stateless-backend-client-side-confirmation.md) | Stateless backend with client-driven command confirmation | Accepted |
| [0005](0005-frontend-stack.md) | Frontend stack | Accepted |
| [0006](0006-single-process-hosting-self-contained-deploy.md) | Single-process hosting and self-contained deployment | Superseded by 0011 |
| [0007](0007-storybook-workbench-and-pure-views.md) | Storybook workbench and pure feature views | Accepted |
| [0008](0008-development-runs-against-a-simulated-car.md) | Development runs against a simulated car | Superseded by 0010 |
| [0009](0009-native-renault-client-cli-only-logs-in.md) | Native .NET Renault client; the CLI only logs in | Accepted |
| [0010](0010-development-runs-against-a-simulated-renault.md) | Development runs against a simulated Renault over HTTP | Accepted |
| [0011](0011-single-process-hosting-readytorun-deploy.md) | Single-process hosting and self-contained ReadyToRun deployment | Accepted |
