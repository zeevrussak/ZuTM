# ZuTM Architecture

**ZuTM © 2026 Ze'ev Russak <zutm@20032014.xyz>** — Apache License 2.0
(copies and derived works must credit the author; see LICENSE.TXT / AGENTS.md).

## 1. What ZuTM is

A Windows 11 (x64 + ARM64) virtualization front-end in the spirit of
[UTM for macOS](https://github.com/utmapp/UTM): a native Fluent (WinUI 3)
application that drives **QEMU**, exposes **SPICE** consoles, uses
**hardware acceleration** where the platform allows, and is **file-format
compatible with UTM** — `.utm` bundles move between the two apps.

Clean-room boundary: no UTM source is included or derived from; the format
compatibility layer is specified in
[utm-compatibility.md](utm-compatibility.md) and implemented from that spec.

## 2. Component map

```
┌────────────────────────────────────────────────────────────┐
│ ZuTM.App (WinUI 3, net10.0-windows10.0.26100)              │
│  MainWindow ─ VmListView ─ VmDetailView ─ NewVmDialog      │
│  SettingsDialog (VM folder, updates, About/credits)        │
│  ViewModels: Main / VmItem / Update (hand-rolled MVVM)     │
│  Services: VmLibraryService, AppSettings                   │
└───────┬──────────────────┬──────────────────┬──────────────┘
        │                  │                  │
┌───────▼──────┐  ┌────────▼───────┐  ┌───────▼────────┐
│ ZuTM.Core    │  │ ZuTM.Spice     │  │ ZuTM.Update    │
│ Plist (XML + │  │ remote-viewer  │  │ semver, GitHub │
│  bplist00)   │  │ console host   │  │ Releases feed, │
│ UTM config + │  └────────────────┘  │ SHA-256 verify │
│  .utm bundles│                      │ msiexec handoff│
│ QEMU cmdline │                      └────────────────┘
│  + WHPX/TCG  │
│ QMP client,  │
│  VM process  │
└──────┬───────┘
       │ spawn
┌──────▼───────────────────────────────────────────┐
│ QEMU (GPLv2, separate program, bundled)          │
│  -accel whpx | tcg   -spice …   -qmp tcp …       │
└──────────────────────┬───────────────────────────┘
                       │ SPICE / TCP (loopback)
             remote-viewer (virt-viewer, GPLv2+)
```

## 3. Key flows

### 3.1 Starting a VM
1. `VmLibraryService.StartAsync` → `QemuRuntime.Discover()` (bundled
   `runtimes\qemu`, or `ZUTM_QEMU_ROOT`, or dev checkout).
2. `PortAllocator` reserves loopback TCP ports (SPICE, QMP, serial, guest agent).
3. `QemuCommandLineBuilder` maps the `UtmConfiguration` to argv (pure, unit-pinned).
4. `QemuVmProcess.StartAsync` spawns QEMU, streams stdout/stderr to the
   bundle's `Data\debug.log`, then connects `QmpClient` (retry while QEMU boots).
5. `SpiceConsoleLauncher` opens remote-viewer on the SPICE port.
6. Stop = `system_powerdown` via QMP → 30 s grace → `Kill(entireProcessTree)`.

### 3.2 UTM compatibility
- Bundle = directory `*.utm` with `config.plist` (XML plist) + `Data\`.
- Reader accepts `ConfigurationVersion` 4 (`Apple` backend → clear refusal).
- **Lossless rule:** every key ZuTM doesn't model is captured per-section and
   re-emitted verbatim; enum-ish fields are raw strings. Pinned by round-trip
   unit tests against a real-world UTM fixture.
- Host-only state (external drive paths, window placement) lives in
  `zutm-state.json` — UTM never sees it, and deleting it is harmless.

### 3.3 Acceleration matrix

| Host | Guest | Accelerator |
|---|---|---|
| x64 (WHPX feature on) | x86_64 / i386 | **WHPX** (hardware) |
| x64 | anything else | TCG JIT (multi-thread) |
| ARM64 (WHPX feature on; Win11 24H2+) | aarch64 | **WHPX** (hardware, native QEMU from qemu.weilnetz.de/aarch64) |
| ARM64 | anything else | TCG JIT |
| WHPX feature off | any | TCG |

`AcceleratorDetector` probes `WHvGetCapability(HypervisorPresent)` via
P/Invoke (arm64-safe, no x64-only imports), classifying the failure as
"feature off" (WHv API not exported) or "hypervisor not running" (exported
but `HypervisorPresent` false). The VM details pane turns this into an
actionable notice: `WhpFeature` offers one-click enablement for the
`HypervisorPlatform` optional feature by running
`dism /Online /Enable-Feature /FeatureName:HypervisorPlatform /All /NoRestart`
in an elevated process (UAC collects consent; ZuTM itself stays
un-elevated), and reports the pending-restart state afterwards.

### 3.4 Online updates
1. `UpdateChecker` → GitHub `releases/latest` (repo configurable).
2. Strict semver comparison (`SemanticVersion`, spec §11 precedence).
3. Asset `ZuTM-{x64|arm64}.msi` matching the running architecture.
4. `UpdateInstaller.DownloadVerifiedAsync` — streamed download + progress,
   SHA-256 (GitHub asset digest) + size verification, tamper ⇒ delete + refuse.
5. `msiexec /i` major-upgrade (in-place; old version uninstalled by MSI).
   Code signing (Authenticode) is the release pipeline's job.

### 3.5 Official Linux installer ISOs
The new-VM dialog offers official Linux installers (Ubuntu LTS desktop/server,
Debian netinst, Arch, Alpine virt, openSUSE Tumbleweed net-install) plus a
free-form URL box:

- `DistroIsoCatalog` holds the distributors' own index/direct URLs; index
  entries resolve at creation time to the newest release on the listing
  (distributors keep several point releases online and purge old ones, so
  file names are never hard-coded).
- The resolved ISO **downloads into the bundle's `Data\`** via
  `RemoteIsoDownloader` (streamed, progress in the dialog, `.part` staging so
  a cancelled download never looks complete). It then attaches like any
  local CD — `DetachCdDrives` reclaims the space after install, clones copy it.
- Why a download instead of QEMU's curl block driver streaming the ISO from
  the distributor at run time: on Windows, libcurl's socket cannot be
  registered with QEMU's Win32 AIO loop ("fd is not a socket, AIO
  implementation is missing" — known upstream limitation; only qemu-img's
  synchronous path works). The `QemuCommandLineBuilder` still supports
  `file.driver=https,file.url=…` backends for runtimes where this works;
  `zutm-state.json` `externalDrivePaths` accepts URLs for such advanced
  setups, and clones carry them over.

## 4. Deployment

- **MSI per architecture** (WiX v6): `ZuTM-x64.msi`, `ZuTM-arm64.msi`;
  per-machine, embedded cabinets, `MajorUpgrade` with
  `AllowSameVersionUpgrades`; Start-menu shortcut; clean uninstall
  (`RemoveFolder` + standard MSI rollback). `scripts/build-installer.ps1`
  publishes self-contained + harvests files with `wix heat`.
- QEMU + remote-viewer bundle under `runtimes\` (GPL components shipped as
  separate programs — see NOTICE).
- CI (`.github/workflows/ci.yml`): unit tests (x64 Debug+Release), E2E with a
  real QEMU, both MSIs, and on `v*` tags a GitHub Release with SHA256SUMS —
  the feed the in-app updater reads.

## 5. Testing strategy

| Layer | Suite | Approach |
|---|---|---|
| Plist engine | `ZuTM.Core.Tests` | XML/binary round-trips, hand-assembled binary fixture, malformed inputs |
| UTM compat | `ZuTM.Core.Tests` | Real-world config.plist fixture; lossless round-trip incl. unknown keys + future enum values |
| QEMU cmdline | `ZuTM.Core.Tests` | Pure builder; per-feature argv assertions + Windows-divergence warnings |
| QMP | `ZuTM.Core.Tests` | In-process fake QMP server; handshake, ids, events, errors, concurrency, disconnects |
| Bundles | `ZuTM.Core.Tests` | Real temp-dir load/save/import/atomicity |
| Update | `ZuTM.Update.Tests` | Mock HTTP; semver precedence matrix; tamper/size rejection |
| E2E | `ZuTM.E2E` (`ZUTM_E2E=1`) | Real QEMU boot + QMP lifecycle; on-disk bundle round-trip; Alpine VM suites below |
| VM E2E (headless) | `ZuTM.E2E` | Boots `testimages/alpine-headless.qcow2` (unattended install by `tools/ZuTM.TestEnv`), logs in over the serial console, runs commands, verifies via QMP, powers off cleanly |
| VM E2E (desktop) | `ZuTM.E2E` | Boots `testimages/alpine-xfce.qcow2` (XFCE + spice-vdagent + qemu-guest-agent + ImageMagick/xdotool), verifies the SPICE server, captures the desktop from inside the guest, drives the UI host-side and cross-verifies the effect in the guest |

## 6. Deliberate v0.1 limitations (roadmap)

- Legacy (pre-v4) UTM configs → migrate on load (UTM accepts after upgrading
  the bundle on a Mac once).
- TPM (needs swtpm on Windows), VirtFS caveats, bridged networking (no bundled
  bridge backend on Windows QEMU — falls back to shared NAT with a warning).
- ARM64 hosts fetch the native QEMU build (qemu.weilnetz.de/aarch64) automatically.
- In-app config editing of every section (model + save exist; full editors land
  with the settings-UI milestone), snapshots, `remote-viewer` HWND embedding
  inside the main window (today: external window).

## 7. E2E testing environment

`scripts/testenv/build-images.ps1` builds (idempotently, no human input):

- `testimages/alpine-virt.iso` — verified Alpine "virt" ISO (SHA-256 against
  the published `.sha256`).
- `testimages/alpine-headless.qcow2` — unattended Alpine install driven
  entirely over the serial console by `tools/ZuTM.TestEnv` (login, `setup-disk`,
  extlinux serial console, serial getty, root password). Boots to a serial
  login in seconds under TCG.
- `testimages/alpine-xfce.qcow2` — overlay on headless + XFCE + lightdm
  autologin + **spice-vdagent + qemu-guest-agent** (the SPICE/GA client tools)
  + ImageMagick/xdotool (guest-side capture/actuation) + an autostarted
  xfce4-terminal as the keyboard-focus sink.

Host→guest interaction model (verified by the suites):

- **Serial console** (`SerialConsoleSession`): expect-style driver with
  split-marker completion (`echo ZDO""NE` vs `ZDONE` — markers can never match
  the echoed input), ANSI DSR auto-reply (busybox ash wedges otherwise), and
  serialized writes (concurrent NetworkStream writes corrupt the stream).
- **QMP**: lifecycle + `send-key` + `screendump` where supported.
- **qemu-guest-agent**: QEMU does not proxy `guest-*` over QMP — the qga
  chardev socket *is* the GA protocol endpoint; the suite speaks newline-JSON
  to it directly (`guest-ping`/`guest-exec`).

Known platform caveats encoded in the tests: this QEMU Windows build drops
`screendump` to absolute paths silently, only dumps the legacy VGA plane
(black once the guest uses a KMS scanout — hence guest-side capture), and its
headless `send-key` never reaches guest evdev (hence the guest-agent
actuator); a SPICE client attached via remote-viewer provides real
vdagent-driven input for interactive use.

### 7.1 Windows guests — single-use app/installer E2E

`scripts/testenv/build-win11-base.ps1` builds (once per arch, no human input)
a **frozen** Windows base image; `scripts/testenv/win-guest-e2e.ps1` runs each
test cycle on a disposable copy of it — the app and installer are validated on
a pristine Windows, not the developer's machine:

- `testimages/win11-iso/` — pinned downloads: tiny11 x64/arm64 (NTDEV's
  archive.org item; archive-published SHA-1 + download-computed SHA-256, both
  verified), the virtio-win driver ISO (ARM64 only), wimlib (wimsplit), and
  the modern Fedora EDK2 firmware RPMs. `-IsoPath` accepts any local Windows
  11 ISO instead — the autounattend carries the LabConfig TPM/SecureBoot/RAM/
  CPU/storage bypasses, so stock media installs too.
- `testimages/win11-<arch>-install.img` — the bootable FAT32 USB-disk media
  (cached by ISO SHA): the ISO's tree, extracted with 7-Zip, with
  `install.wim` split into `install.swm` parts under FAT32's 4 GiB file
  ceiling (solid LZMS WIMs are exported non-solid first) and the generated
  `autounattend.xml` at the root. **Why a disk and not the CD**: on this
  QEMU/EDK2 stack the El Torito boot wedges — `cdboot.efi` starts, waits for
  a keypress that no injectable input satisfies (it races the firmware's own
  PS/2 driver for the raw keyboard), and resets the machine in a loop.
  Booting the same tree from a FAT32 USB disk (the Rufus approach) skips
  cdboot's CD gate entirely. The FAT32 image is written by ZuTM.TestEnv's
  own writer (MBR + FAT32 + LFN, files as single extents) — validated
  against the firmware's FAT driver by the unit-tested round-trip and by
  the shell probes used during development. A small QEMU virtual-FAT stick
  still carries the provisioning scripts + `startup.nsh` fallback.
- `testimages/win11-<arch>-base.qcow2` + `win11-<arch>-vars.fd` — unattended
  install under QEMU (WHPX on a matching host, TCG otherwise — the ARM64
  guest runs natively on ARM64 hosts and emulated, slowly, on x64) with the
  staged modern firmware (the QEMU-bundled EDK2 predates 24H2+ media).
  FirstLogonCommands provision persistent autologon (`zutm`), UAC off, a
  frozen `runner.ps1` in Startup, and never-sleep power. Provisioning writes
  stage markers over the serial UART (plus a CR heartbeat that satisfies
  input gates during boot); the **freeze point** is the second boot —
  autologon proved, runner ready, powered off. Only then is
  `win11-<arch>-base.ready.json` stamped and the base + NVRAM set read-only.
- Per-arch guest shape (`WinGuestProfile`): x64 = q35 + e1000e + VGA (all
  in-box drivers); ARM64 = `virt` + virtio-net/virtio-gpu (drivers staged
  from virtio-win during provisioning). System disk is NVMe on both. A
  display device always exists — the autologon session needs a monitor for
  the desktop/UIA stack — but `-display none` keeps host windows off (SPICE
  on loopback remains for debugging).
- **Run cycle** (`win-run`): `qemu-img` overlay on the base + a copy of the
  frozen UEFI vars (blank vars would boot to the UEFI shell — the Windows
  boot entry lives in NVRAM). A loopback `HttpListener` serves the run plan
  (`manifest.json`), the MSI and the repo's current test scripts to the guest
  over slirp (`http://10.0.2.2:<port>`); the frozen runner downloads them,
  executes `install-checks.ps1` (the shared msiexec round trip) and
  `ui-drive.ps1` (UIA New-VM dialog) against the *installed* app, uploads
  transcripts/MSI logs/crash.log as `results.zip`, posts the final verdict,
  and shuts down. The overlay is destroyed afterwards (`-KeepOverlay` for
  postmortem); results land in `artifacts/guest-e2e/<arch>/<timestamp>/`.

Freeze semantics: the base is never booted directly; every cycle starts from
a fresh overlay, so tests always see a just-installed machine. Only the OS +
runner are frozen — all test logic ships per-run, so script edits never
require re-freezing the image.

CI: `win-guest-e2e-x64` / `win-guest-e2e-arm64` (manual `workflow_dispatch`)
run the cycle on self-hosted runners labeled `Windows`/`X64` or `ARM64` +
`nested-virt`; hosted runners can't provide WHPX nesting or Windows-media
licensing. Licensing note: tiny11 is an unofficial modified Windows 11 image
— a valid Windows license remains the user's responsibility; ISOs and built
images are never committed or redistributed (`testimages/` is gitignored).
