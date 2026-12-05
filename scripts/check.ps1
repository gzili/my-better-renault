<#
.SYNOPSIS
  The definition-of-done check. Run from anywhere; `-Scope all` before declaring work done.

.EXAMPLE
  ./scripts/check.ps1
  ./scripts/check.ps1 -Scope backend
#>
[CmdletBinding()]
param(
    [ValidateSet('all', 'backend', 'frontend')]
    [string] $Scope = 'all'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$web = Join-Path $root 'src/web'
$openApi = Join-Path $root 'src/MyBetterRenault.Api/openapi.json'

function Invoke-Step {
    param([string] $Name, [scriptblock] $Action)
    Write-Host "==> $Name" -ForegroundColor Cyan
    $watch = [Diagnostics.Stopwatch]::StartNew()
    # Native tools write progress to stderr; Windows PowerShell 5.1 would turn that into terminating
    # errors under 'Stop'. Exit codes decide success.
    $ErrorActionPreference = 'Continue'
    & $Action
    if ($LASTEXITCODE -ne 0) {
        Write-Host "FAILED: $Name (exit code $LASTEXITCODE)" -ForegroundColor Red
        exit 1
    }
    Write-Host ("    ok ({0:N1} s)" -f $watch.Elapsed.TotalSeconds) -ForegroundColor DarkGray
}

function Get-FileHashOrNull([string] $Path) {
    if (Test-Path $Path) { (Get-FileHash $Path -Algorithm SHA256).Hash } else { $null }
}

Push-Location $root
try {
    if ($Scope -in 'all', 'backend') {
        $openApiBefore = Get-FileHashOrNull $openApi
        Invoke-Step 'backend: build (warnings are errors; regenerates openapi.json)' {
            dotnet build MyBetterRenault.slnx --configuration Release --nologo
        }
        Invoke-Step 'backend: openapi.json is up to date' {
            if ((Get-FileHashOrNull $openApi) -ne $openApiBefore) {
                Write-Host '    openapi.json changed during the build. It has been regenerated; review it, then run' -ForegroundColor Yellow
                Write-Host '    `pnpm --dir src/web api:generate` and include both files in the change.' -ForegroundColor Yellow
                $global:LASTEXITCODE = 1
            }
        }
        Invoke-Step 'backend: tests' {
            dotnet test --solution MyBetterRenault.slnx --configuration Release --no-build
        }
    }

    if ($Scope -in 'all', 'frontend') {
        Invoke-Step 'frontend: install (frozen lockfile)' { pnpm --dir $web install --frozen-lockfile }
        Invoke-Step 'frontend: api types match openapi.json' { pnpm --dir $web api:check }
        Invoke-Step 'frontend: format' { pnpm --dir $web format:check }
        Invoke-Step 'frontend: lint' { pnpm --dir $web lint }
        Invoke-Step 'frontend: typecheck' { pnpm --dir $web typecheck }
        Invoke-Step 'frontend: tests' { pnpm --dir $web test }
        Invoke-Step 'frontend: build' { pnpm --dir $web build }
        Invoke-Step 'frontend: storybook build' { pnpm --dir $web storybook:build }
    }

    Write-Host "All checks passed ($Scope)." -ForegroundColor Green
}
finally {
    Pop-Location
}
