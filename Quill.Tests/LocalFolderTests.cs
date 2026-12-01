using Quill.Core.Models;
using Quill.Core.Services;
using Xunit;

namespace Quill.Tests;

/// <summary>
/// 2026-11-15 (the user): Quill's data sits beside Quill.exe on the local drive, the same
/// for every Windows login. No folder is picked and none is remembered per account. A
/// settings file that cannot be read is never overwritten.
/// </summary>
public class LocalFolderTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "quill-local-" + Guid.NewGuid().ToString("N"));

    public LocalFolderTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    private string SettingsFile => Path.Combine(_dir, "Quill Settings", "settings.json");

    [Fact]
    public void DataFolderIsTheAppFolder()
    {
        var provider = new LocalFolderStorageProvider(rootOverride: null, appFolder: _dir);
        Assert.Equal(_dir, provider.Root);
        Assert.Equal(_dir, provider.LoadSettings().StorageRoot);
    }

    [Fact]
    public void OverrideStillWinsForHarnessAndTests()
    {
        var other = Path.Combine(_dir, "scratch");
        var provider = new LocalFolderStorageProvider(rootOverride: other, appFolder: _dir);
        Assert.Equal(other, provider.Root);
    }

    [Fact]
    public void EnsureFoldersMakesTheTwoSubfolders()
    {
        var provider = new LocalFolderStorageProvider(rootOverride: null, appFolder: _dir);
        Assert.Equal(2, LocalFolderStorageProvider.MissingSubfolders(_dir).Count);
        provider.EnsureFolders();
        Assert.Empty(LocalFolderStorageProvider.MissingSubfolders(_dir));
    }

    [Fact]
    public void SavingNeverMovesTheDataFolder()
    {
        var provider = new LocalFolderStorageProvider(rootOverride: null, appFolder: _dir);
        var s = provider.LoadSettings();
        s.StorageRoot = Path.Combine(_dir, "elsewhere");   // a stale value from an old file or caller
        s.PrinterName = "PMR_SlideMate";
        provider.SaveSettings(s);

        Assert.Equal(_dir, provider.Root);
        Assert.True(File.Exists(SettingsFile));
        Assert.False(Directory.Exists(Path.Combine(_dir, "elsewhere")));
        Assert.Equal("PMR_SlideMate", new LocalFolderStorageProvider(null, _dir).LoadSettings().PrinterName);
    }

    [Fact]
    public void UnreadableSettingsFileIsReportedAndNeverOverwritten()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsFile)!);
        const string damaged = "{ \"PrinterName\": \"PMR_SlideMate\", this is not json";
        File.WriteAllText(SettingsFile, damaged);

        var provider = new LocalFolderStorageProvider(null, _dir);
        var loaded = provider.LoadSettings();
        Assert.True(provider.SettingsUnreadable);
        Assert.Equal("", loaded.PrinterName);               // defaults are in force

        loaded.QueuePreviewPerRow = 5;                      // what a tile-size click would save
        Assert.ThrowsAny<IOException>(() => provider.SaveSettings(loaded));
        Assert.Equal(damaged, File.ReadAllText(SettingsFile));
    }

    [Fact]
    public void ReadableSettingsFileIsNotFlagged()
    {
        var provider = new LocalFolderStorageProvider(null, _dir);
        provider.SaveSettings(new AppSettings { PrinterName = "PMR_SlideMate" });
        var again = new LocalFolderStorageProvider(null, _dir);
        Assert.Equal("PMR_SlideMate", again.LoadSettings().PrinterName);
        Assert.False(again.SettingsUnreadable);
    }
}
