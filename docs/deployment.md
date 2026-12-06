# Deployment

Target: Raspberry Pi 3B+, DietPi 32-bit (Debian-based, `armv7l`), 1 GB RAM.

## Topology

| Item | Value |
|---|---|
| App binaries | `/opt/my-better-renault/releases/<timestamp>/`, `current` → active release |
| App state (CLI config + token store) | `/var/lib/my-better-renault` (service user's home, mode 700) |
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

**Gotcha:** the login must be done as `my-better-renault`. Logging in as root or `deploy` puts the
token in the wrong home, and the service fails every call with `auth_required`.

Verify the full chain (read-only):

```sh
time runuser -u my-better-renault -- /var/lib/my-better-renault/.local/bin/renault-api --json http get "/commerce/v1/accounts/{account_id}/kamereon/kca/car-adapter/v1/cars/{vin}/hvac-status"
```

Expected: the Kamereon JSON in ~3 s.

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

Runs on the Windows dev machine, **only when the user asks**. Reads the SSH host alias from the
gitignored `scripts/deploy.local.json`:

```json
{ "host": "mbr-pi" }
```

The real host name, user and key live in the dev machine's `~/.ssh/config`
([step 2](#2-deploy-user-and-ssh-access)), so the script passes only the alias to `ssh`/`scp`.
(`scripts/deploy.example.json` is the committed template.)

Steps:

1. `dotnet publish src/MyBetterRenault.Api -c Release -r linux-arm --self-contained` (also builds the SPA). No trimming, no ReadyToRun.
2. Pack the output with Windows' built-in `tar` into one `.tgz`.
3. `scp` it to the Pi.
4. Over `ssh`: extract into `/opt/my-better-renault/releases/<UTC timestamp>/`, `chmod +x` the `MyBetterRenault.Api` binary (Windows `tar` loses the executable bit), atomically switch the `current` symlink (`ln -sfn` to a temporary name, then `mv -T`), `sudo -n systemctl restart my-better-renault` (exactly; see the sudo rule), delete all but the newest 3 releases, remove the archive.
5. Smoke check: `curl -fsS http://127.0.0.1:5080/` on the Pi returns the SPA. (It deliberately does not call `/api`, which would hit Renault.)

### Rollback

`./scripts/deploy.ps1 -Rollback` points `current` at the previous release and restarts. Manually:

```sh
ln -sfn /opt/my-better-renault/releases/<previous> /opt/my-better-renault/current && sudo -n systemctl restart my-better-renault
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
| `ssh mbr-pi` asks for a password or is refused | Public key missing from `/home/deploy/.ssh/authorized_keys`, wrong owner/mode on `.ssh` (700) or `authorized_keys` (600), or the account is still locked (`usermod -p '*' deploy`) |
| Deploy fails with `sudo: a password is required` | The restart command differs from the sudo rule (path, `.service` suffix), or the drop-in file is skipped (name with `.`, syntax error: `visudo -c`) |
| Page unreachable from the phone | Tailscale off on the phone, or `tailscale serve` not configured (`tailscale serve status`) |
| Calls take far longer than ~3 s | Pi under load or SD card slow; check `top` while calling |
