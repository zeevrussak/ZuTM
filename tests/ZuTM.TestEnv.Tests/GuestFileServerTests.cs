// ZuTM (c) Ze'ev Russak <zutm@20032014.xyz> — Apache License 2.0.

using Xunit;

namespace ZuTM.TestEnv.Tests;

public class GuestFileServerTests
{
    [Theory]
    [InlineData(null, "results.zip")]
    [InlineData("", "results.zip")]
    [InlineData("results.zip", "results.zip")]
    [InlineData("guest-results.zip", "guest-results.zip")]
    [InlineData("..\\..\\windows\\system32\\evil.zip", ".._.._windows_system32_evil.zip")]
    [InlineData("../../etc/passwd", ".._.._etc_passwd.zip")]
    [InlineData("a/b\\c.zip", "a_b_c.zip")]
    [InlineData("no-extension", "no-extension.zip")]
    [InlineData("a<b>:c|d?.zip", "a_b__c_d_.zip")]
    public void SanitizeUploadName_ContainsTheUpload(string? input, string expected)
    {
        Assert.Equal(expected, GuestFileServer.SanitizeUploadName(input));
    }
}

public class GuestRunJsonTests
{
    [Fact]
    public void Manifest_RoundTrips()
    {
        var manifest = new GuestManifest
        {
            Payload = ["zutm.msi", "install-checks.ps1"],
            Steps =
            [
                new GuestStep { Name = "install", File = "install-checks.ps1", Arguments = "-Msi x", TimeoutSeconds = 900 },
                new GuestStep { Name = "ui", File = "ui-drive.ps1", Arguments = "-AppExe y", TimeoutSeconds = 300, ContinueOnFailure = true },
            ],
        };

        var roundTrip = GuestRunJson.Deserialize<GuestManifest>(GuestRunJson.Serialize(manifest))!;

        Assert.Equal(1, roundTrip.Schema);
        Assert.Equal(manifest.Payload, roundTrip.Payload);
        Assert.Equal(2, roundTrip.Steps.Count);
        Assert.Equal("install", roundTrip.Steps[0].Name);
        Assert.Equal("-Msi x", roundTrip.Steps[0].Arguments);
        Assert.Equal(900, roundTrip.Steps[0].TimeoutSeconds);
        Assert.False(roundTrip.Steps[0].ContinueOnFailure);
        Assert.True(roundTrip.Steps[1].ContinueOnFailure);
    }

    [Fact]
    public void Report_RoundTrips_WithCamelCaseContract()
    {
        var json = """
            {"overall":"pass","steps":[{"step":"install-checks","exitCode":0,"durationMs":42000}]}
            """;

        var report = GuestRunJson.Deserialize<GuestRunReport>(json)!;

        Assert.Equal("pass", report.Overall);
        var step = Assert.Single(report.Steps);
        Assert.Equal("install-checks", step.Step);
        Assert.Equal(0, step.ExitCode);
        Assert.Equal(42000, step.DurationMs);
    }
}

public class BaseImageSidecarTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("zutm-sidecar-tests-").FullName;

    [Fact]
    public void SaveLoad_RoundTrips()
    {
        var baseDisk = Path.Combine(_root, "win11-x64-base.qcow2");
        File.WriteAllText(baseDisk, "image");
        var sidecar = new BaseImageSidecar
        {
            Arch = "x64",
            IsoName = "tiny11-x64.iso",
            IsoSource = "https://archive.org/download/tiny11_25H2/tiny11_25H2_Nov25.iso",
            IsoSha256 = "ab",
            VirtioWinSha256 = null,
            QemuRoot = @"D:\src\ZuTM\runtimes\qemu",
            Accelerated = true,
            CreatedUtc = DateTimeOffset.UtcNow,
        };

        sidecar.Save(baseDisk);
        var loaded = BaseImageSidecar.Load(baseDisk);

        Assert.Equal(sidecar.Arch, loaded.Arch);
        Assert.Equal(sidecar.IsoName, loaded.IsoName);
        Assert.Equal(sidecar.IsoSource, loaded.IsoSource);
        Assert.Equal(sidecar.IsoSha256, loaded.IsoSha256);
        Assert.Null(loaded.VirtioWinSha256);
        Assert.Equal(sidecar.QemuRoot, loaded.QemuRoot);
        Assert.True(loaded.Accelerated);
    }

    [Fact]
    public void Load_ThrowsWithoutSidecar()
    {
        var baseDisk = Path.Combine(_root, "missing-base.qcow2");
        Assert.Throws<InvalidOperationException>(() => BaseImageSidecar.Load(baseDisk));
    }

    [Fact]
    public void Load_ThrowsOnNewerSchema()
    {
        var baseDisk = Path.Combine(_root, "future-base.qcow2");
        File.WriteAllText(baseDisk, "image");
        File.WriteAllText(
            BaseImageSidecar.PathFor(baseDisk),
            """{"schema":99,"arch":"x64"}""");

        Assert.Throws<InvalidOperationException>(() => BaseImageSidecar.Load(baseDisk));
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}
