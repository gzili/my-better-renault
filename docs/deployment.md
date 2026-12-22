# Deployment

Target: Raspberry Pi 3B+, DietPi 32-bit (Debian-based, `armv7l`), 1 GB RAM.

## Topology

| Item | Value |
|---|---|
| App binaries | `/opt/my-better-renault/releases/<timestamp>/`, `current` → active release |
| App state (the CLI's credential file with the login token) | `/var/lib/my-better-renault` (service user's home, mode 700) |
| Service user | `my-better-renault` (system user, no login shell) |
| Deploy user | `deploy` (SSH from the dev machine with its own key; may only restart the service as root) |
| Listen address | `http://127.0.0.1:5080` (never `0.0.0.0`) |
| Exposure | `tailscale serve` → `https://<machine>.<tailnet>.ts.net` |
| Logs | journald: `journalctl -u my-better-renault` |
| Build | self-contained `linux-arm` publish on the dev machine; the Pi needs no .NET, Node or pnpm |

Conventions in this guide: one-time provisioning commands run as **root**; routine deploys run as
**`deploy`**. Commands for the service user use `runuser` (root's tool for running one command as
another user; it sets `HOME` to the target user's home). `sh` blocks run on the Pi, `powershell`
blocks on the Windows dev machine.

## One-time provisioning

### 1. Service user

```sh
useradd --system --create-home --home-dir /var/lib/my-better-renault --shell /usr/sbin/nologin my-better-renault
chmod 700 /var/lib/my-better-renault
```

`/var/lib/<name>` is the standard place for a service's persistent state; `/home` is for people.

### 2. Deploy user and SSH access

A dedicated user rather than DietPi's `dietpi`: `dietpi` normally has passwordless sudo for
everything (`/etc/sudoers.d/dietpi`), so the key the deploy script (or an agent running it) uses
would effectively be a root key. `deploy` can write only `/opt/my-better-renault` and run exactly
one command as root.

**Create the user** (on the Pi, as root):

```sh
useradd --create-home --shell /bin/bash deploy
usermod -p '*' deploy
install -d -m 700 -o deploy -g deploy /home/deploy/.ssh
id deploy
```

- `useradd` creates no password and does not add the user to the `sudo` group. `id deploy` must show only the `deploy` group; membership in `sudo` would grant everything and void the narrow rule below.
- `usermod -p '*'`: `useradd` leaves the password field as `!` (locked), and some SSH servers (OpenSSH without PAM, Dropbear, DietPi's default) refuse even key logins for locked accounts. `*` means "no password can ever match" without "locked": key login works, password login is impossible.
- `.ssh` must be owned by the user and mode 700, or the SSH server ignores the keys in it.

**Generate a key** (on the dev machine):

```powershell
ssh-keygen -t ed25519 -C "my-better-renault deploy" -f $HOME\.ssh\mbr_deploy
```

This writes the private key `mbr_deploy` (never leaves the dev machine) and the public key
`mbr_deploy.pub` (goes to the Pi). An empty passphrase is acceptable because the key's account
can do so little; it lets the deploy script run without prompts.

**Add an SSH alias** (on the dev machine), so `ssh mbr-pi` picks the right host, user and key:

```powershell
Add-Content -Encoding ascii $HOME\.ssh\config @'

Host mbr-pi
    HostName <pi hostname or IP>
    User deploy
    IdentityFile ~/.ssh/mbr_deploy
    IdentitiesOnly yes
'@
```

`IdentitiesOnly yes` stops SSH from offering your other keys first (the server may reject the
login after too many attempts). The file must be named exactly `config`, without an extension. Add
`Port <n>` if SSH does not listen on 22.

**Install the public key on the Pi** (on the dev machine, using the existing root login):

```powershell
Get-Content $HOME\.ssh\mbr_deploy.pub | ssh root@<pi hostname or IP> "cat >> /home/deploy/.ssh/authorized_keys && chown deploy:deploy /home/deploy/.ssh/authorized_keys && chmod 600 /home/deploy/.ssh/authorized_keys"
```

`authorized_keys` holds one public key per line; `>>` appends, so running it twice adds a
duplicate line (harmless). Never copy the private key anywhere.

**Narrow sudo rule** (on the Pi, as root). Leave `/etc/sudoers` alone; its last line
`@includedir /etc/sudoers.d` loads drop-in files:

```sh
visudo -f /etc/sudoers.d/my-better-renault-deploy
```

Content:

```
deploy ALL=(root) NOPASSWD: /usr/bin/systemctl restart my-better-renault
```

```sh
visudo -c
ls -l /etc/sudoers.d/
```

- `visudo` checks the syntax before saving; a broken sudoers file can disable sudo for everyone (root over SSH still works to fix it). `visudo -c` re-checks all files.
- The file should be mode `0440`. sudo skips files in `sudoers.d` whose names contain a `.` or end in `~`.
- sudo matches the exact path and arguments: `sudo systemctl restart my-better-renault.service` (with the suffix) is refused. The deploy script must use exactly `sudo -n systemctl restart my-better-renault` (`-n` fails instead of hanging on a password prompt).

**Verify** (on the dev machine):

```powershell
ssh mbr-pi "id"
```

```powershell
ssh mbr-pi "sudo -n -l"
```

```powershell
ssh mbr-pi "sudo -n -l /usr/bin/systemctl restart my-better-renault"
```

1. Logs in without a password prompt and prints `uid=…(deploy) … groups=…(deploy)`.
2. Lists only the restart rule.
3. Prints the command's path (allowed) without running it. `sudo: a password is required` means the command or arguments don't match the rule. Testing any other command (e.g. `sudo -n systemctl --version`) correctly fails the same way.

### 3. App directory (owned by the deploy user)

```sh
mkdir -p /opt/my-better-renault/releases
chown -R deploy:deploy /opt/my-better-renault
chmod 755 /opt/my-better-renault /opt/my-better-renault/releases
```

### 4. Python, uv, build tools

- Install **Python 3** and **uv** via `dietpi-software` (uv lands in `/usr/local/bin`, usable by all users).
- Install the build tools needed for `regex` (no 32-bit ARM wheel exists):

```sh
apt install gcc python3-dev
```

### 5. renault-api CLI

The app never runs the CLI: it is the login tool. It writes the credential file
(`~/.credentials/renault-api.json`) the app reads ([ADR 0009](adr/0009-native-renault-client-cli-only-logs-in.md)).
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

Then save the account and VIN:

```sh
runuser -u my-better-renault -- /var/lib/my-better-renault/.local/bin/renault-api settings
```

**Gotcha:** the CLI saves the account and VIN only when you answer **yes** to its "save?" prompt
(the default is no). Without them the app answers every call with `renault_not_configured`.

**Gotcha:** the login must be done as `my-better-renault`. Logging in as root or `deploy` puts the
credential file in the wrong home, and the service fails every call with `renault_not_configured`.

Optionally verify the login with a read-only call (the app itself never needs the CLI to work):

```sh
time runuser -u my-better-renault -- /var/lib/my-better-renault/.local/bin/renault-api --json http get "/commerce/v1/accounts/{account_id}/kamereon/kca/car-adapter/v1/cars/{vin}/hvac-status"
```

Expected: the Kamereon JSON within a few seconds.

### 6. systemd unit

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
Environment=Renault__CredentialFile=/var/lib/my-better-renault/.credentials/renault-api.json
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

- `Renault__CredentialFile` is the app's only Renault setting and has no default: without it the service fails at startup. The app reads the file and never writes it, and picks up a re-login or settings change on the next call.
- `ProtectSystem=strict` makes the filesystem read-only except the `StateDirectory`; the app writes nothing at all.
- `MemoryMax` is a guard: .NET alone (~60–80 MB) fits comfortably; no Python process runs at runtime.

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

### 8. Time sync

`dietpi-config` → Advanced Options → Time sync mode → **Daemon + Drift** (`CONFIG_NTP_MODE=4` in
`/boot/dietpi.txt`). DietPi's default syncs once a day and stops `systemd-timesyncd` in between;
this Pi has no hardware clock and drifted 36 s in a day, which made Renault's timestamps look half a
minute in the future in the logs. `timedatectl` doesn't work (no D-Bus); check against an HTTPS
server's clock instead:

```sh
date -u +%T; curl -sI https://www.cloudflare.com | grep -i '^date:'
```

## Deploying (`scripts/deploy.ps1`)

Runs on the Windows dev machine, **only when the user asks**. Reads the SSH host alias from the
gitignored `scripts/deploy.local.json`:

```json
{ "host": "mbr-pi" }
```

The real host name, user and key live in the dev machine's `~/.ssh/config`
([step 2](#2-deploy-user-and-ssh-access)), so the script passes only the alias to `ssh`/`scp`.
(`scripts/deploy.example.json` is the committed template.)

It publishes a self-contained `linux-arm` ReadyToRun build ([ADR 0011](adr/0011-single-process-hosting-readytorun-deploy.md)),
streams it to the Pi over plain `ssh`, installs it as a new
release, switches `current` atomically, restarts, keeps the newest 3 releases, and runs the
[smoke check](#smoke-check). The script's comments explain each workaround.

### Car illustration

The battery overview shows `src/web/public/renault/car.webp`. The `renault/` folder is
**gitignored**: its images are Renault's, and this repository is public. It ships with the SPA
build like any `public/` file, so deploying needs no extra step, as long as the file is in the
working copy you deploy from. Without it the app works and the car's space stays empty;
`deploy.ps1` warns.

To get it again: Kamereon's vehicle details for the car carry `assets[]`; take the
`assetType: "PICTURE"` asset's rendition with `resolutionType: "ONE_MYRENAULT_LARGE"` (the
largest; renault-api's `get_picture`) and save it untrimmed as lossy WebP. Its transparent
margins space the car; trimming them pulls it off-centre, because the shadow extends to one side.
If its pixel size changes, update `width`, `height` and the aspect ratio in
`battery-overview-view.tsx`.

The Pi's SSH server (Dropbear) has no SFTP server and no `scp` binary, so `scp` cannot be used;
and without D-Bus, `systemctl` only works as root (`sudo`), so as `deploy` even
`systemctl status` fails with "Failed to connect to system scope bus".

### Smoke check

After every restart, deploy and rollback alike. It never calls `/api`, which would hit the car.

1. `http://127.0.0.1:5080/` must answer within 30 s.
2. [`/health`](architecture.md#health) (a Gigya JWT at most, never the car):
   - **Healthy:** passes.
   - **Degraded:** passes with a warning. Gigya is down or slow, which is Renault's problem, not the
     release's.
   - **Unhealthy:** fails and prints the reason. There is no automatic rollback: the credential
     file lives outside the release, so an older release would fail the same way. Fix it per
     [Troubleshooting](#troubleshooting); no redeploy or restart needed.

### Rollback

`./scripts/deploy.ps1 -Rollback` points `current` at the release before it and restarts. Releases
from before M10 (2026-12-12) need `Renault__CliPath`, which the unit no longer sets: they don't
start. Manually:

```sh
ln -sfn /opt/my-better-renault/releases/<previous> /opt/my-better-renault/current && sudo -n systemctl restart my-better-renault
```

## Logs

As root on the Pi. `journalctl` shows only the service's logs, as many lines as asked for, where
`systemctl status` shows the unit's state plus its last ~10 lines.

Follow new lines live (Ctrl+C to stop), e.g. while using the app on the phone. Each Renault
operation is one line with its timings:

```sh
journalctl -u my-better-renault -f
```

The last 50 lines:

```sh
journalctl -u my-better-renault -n 50 --no-pager
```

A recent time window:

```sh
journalctl -u my-better-renault --since "15 min ago" --no-pager
```

Lines matching a pattern, e.g. the commands:

```sh
journalctl -u my-better-renault --since today -g hvac-start --no-pager
```

Warnings and errors only:

```sh
journalctl -u my-better-renault -p warning --since today --no-pager
```

| Flag | Effect |
|---|---|
| `-u <unit>` | Only this service |
| `-n <N>` | Only the last N lines |
| `--since` / `--until` | `"10 min ago"`, `today`, `"2026-12-13 14:00"` |
| `-g <regex>` | Only messages matching the pattern |
| `-p warning` | Only Warning and above |
| `--no-pager` | Print directly instead of opening `less` |
| `-o cat` | Only the message text, without timestamp, host and process; handy for copying a line out |

DietPi uses **RAM-based logging** by default (DietPi-RAMlog) to save SD card wear: logs are lost
on reboot and may be cleared periodically. That is accepted; check the mode in `dietpi-software`
(Logging) and `journalctl --disk-usage` if logs seem to be missing. Logs are redacted, but still
review before pasting them anywhere public.

## Maintenance

<!-- The app's blocked screen links to this heading's anchor (src/web/src/app/blocked-screen.tsx); rename both together. -->
### Re-login (token expired)

The app shows the blocked screen with `auth_required` (no login token, or Gigya rejected it). On
the Pi:

```sh
runuser -u my-better-renault -- /var/lib/my-better-renault/.local/bin/renault-api login
```

No restart needed: the app notices the changed file on the next call.

### Upgrading renault-api

Deliberate only. The app reads the credential file the CLI writes: read the upstream changelog
for changes to its keys (and for Renault API changes the app's own requests may need), then:

```sh
runuser -u my-better-renault -- uv tool install --reinstall --python /usr/bin/python3 "renault-api[cli]==<new version>"
```

Re-run the read-only verification call, compare its output with `tests/fixtures/`, check the
app still loads (a changed credential file shows `renault_not_configured`), and update the pinned
version in [renault-contract.md](renault-contract.md#installation-and-version).

### After an OS upgrade (new system Python)

A Debian release upgrade (e.g. Python 3.13 → 3.14) breaks the tool's virtual environment. The app
keeps working (it doesn't run the CLI), but the next login won't: reinstall with the command above
(same version).

<!-- The app's blocked screen links to this heading's anchor (src/web/src/app/blocked-screen.tsx); rename both together. -->
## Troubleshooting

Start with `curl -s http://127.0.0.1:5080/health` on the Pi (or `/health` on the app's address from
the phone). It never reaches the car. Its `code` and `reason` say which row applies; `target` must
be `real`.

| Symptom | Likely cause |
|---|---|
| Smoke check or `/health` Degraded | Gigya unreachable, slow or failing: Renault's side or the Pi's network. The app works again once Gigya does; recheck `/health` later |
| Every call → `auth_required` | Login token missing, expired or revoked → [re-login](#re-login-token-expired) as `my-better-renault` |
| Every call → `renault_not_configured` | `reason` in `curl -s http://127.0.0.1:5080/health` (or the journal) names the cause: wrong `Renault__CredentialFile` path, the login done as another user (file in the wrong home), account and VIN never saved (`renault-api settings`, answer yes), or a CLI upgrade that changed what the file holds (needs a code change) |
| Service won't start, journal shows a permission error on the binary | Executable bit lost → `chmod +x /opt/my-better-renault/current/MyBetterRenault.Api` |
| `ssh mbr-pi` asks for a password or is refused | Public key missing from `/home/deploy/.ssh/authorized_keys`, wrong owner/mode on `.ssh` (700) or `authorized_keys` (600), or the account is still locked (`usermod -p '*' deploy`) |
| Deploy fails with `sudo: a password is required` | The restart command differs from the sudo rule (path, `.service` suffix), or the drop-in file is skipped (name with `.`, syntax error: `visudo -c`) |
| Page unreachable from the phone | Tailscale off on the phone, or `tailscale serve` not configured (`tailscale serve status`) |
| Calls take far longer than a few seconds | Renault slow (the operation log line splits JWT and Kamereon time), or the Pi under load; check `top` while calling |
