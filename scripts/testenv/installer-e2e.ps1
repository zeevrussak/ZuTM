# ZuTM (c) Ze'ev Russak <zutm@20032014.xyz> — Apache License 2.0.
#
# Installer E2E (host flow): thin wrapper around install-checks.ps1, which
# runs the real msiexec round trip — install, payload, shortcut, launch,
# uninstall — against a built MSI. The same checks also run inside the
# single-use Windows guest (win-run) against a pristine OS.
#
# Usage: powershell -File scripts\testenv\installer-e2e.ps1 -Msi artifacts\ZuTM-x64.msi
# Exit 0 = pass, 1 = fail (message on stdout and stderr).
#
# CI: the installer-x64/installer-arm64 jobs run this right after building
# the MSI (their runners are elevated).

[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Msi
)

$ErrorActionPreference = 'Stop'
$checks = Join-Path $PSScriptRoot 'install-checks.ps1'
if (-not (Test-Path $checks)) { Write-Error "install-checks.ps1 missing next to this script"; exit 1 }

& powershell -NoProfile -ExecutionPolicy Bypass -File $checks -Msi $Msi
exit $LASTEXITCODE
