# My Better Renault

A small self-hosted web app to start, stop and check the climate preconditioning (HVAC) of a
Renault 5 E-Tech, and to see its battery level — fast, and honest about what the car actually
reported.

> **Unofficial personal project.** Not affiliated with, endorsed by, or supported by Renault.
> It talks to Renault's private APIs the way the community
> [`renault-api`](https://github.com/hacf-fr/renault-api) project does, and uses its CLI to log in.
> Those APIs may change or break at any time. Use at your own risk.

## Why

The official app sends a command, spins for about 90 seconds and reports "no vehicle response",
even though the car obeyed within seconds. This app sends the command, then polls the car's
reported status and tells you exactly where things stand: *sending*, *confirming*, *confirmed*,
or *accepted by Renault but not yet reported by the car*. It can also stop preconditioning,
which the official app does not offer.

## How it works

```
phone ──HTTPS (Tailscale)──▶ Raspberry Pi
                              └─ ASP.NET Core (127.0.0.1:5080)
                                  ├─ serves the React SPA
                                  └─ /api/* ──HTTPS──▶ Renault cloud (Gigya, Kamereon) ──▶ car
```

- **Backend:** .NET 10 minimal APIs calling Renault's APIs directly. The community `renault-api`
  CLI is only used, by hand, to log in; the backend reads the credential file it writes.
- **Frontend:** React 19 + TypeScript, Vite, TanStack Query, Tailwind v4 + shadcn/ui; dark-only, mobile-first.
- **Hosting:** Raspberry Pi 3B+ (32-bit DietPi), exposed only through `tailscale serve`. There is no
  login: whoever can reach the URL can control the car, so keep it on a private network.

## Documentation

- [Product](docs/product.md) — scope and UX
- [Architecture](docs/architecture.md)
- [Renault contract](docs/renault-contract.md)
- [Deployment](docs/deployment.md)
- [Roadmap](docs/roadmap.md)
- [Decision records](docs/adr/README.md)

This project is written by AI agents; [AGENTS.md](AGENTS.md) is their entry point.

## Development quick start

Requires the .NET 10 SDK, Node 26 and pnpm. Development runs against a simulated Renault
(`tests/FakeRenault`, state in `.fake-car/state.json`), started before the backend; in Rider, the
`FakeRenault + Api` run configuration starts both. To reach the real car with the credential file
`renault-api login` wrote, launch the backend with the `real-car` profile
([ADR 0010](docs/adr/0010-development-runs-against-a-simulated-renault.md)).

```powershell
dotnet run --project tests/FakeRenault
```

```powershell
dotnet watch --project src/MyBetterRenault.Api
```

```powershell
pnpm --dir src/web dev
```

```powershell
./scripts/check.ps1
```

## License

[MIT](LICENSE)
