// ZuTM (c) Ze'ev Russak <zutm@20032014.xyz> — Apache License 2.0.

using ZuTM.Core.Utm;
using Xunit;

namespace ZuTM.TestEnv.Tests;

public class WindowsGuestRunnerTests
{
    [Fact]
    public void BuildConfiguration_X64Install_OrdersBootDrivesInstallDiskFirst()
    {
        var profile = WinGuestProfile.For(WinGuestArch.X64);
        var config = WindowsGuestRunner.BuildConfiguration(profile, 4096, 4,
            diskPath: @"C:\base.qcow2",
            installImagePath: @"C:\win11-install.img",
            virtioWinIsoPath: null);

        // Drive order becomes bootindex order — the install disk must lead.
        Assert.Equal(2, config.Drives.Count);
        Assert.Equal(UtmValues.DriveImageType.Disk, config.Drives[0].ImageType);
        Assert.Equal(UtmValues.DriveInterface.Usb, config.Drives[0].Interface);
        Assert.Equal(UtmValues.DriveImageType.Disk, config.Drives[1].ImageType);
        Assert.Equal(UtmValues.DriveInterface.Nvme, config.Drives[1].Interface);

        AssertUefiWindowsShape(config, profile);
    }

    [Fact]
    public void BuildConfiguration_Arm64Install_AddsVirtioWinCd()
    {
        var profile = WinGuestProfile.For(WinGuestArch.Arm64);
        var config = WindowsGuestRunner.BuildConfiguration(profile, 4096, 4,
            diskPath: @"C:\base.qcow2",
            installImagePath: @"C:\win11-install.img",
            virtioWinIsoPath: @"C:\virtio-win.iso");

        Assert.Equal(3, config.Drives.Count);
        Assert.Equal(UtmValues.DriveInterface.Usb, config.Drives[0].Interface); // install disk
        Assert.Equal(UtmValues.DriveImageType.Cd, config.Drives[1].ImageType);  // virtio-win CD
        Assert.Equal(UtmValues.DriveInterface.Nvme, config.Drives[2].Interface); // system disk
        Assert.Equal("virtio-net-pci", config.Networks[0].Hardware);

        AssertUefiWindowsShape(config, profile);
        // 'max' gives TCG the virtualized ISA Windows ARM64 needs.
        Assert.Equal("max", config.System.Cpu);
    }

    [Fact]
    public void BuildConfiguration_TestRun_BootsDiskOnly()
    {
        var profile = WinGuestProfile.For(WinGuestArch.X64);
        var config = WindowsGuestRunner.BuildConfiguration(profile, 4096, 4,
            diskPath: @"C:\overlay.qcow2",
            installImagePath: null,
            virtioWinIsoPath: null);

        var drive = Assert.Single(config.Drives);
        Assert.Equal(UtmValues.DriveImageType.Disk, drive.ImageType);
        Assert.Equal(UtmValues.DriveInterface.Nvme, drive.Interface);
    }

    private static void AssertUefiWindowsShape(UtmConfiguration config, WinGuestProfile profile)
    {
        Assert.Equal(profile.SystemArchitecture, config.System.Architecture);
        Assert.Equal(profile.MachineTarget, config.System.Target);
        // Firmware pflash is supplied explicitly by the runner (staged modern
        // EDK2 via extra arguments) — the builder must stay out of it.
        Assert.False(config.Qemu.HasUefiBoot);
        Assert.True(config.Qemu.HasRtcLocalTime); // Windows expects local-time RTC.
        Assert.False(config.Qemu.HasRngDevice);
        Assert.False(config.Qemu.HasBalloonDevice);

        // A display device must exist: the autologon session needs a monitor
        // for the desktop/UIA stack even though nothing renders on the host.
        var display = Assert.Single(config.Displays);
        Assert.Equal(profile.DisplayHardware, display.Hardware);

        // Shared slirp without isolation — the guest must reach 10.0.2.2.
        var network = Assert.Single(config.Networks);
        Assert.Equal(UtmValues.NetworkMode.Shared, network.Mode);
        Assert.False(network.IsIsolateFromHost);
    }
}
