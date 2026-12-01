using System.Security.AccessControl;
using System.Security.Principal;
using Quill.Core.Models;
using Quill.Core.Services;
using Xunit;

namespace Quill.Tests;

/// <summary>
/// Review 2026-11-30, decided 2026-12-01: two logins must not overwrite each other's settings,
/// a folder this login cannot write to is found at launch, and a damaged template file is
/// reported by name instead of vanishing.
/// </summary>
public class StorageSafetyTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "quill-safety-" + Guid.NewGuid().ToString("N"));

    public StorageSafetyTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    private LocalFolderStorageProvider Provider() => new(rootOverride: _dir);
    private string TemplatesDir => Path.Combine(_dir, LocalFolderStorageProvider.TemplatesFolderName);

    [Fact]
    public void SavingOneValueKeepsWhatAnotherQuillSavedMeanwhile()
    {
        // Login A opens Quill; login B opens Quill and picks the printer; A then clicks a tile-size arrow.
        var a = Provider();
        var inForceA = a.LoadSettings();

        var b = Provider();
        var fromB = b.LoadSettings();
        fromB.PrinterName = "PMR_SlideMate";
        b.SaveSettings(fromB);

        var changedA = inForceA.Clone();
        changedA.QueuePreviewPerRow = 5;
        var merged = a.SaveSettingsChanges(inForceA, changedA);

        var onDisk = Provider().LoadSettings();
        Assert.Equal("PMR_SlideMate", onDisk.PrinterName);   // B's choice survived
        Assert.Equal(5, onDisk.QueuePreviewPerRow);          // A's change landed
        Assert.Equal("PMR_SlideMate", merged.PrinterName);   // and A now sees B's printer
    }

    [Fact]
    public void SavingOneValueWinsOverAnOlderValueOfTheSameSetting()
    {
        var a = Provider();
        var inForceA = a.LoadSettings();
        var b = Provider();
        var fromB = b.LoadSettings();
        fromB.Dpi = 600;
        b.SaveSettings(fromB);

        var changedA = inForceA.Clone();
        changedA.Dpi = 400;
        a.SaveSettingsChanges(inForceA, changedA);

        Assert.Equal(400, Provider().LoadSettings().Dpi);    // the value changed last wins
    }

    [Fact]
    public void SavingChangesStillRefusesAnUnreadableFile()
    {
        var a = Provider();
        var inForce = a.LoadSettings();
        Directory.CreateDirectory(Path.Combine(_dir, LocalFolderStorageProvider.SettingsFolderName));
        var file = Path.Combine(_dir, LocalFolderStorageProvider.SettingsFolderName, "settings.json");
        File.WriteAllText(file, "{ damaged");

        var changed = inForce.Clone();
        changed.Dpi = 400;
        Assert.ThrowsAny<IOException>(() => a.SaveSettingsChanges(inForce, changed));
        Assert.Equal("{ damaged", File.ReadAllText(file));
    }

    [Fact]
    public void WritableFoldersReportNoProblem()
    {
        var provider = Provider();
        provider.EnsureFolders();
        Assert.Null(provider.WriteProblem());
        Assert.Empty(Directory.GetFiles(TemplatesDir));      // the probe leaves nothing behind
    }

    [Fact]
    public void FolderThisLoginCannotWriteToIsReported()
    {
        var provider = Provider();
        provider.EnsureFolders();

        // Deny this account the right to create files in Shared Templates, as a locked-down PC would.
        var info = new DirectoryInfo(TemplatesDir);
        var me = WindowsIdentity.GetCurrent().User!;
        var deny = new FileSystemAccessRule(me, FileSystemRights.CreateFiles | FileSystemRights.WriteData, AccessControlType.Deny);
        var acl = info.GetAccessControl();
        acl.AddAccessRule(deny);
        info.SetAccessControl(acl);
        try
        {
            Assert.NotNull(provider.WriteProblem());
        }
        finally
        {
            acl.RemoveAccessRule(deny);
            info.SetAccessControl(acl);
        }
    }

    [Fact]
    public void DamagedTemplateFileIsListedByFileNameWithTheReason()
    {
        var provider = Provider();
        provider.SaveTemplate(new LabelTemplate { Name = "Good" });
        File.WriteAllText(Path.Combine(TemplatesDir, "Broken one.json"), "{ not json !");

        var loaded = provider.LoadTemplates();

        Assert.Equal("Good", Assert.Single(loaded.Templates).Name);
        var damaged = Assert.Single(loaded.Damaged);
        Assert.Equal("Broken one", damaged.Name);
        Assert.True(damaged.IsDamaged);
        Assert.Contains("Broken one.json", damaged.LoadError);
    }

    [Fact]
    public void LoadErrorIsNeverWrittenIntoATemplateFile()
    {
        var provider = Provider();
        provider.SaveTemplate(new LabelTemplate { Name = "Good", LoadError = "should not be saved" });
        var text = File.ReadAllText(Path.Combine(TemplatesDir, "Good.json"));
        Assert.DoesNotContain("LoadError", text);
        Assert.DoesNotContain("IsDamaged", text);
    }
}
