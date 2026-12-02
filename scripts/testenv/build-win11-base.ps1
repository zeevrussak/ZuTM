# ZuTM (c) Ze'ev Russak <zutm@20032014.xyz> — Apache License 2.0.
#
# Builds the frozen Windows base image for single-use app/installer E2E:
# downloads the pinned tiny11 ISO (or uses -IsoPath), installs Windows
# unattended under QEMU (WHPX on a matching host, TCG otherwise), provisions
# the autologon test user + frozen runner, verifies the autologon boot, then
# freezes testimages/win11-<arch>-base.qcow2 (+ UEFI vars + ready sidecar).
# Run once; delete the image (or 'clean') to rebuild.
#
# Usage:
#   powershell -File scripts\testenv\build-win11-base.ps1                       # host arch, tiny11 pin
#   powershell -File scripts\testenv\build-win11-base.ps1 -Arch arm64           # native on ARM64 hosts, TCG elsewhere
#   powershell -File scripts\testenv\build-win11-base.ps1 -IsoPath D:\iso\win11.iso
#
# Options:
#   -Arch x64|arm64, -IsoPath, -IsoUrl, -IsoSha256, -ImageName (WIM image name),
#   -MemoryMib (4096), -CpuCount (4), -DiskGiB (40), -TimeoutMin, -Vnc
#
# Licensing: tiny11 is an unofficial modified Windows 11 image; a valid
# Windows license remains your responsibility. The ISO and the built image
# are never committed or redistributed.

[CmdletBinding()]
param(
    [ValidateSet('x64', 'arm64')]
    [string]$Arch = '',

    [string]$IsoPath = '',
    [string]$IsoUrl = '',
    [string]$IsoSha256 = '',
    [string]$ImageName = 'Windows 11 Pro',
    [int]$MemoryMib = 4096,
    [int]$CpuCount = 4,
    [int]$DiskGiB = 40,
    [int]$TimeoutMin = 0,
    [switch]$Vnc
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot

# Prereq: QEMU runtime (same as every other testenv flow).
if (-not $env:ZUTM_QEMU_ROOT -and -not (Test-Path (Join-Path $repoRoot 'runtimes\qemu'))) {
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $repoRoot 'scripts\fetch-qemu.ps1')
    if ($LASTEXITCODE -ne 0) { throw 'fetch-qemu.ps1 failed' }
}

$toolArgs = @('run', '--project', (Join-Path $repoRoot 'tools\ZuTM.TestEnv\ZuTM.TestEnv.csproj'), '--', 'win-base')
if ($Arch -ne '') { $toolArgs += @('-Arch', $Arch) }
if ($IsoPath -ne '') { $toolArgs += @('-IsoPath', $IsoPath) }
if ($IsoUrl -ne '') { $toolArgs += @('-IsoUrl', $IsoUrl) }
if ($IsoSha256 -ne '') { $toolArgs += @('-IsoSha256', $IsoSha256) }
if ($ImageName -ne '') { $toolArgs += @('-ImageName', $ImageName) }
if ($MemoryMib -ne 4096) { $toolArgs += @('-MemoryMib', "$MemoryMib") }
if ($CpuCount -ne 4) { $toolArgs += @('-CpuCount', "$CpuCount") }
if ($DiskGiB -ne 40) { $toolArgs += @('-DiskGiB', "$DiskGiB") }
if ($TimeoutMin -gt 0) { $toolArgs += @('-TimeoutMin', "$TimeoutMin") }
if ($Vnc) { $toolArgs += '-Vnc' }

& dotnet @toolArgs
exit $LASTEXITCODE
