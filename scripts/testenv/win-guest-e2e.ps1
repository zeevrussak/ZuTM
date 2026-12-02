# ZuTM (c) Ze'ev Russak <zutm@20032014.xyz> — Apache License 2.0.
#
# Single-use Windows guest E2E: boots a disposable overlay on the frozen
# base image, injects the current build's MSI over the guest HTTP channel,
# runs the installer round-trip checks and the UIA New-VM dialog flow against
# the *installed* app on a pristine OS, harvests results, destroys the
# overlay. Prereqs: build-win11-base.ps1 has run for -Arch, and the MSI
# exists (built automatically via build-installer.ps1 when missing).
#
# Usage:
#   powershell -File scripts\testenv\win-guest-e2e.ps1                        # host arch
#   powershell -File scripts\testenv\win-guest-e2e.ps1 -Arch arm64            # native on ARM64 hosts, TCG elsewhere
#   powershell -File scripts\testenv\win-guest-e2e.ps1 -Msi artifacts\ZuTM-x64.msi -KeepOverlay
#
# Results: artifacts\guest-e2e\<arch>\<timestamp>\ (transcripts, MSI logs,
# crash.log, results.zip, summary.json). Exit 0 = pass, 1 = fail.

[CmdletBinding()]
param(
    [ValidateSet('x64', 'arm64')]
    [string]$Arch = '',

    [string]$Msi = '',
    [string]$Distro = 'Alpine Linux (stable) — virt',
    [string]$ResultsDir = '',
    [int]$TimeoutMin = 0,
    [switch]$BuildMsi,
    [switch]$KeepOverlay,
    [switch]$Vnc
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot

if ($Arch -eq '') {
    $Arch = if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { 'arm64' } else { 'x64' }
}

$msiName = "ZuTM-$Arch.msi"
$msiPath = if ($Msi -ne '') { $Msi } else { Join-Path $repoRoot "artifacts\$msiName" }
if (-not (Test-Path $msiPath)) {
    if (-not $BuildMsi) {
        throw "$msiPath not found. Build it first (scripts\build-installer.ps1 -Architecture $Arch) or pass -BuildMsi."
    }
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $repoRoot 'scripts\build-installer.ps1') -Architecture $Arch
    if ($LASTEXITCODE -ne 0) { throw 'build-installer.ps1 failed' }
}

if (-not $env:ZUTM_QEMU_ROOT -and -not (Test-Path (Join-Path $repoRoot 'runtimes\qemu'))) {
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $repoRoot 'scripts\fetch-qemu.ps1')
    if ($LASTEXITCODE -ne 0) { throw 'fetch-qemu.ps1 failed' }
}

$toolArgs = @('run', '--project', (Join-Path $repoRoot 'tools\ZuTM.TestEnv\ZuTM.TestEnv.csproj'), '--', 'win-run',
    '-Arch', $Arch, '-Msi', $msiPath)
if ($Distro -ne '') { $toolArgs += @('-Distro', $Distro) }
if ($ResultsDir -ne '') { $toolArgs += @('-ResultsDir', $ResultsDir) }
if ($TimeoutMin -gt 0) { $toolArgs += @('-TimeoutMin', "$TimeoutMin") }
if ($KeepOverlay) { $toolArgs += '-KeepOverlay' }
if ($Vnc) { $toolArgs += '-Vnc' }

& dotnet @toolArgs
exit $LASTEXITCODE
