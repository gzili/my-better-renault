<#
.SYNOPSIS
  Publishes the app for the Pi and switches it live, or rolls back to the previous release.
  Run only when the user asks. Setup, layout and the sudo rule: docs/deployment.md.

.EXAMPLE
  ./scripts/deploy.ps1
  ./scripts/deploy.ps1 -Rollback
#>
[CmdletBinding()]
param(
    [switch] $Rollback
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$configPath = Join-Path $PSScriptRoot 'deploy.local.json'
$base = '/opt/my-better-renault'

if (-not (Test-Path $configPath)) {
    throw "Missing $configPath. Copy scripts/deploy.example.json and set the SSH host alias from ~/.ssh/config."
}
$sshHost = (Get-Content $configPath -Raw | ConvertFrom-Json).host
if (-not $sshHost) { throw "$configPath has no 'host'." }

function Invoke-Native {
    param([string] $Name, [scriptblock] $Action)
    Write-Host "==> $Name" -ForegroundColor Cyan
    # Native tools write progress to stderr; Windows PowerShell 5.1 would turn that into terminating
    # errors under 'Stop'. Exit codes decide success.
    $ErrorActionPreference = 'Continue'
    & $Action
    if ($LASTEXITCODE -ne 0) { throw "FAILED: $Name (exit code $LASTEXITCODE)" }
}

function Invoke-Remote {
    param([string] $Name, [string] $Script)
    # Base64 in the command line, not piped to `bash -s`: PowerShell's stdin to native commands
    # can add a BOM (which silently disables `set -e` on line 1) and CRLF line endings.
    $bytes = [Text.Encoding]::ASCII.GetBytes(($Script -replace "`r`n", "`n") + "`n")
    $encoded = [Convert]::ToBase64String($bytes)
    Invoke-Native $Name { & ssh -o BatchMode=yes $sshHost "echo $encoded | base64 -d | bash" }
}

# Shared by deploy and rollback. Restarting with Type=notify returns once the app reports ready;
# the loop only covers a slow first request. Never calls /api, which would hit Renault; /health
# fetches at most a Gigya JWT and never reaches the car (docs/architecture.md#health).
$restartAndSmoke = @'
sudo -n systemctl restart my-better-renault
for i in $(seq 1 30); do
  if curl -fsS -o /dev/null http://127.0.0.1:5080/; then break; fi
  if [ "$i" -eq 30 ]; then
    echo "Smoke check failed: http://127.0.0.1:5080/ did not answer. As root: journalctl -u my-better-renault -n 50" >&2
    exit 1
  fi
  sleep 1
done
release=$(readlink "$base/current")
# No -f: Unhealthy is a 503 with a body. Releases from before /health answer 404 or the SPA's HTML
# (a rollback target during the M10 transition): those pass with a notice.
response=$(curl -sS --max-time 60 -w '\n%{http_code} %{content_type}' http://127.0.0.1:5080/health) || {
  echo "Smoke check failed: http://127.0.0.1:5080/health did not answer." >&2
  exit 1
}
body=$(printf '%s\n' "$response" | sed '$d')
meta=$(printf '%s\n' "$response" | tail -n 1)
code=${meta%% *}
content_type=${meta#* }
if [ "$code" = 404 ] || [ "${content_type%%;*}" != application/json ]; then
  echo "Smoke check passed: $release (it has no /health: the Renault login was not checked)"
  exit 0
fi
status=$(printf '%s' "$body" | sed -n 's/^{"status":"\([A-Za-z]*\)".*/\1/p')
reason=$(printf '%s' "$body" | sed -n 's/.*"reason":"\(.*\)"}$/\1/p')
case "$status" in
  Healthy)
    echo "Smoke check passed: $release ($body)" ;;
  Degraded)
    echo "WARNING: Gigya did not give a JWT, so the Renault login was not checked: $reason"
    echo "Smoke check passed with a warning: $release. Renault may be down; recheck later: curl -s http://127.0.0.1:5080/health" ;;
  *)
    echo "Smoke check failed: $release is ${status:-unreadable}: $reason" >&2
    echo "Not rolled back: the credential file lives outside the release. Fix it (docs/deployment.md#troubleshooting), then: curl -s http://127.0.0.1:5080/health" >&2
    exit 1 ;;
esac
exit 0
'@

if ($Rollback) {
    Invoke-Remote 'roll back to the previous release' (@"
set -euo pipefail
base=$base
"@ + @'

cur=$(basename "$(readlink -f "$base/current")")
prev=$(ls -1 "$base/releases" | sort | awk -v c="$cur" '$0 < c' | tail -n 1)
if [ -z "$prev" ]; then echo "No release older than $cur." >&2; exit 1; fi
echo "Switching $cur -> $prev"
ln -sfn "$base/releases/$prev" "$base/current.tmp"
mv -T "$base/current.tmp" "$base/current"
'@ + "`n" + $restartAndSmoke)
    Write-Host 'Rolled back.' -ForegroundColor Green
    exit 0
}

$publishDir = Join-Path $root 'artifacts/deploy/publish'
$timestamp = (Get-Date).ToUniversalTime().ToString('yyyyMMddTHHmmssZ')
$archiveName = "upload-$timestamp.tgz"
$archive = Join-Path $root "artifacts/deploy/$archiveName"

if (Test-Path $publishDir) { Remove-Item -Recurse -Force $publishDir }
New-Item -ItemType Directory -Force (Split-Path $archive) | Out-Null

# ReadyToRun comes from the csproj; no trimming: docs/adr/0011-single-process-hosting-readytorun-deploy.md.
Invoke-Native 'publish linux-arm (builds the SPA)' {
    dotnet publish (Join-Path $root 'src/MyBetterRenault.Api') -c Release -r linux-arm --self-contained -o $publishDir --nologo
}
# Windows' bsdtar explicitly: a Git Bash `tar` on PATH would read C:\ as a remote host.
Invoke-Native 'pack' { & "$env:SystemRoot\System32\tar.exe" -czf $archive -C $publishDir . }
# Streamed over ssh, not scp: DietPi's Dropbear has neither an SFTP server (modern scp) nor an scp
# binary (scp -O). cmd's `<` because PowerShell pipes text, which would corrupt the archive.
Invoke-Native 'upload' {
    & cmd.exe /d /c "ssh -o BatchMode=yes $sshHost `"cat > $base/$archiveName`" < `"$archive`""
}

Invoke-Remote 'install, switch and restart' (@"
set -euo pipefail
base=$base
release=`$base/releases/$timestamp
archive=`$base/$archiveName
"@ + @'

mkdir "$release"
# -m: the dev machine's clock may run ahead of the Pi's ("time stamp in the future" warnings).
tar -m -xzf "$archive" -C "$release"
rm -f "$archive"
# Windows tar does not record the executable bit.
chmod +x "$release/MyBetterRenault.Api"
ln -sfn "$release" "$base/current.tmp"
mv -T "$base/current.tmp" "$base/current"
# Keep the newest 3 releases, and never the one `current` points to (e.g. after a rollback).
cur=$(basename "$(readlink -f "$base/current")")
ls -1 "$base/releases" | sort | head -n -3 | { grep -vx "$cur" || true; } | sed "s|^|$base/releases/|" | xargs -r rm -rf
'@ + "`n" + $restartAndSmoke)

Remove-Item -Force $archive
Write-Host "Deployed release $timestamp." -ForegroundColor Green
