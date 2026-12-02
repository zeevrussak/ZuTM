// ZuTM (c) Ze'ev Russak <zutm@20032014.xyz> — Apache License 2.0.

using Xunit;

namespace ZuTM.TestEnv.Tests;

public class WinGuestProfileTests
{
    [Fact]
    public void X64_UsesQ35WithInBoxDevices()
    {
        var profile = WinGuestProfile.For(WinGuestArch.X64);

        Assert.Equal("x86_64", profile.SystemArchitecture);
        Assert.Equal("q35", profile.MachineTarget);
        // e1000e: PCIe-native (q35 has no legacy PCI slots) and in-box on Windows.
        Assert.Equal("e1000e", profile.NetworkHardware);
        // The installer travels as a bootable FAT32 USB disk, never as a CD.
        Assert.Equal(ZuTM.Core.Utm.UtmValues.DriveInterface.Usb, profile.InstallMediaInterface);
        Assert.Equal("VGA", profile.DisplayHardware);
        Assert.False(profile.NeedsVirtioDrivers);
        Assert.Equal("ZuTM-x64.msi", profile.MsiName);
        Assert.Equal("win11-x64-base.qcow2", profile.BaseImageName);
        Assert.Equal("win11-x64-vars.fd", profile.BaseVarsName);
    }

    [Fact]
    public void Arm64_UsesVirtWithVirtioDrivers()
    {
        var profile = WinGuestProfile.For(WinGuestArch.Arm64);

        Assert.Equal("aarch64", profile.SystemArchitecture);
        Assert.Equal("virt", profile.MachineTarget);
        // No in-box e1000 driver on Windows ARM64 — virtio-net staged from virtio-win.
        Assert.Equal("virtio-net-pci", profile.NetworkHardware);
        Assert.Equal(ZuTM.Core.Utm.UtmValues.DriveInterface.Usb, profile.InstallMediaInterface);
        Assert.Equal("virtio-gpu-pci", profile.DisplayHardware);
        Assert.True(profile.NeedsVirtioDrivers);
        Assert.Equal("ZuTM-arm64.msi", profile.MsiName);
    }

    [Fact]
    public void Timeouts_ScaleUpUnderTcg()
    {
        var profile = WinGuestProfile.For(WinGuestArch.X64);

        Assert.True(profile.InstallTimeout(whpx: true) < profile.InstallTimeout(whpx: false));
        Assert.True(profile.RunTimeout(whpx: true) < profile.RunTimeout(whpx: false));
        // Sanity margins: accelerated install within hours, emulated allowed more.
        Assert.True(profile.InstallTimeout(whpx: true) <= TimeSpan.FromHours(3));
        Assert.True(profile.InstallTimeout(whpx: false) >= TimeSpan.FromHours(6));
    }
}

public class WindowsSourcesTests
{
    [Theory]
    [InlineData(nameof(WindowsSources.Tiny11X64))]
    [InlineData(nameof(WindowsSources.Tiny11Arm64))]
    [InlineData(nameof(WindowsSources.VirtioWin))]
    public void Pins_AreComplete(string pinName)
    {
        var pin = pinName switch
        {
            nameof(WindowsSources.Tiny11X64) => WindowsSources.Tiny11X64,
            nameof(WindowsSources.Tiny11Arm64) => WindowsSources.Tiny11Arm64,
            _ => WindowsSources.VirtioWin,
        };

        Assert.StartsWith("https://", pin.Url, StringComparison.Ordinal);
        Assert.EndsWith(".iso", pin.FileName, StringComparison.Ordinal);
        Assert.True(pin.SizeBytes > 100_000_000, "expected a real ISO size");
        Assert.Matches("^[0-9a-f]{64}$", pin.Sha256);
        Assert.True(pin.Sha1.Length == 0 || System.Text.RegularExpressions.Regex.IsMatch(pin.Sha1, "^[0-9a-f]{40}$"));
    }

    [Fact]
    public void PinFor_MapsArchitectures()
    {
        Assert.Same(WindowsSources.Tiny11X64, WindowsSources.PinFor(WinGuestArch.X64));
        Assert.Same(WindowsSources.Tiny11Arm64, WindowsSources.PinFor(WinGuestArch.Arm64));
    }
}
