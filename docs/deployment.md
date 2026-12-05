# Deployment

Target: Raspberry Pi 3B+, DietPi 32-bit (Debian-based, `armv7l`), 1 GB RAM.

## Topology

| Item | Value |
|---|---|
| App binaries | `/opt/my-better-renault/releases/<timestamp>/`, `current` → active release |
| App state (CLI config + token store) | `/var/lib/my-better-renault` (service user's home, mode 700) |
| Service user | `my-better-renault` (system user, no login shell) |
| Deploy user | `dietpi` (SSH from the dev machine; narrow sudo rule) |
| Listen address | `http://127.0.0.1:5080` (never `0.0.0.0`) |
| Exposure | `tailscale serve` → `https://<machine>.<tailnet>.ts.net` |
| Logs | journald: `journalctl -u my-better-renault` |
| Build | self-contained `linux-arm` publish on the dev machine; the Pi needs no .NET, Node or pnpm |

Conventions in this guide: one-time provisioning commands run as **root**; routine deploys run as
**`dietpi`**. Commands for the service user use `runuser` (root's tool for running one command as
another user; it sets `HOME` to the target user's home).

## One-time provisioning

### 1. Service user

```sh
useradd --system --create-home --home-dir /var/lib/my-better-renault --shell /usr/sbin/nologin my-better-renault
chmod 700 /var/lib/my-better-renault
```

`/var/lib/<name>` is the standard place for a service's persistent state; `/home` is for people.

### 2. App directory (owned by the deploy user)

```sh
mkdir -p /opt/my-better-renault/releases
chown -R dietpi:dietpi /opt/my-better-renault
chmod 755 /opt/my-better-renault /opt/my-better-renault/releases
```

### 3. Python, uv, build tools

- Install **Python 3** and **uv** via `dietpi-software` (uv lands in `/usr/local/bin`, usable by all users).
- Install the build tools needed for `regex` (no 32-bit ARM wheel exists):

```sh
apt install gcc python3-dev
```

### 4. renault-api CLI

Install as the service user, against the system Python, with the `[cli]` extra, pinned:

```sh
runuser -u my-better-renault -- uv tool install --python /usr/bin/python3 "renault-api[cli]==0.6.3"
```

Expect a few minutes of compiling `regex`. Then log in and select the account and vehicle
(interactive), using the full path because the service user's `~/.local/bin` is not on root's
`PATH`:

```sh
runuser -u my-better-renault -- /var/lib/my-better-renault/.local/bin/renault-api login
```

Then configure the account and VIN with the CLI's settings commands, the same way as on the dev
machine, each prefixed with `runuser -u my-better-renault --`.

**Gotcha:** the login must be done as `my-better-renault`. Logging in as root or `dietpi` puts the
token in the wrong home, and the service fails every call with `auth_required`.

Verify the full chain (read-only):

```sh
time runuser -u my-better-renault -- /var/lib/my-better-renault/.local/bin/renault-api --json http get "/commerce/v1/accounts/{account_id}/kamereon/kca/car-adapter/v1/cars/{vin}/hvac-status"
```

Expected: the Kamereon JSON in ~3 s.

### 5. systemd unit

`/etc/systemd/system/my-better-renault.service`:

```ini
[Unit]
Description=My Better Renault
After=network-online.target
Wants=network-online.target

[Service]
Type=notify
User=my-better-renault
Group=my-better-renault
WorkingDirectory=/opt/my-better-renault/current
ExecStart=/opt/my-better-renault/current/MyBetterRenault.Api
Environment=ASPNETCORE_ENVIRONMENT=Production
Environment=ASPNETCORE_URLS=http://127.0.0.1:5080
Environment=Renault__CliPath=/var/lib/my-better-renault/.local/bin/renault-api
StateDirectory=my-better-renault
StateDirectoryMode=0700
Restart=on-failure
RestartSec=5
MemoryMax=250M
NoNewPrivileges=true
PrivateTmp=true
ProtectSystem=strict

[Install]
WantedBy=multi-user.target
```

```sh
systemctl daemon-reload
systemctl enable my-better-renault
```

Notes:

- systemd sets `HOME` from `User=`, so the CLI finds its config in `/var/lib/my-better-renault`.
- `ProtectSystem=strict` makes the filesystem read-only except the `StateDirectory`; the CLI only writes under its home. If the CLI ever fails with read-only filesystem errors, relax this first.
- `MemoryMax` is a guard: .NET (~60–80 MB) plus one Python process (~50 MB) fits comfortably.

### 6. Narrow sudo rule for deploys

`/etc/sudoers.d/my-better-renault-deploy` (edit with `visudo -f`):

```
dietpi ALL=(root) NOPASSWD: /usr/bin/systemctl restart my-better-renault
```

The deploy script can restart the service and nothing else as root.

### 7. Tailscale

1. Install Tailscale on the Pi (check `dietpi-software` first; otherwise the official install script) and on the phone.
2. `tailscale up` on the Pi and log in.
3. Give the machine a **generic name** (e.g. `pi`). HTTPS certificates are published in public Certificate Transparency logs, so `<machine>.<tailnet>.ts.net` becomes publicly visible (not reachable).
4. In the Tailscale admin console, enable **MagicDNS** and **HTTPS certificates**.
5. Expose the app:

```sh
tailscale serve --bg 5080
```

This proxies `https://<machine>.<tailnet>.ts.net` to `http://127.0.0.1:5080` and persists across
reboots. HTTPS is also what makes the PWA installable.

## Deploying (`scripts/deploy.ps1`)

Runs on the Windows dev machine, **only when the user asks**. Reads connection details from the
gitignored `scripts/deploy.local.json`:

```json
{ "host": "<pi hostname or IP>", "user": "dietpi", "port": 22 }
```

(`scripts/deploy.example.json` is the committed template.)

Steps:

1. `dotnet publish src/MyBetterRenault.Api -c Release -r linux-arm --self-contained` (also builds the SPA). No trimming, no ReadyToRun.
2. Pack the output with Windows' built-in `tar` into one `.tgz`.
3. `scp` it to the Pi.
4. Over `ssh`: extract into `/opt/my-better-renault/releases/<UTC timestamp>/`, `chmod +x` the `MyBetterRenault.Api` binary (Windows `tar` loses the executable bit), atomically switch the `current` symlink (`ln -sfn` to a temporary name, then `mv -T`), `sudo systemctl restart my-better-renault`, delete all but the newest 3 releases, remove the archive.
5. Smoke check: `curl -fsS http://127.0.0.1:5080/` on the Pi returns the SPA. (It deliberately does not call `/api`, which would hit Renault.)

### Rollback

`./scripts/deploy.ps1 -Rollback` points `current` at the previous release and restarts. Manually:

```sh
ln -sfn /opt/my-better-renault/releases/<previous> /opt/my-better-renault/current && sudo systemctl restart my-better-renault
```

## Logs

```sh
journalctl -u my-better-renault -f
```

```sh
journalctl -u my-better-renault -p warning --since today
```

DietPi uses **RAM-based logging** by default (DietPi-RAMlog) to save SD card wear: logs are lost
on reboot and may be cleared periodically. That is accepted; check the mode in `dietpi-software`
(Logging) and `journalctl --disk-usage` if logs seem to be missing. Logs are redacted, but still
review before pasting them anywhere public.

## Maintenance

<!-- The app's blocked screen links to this heading's anchor (src/web/src/app/blocked-screen.tsx); rename both together. -->
### Re-login (token expired)

The app shows the blocked screen with `auth_required`. On the Pi:

```sh
runuser -u my-better-renault -- /var/lib/my-better-renault/.local/bin/renault-api login
```

No restart needed.

### Upgrading renault-api

Deliberate only — our parsers depend on its output. Read the upstream changelog, then:

```sh
runuser -u my-better-renault -- uv tool install --reinstall --python /usr/bin/python3 "renault-api[cli]==<new version>"
```

Re-run the read-only verification call, compare its output with `tests/fixtures/`, and update the
pinned version in [renault-cli-contract.md](renault-cli-contract.md#installation-and-version).

### After an OS upgrade (new system Python)

A Debian release upgrade (e.g. Python 3.13 → 3.14) breaks the tool's virtual environment.
Reinstall with the command above (same version).

<!-- The app's blocked screen links to this heading's anchor (src/web/src/app/blocked-screen.tsx); rename both together. -->
## Troubleshooting

| Symptom | Likely cause |
|---|---|
| Every call → `auth_required` | Logged in as the wrong user, or token expired → re-login as `my-better-renault` |
| Every call → `cli_unavailable` | Wrong `Renault__CliPath`, tool not installed for the service user, or venv broken after an OS upgrade |
| Service won't start, journal shows a permission error on the binary | Executable bit lost → `chmod +x /opt/my-better-renault/current/MyBetterRenault.Api` |
| Page unreachable from the phone | Tailscale off on the phone, or `tailscale serve` not configured (`tailscale serve status`) |
| Calls take far longer than ~3 s | Pi under load or SD card slow; check `top` while calling |
