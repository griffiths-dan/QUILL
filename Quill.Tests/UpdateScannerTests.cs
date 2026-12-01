using Quill.Core.Services;
using Xunit;

namespace Quill.Tests;

public class UpdateScannerTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "quill-update-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    private void Touch(params string[] parts)
    {
        var path = Path.Combine(new[] { _dir }.Concat(parts).ToArray());
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "");
    }

    [Theory]
    [InlineData("Quill_v0.1.3_2026-09-21.zip", "0.1.3", "2026-09-21")]
    [InlineData("quill_V10.2.0_2027-01-05.ZIP", "10.2.0", "2027-01-05")]
    public void ParsesTheDeployZipName(string name, string version, string date)
    {
        Assert.True(UpdateScanner.TryParse(name, out var v, out var d));
        Assert.Equal(Version.Parse(version), v);
        Assert.Equal(DateOnly.Parse(date), d);
    }

    [Theory]
    [InlineData("Quill_2026-09-11.zip")]
    [InlineData("Quill_v0.1.zip")]
    [InlineData("Quill_v0.1.3_2026-13-40.zip")]
    [InlineData("Quill_v0.1.3_2026-09-21.zip.tmp")]
    [InlineData("Quill_v0.1.3_2026-09-21.exe")]
    public void RejectsOtherNames(string name)
    {
        Assert.False(UpdateScanner.TryParse(name, out _, out _));
    }

    [Fact]
    public void ListsBuildsInTheFolderAndOneLevelDownNewestFirst()
    {
        Touch("Quill_v0.1.2_2026-09-17.zip");
        Touch("App Versions", "Quill_v0.2.0_2026-09-25.zip");
        Touch("App Versions", "Quill_v0.1.3_2026-09-21.zip");
        Touch("App Versions", "Old", "Quill_v9.9.9_2026-01-01.zip");   // two levels down: ignored
        Touch("Shared Templates", "Default.json");
        Touch("notes.txt");

        var builds = UpdateScanner.ListBuilds(_dir);

        Assert.Equal(new[] { "0.2.0", "0.1.3", "0.1.2" }, builds.Select(b => b.Version.ToString()));
        Assert.EndsWith(Path.Combine("App Versions", "Quill_v0.2.0_2026-09-25.zip"), builds[0].ZipPath);
        Assert.Equal("v0.2.0 (2026-09-25)", builds[0].Label);
    }

    [Fact]
    public void FindNewerOffersOnlyAStrictlyNewerBuild()
    {
        Touch("Quill_v0.2.0_2026-09-25.zip");

        Assert.NotNull(UpdateScanner.FindNewer(_dir, new Version(0, 1, 3, 0)));
        Assert.Null(UpdateScanner.FindNewer(_dir, new Version(0, 2, 0, 0)));
        Assert.Null(UpdateScanner.FindNewer(_dir, new Version(1, 0, 0, 0)));
    }

    [Fact]
    public void MissingOrEmptyFolderOffersNothing()
    {
        Assert.Null(UpdateScanner.FindNewer(Path.Combine(_dir, "nope"), new Version(0, 0, 1)));
        Assert.Null(UpdateScanner.FindNewer("", new Version(0, 0, 1)));
        Directory.CreateDirectory(_dir);
        Assert.Empty(UpdateScanner.ListBuilds(_dir));
    }

    [Fact]
    public void NormalizeDropsTheAssemblyRevision()
    {
        Assert.Equal(new Version(0, 1, 3), UpdateScanner.Normalize(new Version(0, 1, 3, 0)));
        Assert.Equal(new Version(1, 2, 0), UpdateScanner.Normalize(new Version(1, 2)));
    }
}
