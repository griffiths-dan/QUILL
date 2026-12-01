using Quill.Core.Models;
using Quill.Core.Services;
using Xunit;

namespace Quill.Tests;

public class StorageTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "quill-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    private LocalFolderStorageProvider Provider() => new(rootOverride: _dir);

    private static LabelTemplate SampleTemplate() => new()
    {
        Name = "Cortex 8-set",
        Fields =
        {
            new TemplateField { Kind = RowItemKind.Field, Field = FieldRef.AnimalId, Justify = RowAlignment.Center, X = 2, Y = 0, WidthChars = 10,
                                FontFamily = "Consolas", FontSize = 9.5, FontStyleName = "Bold" },
            new TemplateField { Kind = RowItemKind.Literal, Literal = "№", CustomName = "Series", DefaultText = "№", Justify = RowAlignment.Left, X = 0, Y = 3, WidthChars = 2 },
            new TemplateField { Kind = RowItemKind.Field, Field = FieldRef.Date, DateFormat = "ddMMMyy", Justify = RowAlignment.Right, X = 5.5, Y = 6.5, WidthChars = 8 },
        },
    };

    [Fact]
    public void TemplateJsonRoundTrip()
    {
        var provider = Provider();
        var original = SampleTemplate();
        provider.SaveTemplate(original);

        var loaded = provider.LoadTemplates();
        Assert.Empty(loaded.Warnings);
        var t = Assert.Single(loaded.Templates);

        Assert.Equal(original.Name, t.Name);
        Assert.Equal(3, t.Fields.Count);
        Assert.Equal(RowAlignment.Center, t.Fields[0].Justify);
        Assert.Equal(2, t.Fields[0].X);
        Assert.Equal(0, t.Fields[0].Y);
        Assert.Equal(10, t.Fields[0].WidthChars);
        Assert.Equal("Consolas", t.Fields[0].FontFamily);
        Assert.Equal(9.5, t.Fields[0].FontSize);
        Assert.Equal("Bold", t.Fields[0].FontStyleName);
        Assert.Equal("№", t.Fields[1].Literal);
        Assert.Equal("Series", t.Fields[1].CustomName);
        Assert.Equal("№", t.Fields[1].DefaultText);
        Assert.Equal("ddMMMyy", t.Fields[2].DateFormat);
        Assert.Equal(5.5, t.Fields[2].X);
        Assert.Equal(6.5, t.Fields[2].Y);
    }

    [Fact]
    public void SaveOverwritesExistingTemplate()
    {
        var provider = Provider();
        var t = SampleTemplate();
        provider.SaveTemplate(t);
        t.Fields[0].FontSize = 11;
        provider.SaveTemplate(t);

        var loaded = provider.LoadTemplates();
        Assert.Equal(11, Assert.Single(loaded.Templates).Fields[0].FontSize);
    }

    [Fact]
    public void DeleteTemplateRemovesFile()
    {
        var provider = Provider();
        provider.SaveTemplate(SampleTemplate());
        provider.DeleteTemplate("Cortex 8-set");
        Assert.Empty(provider.LoadTemplates().Templates);
    }

    [Fact]
    public void InvalidTemplateFileIsSkippedWithWarning()
    {
        var provider = Provider();
        provider.SaveTemplate(SampleTemplate());
        File.WriteAllText(Path.Combine(_dir, LocalFolderStorageProvider.TemplatesFolderName, "broken.json"), "{ not json !");

        var loaded = provider.LoadTemplates();
        Assert.Single(loaded.Templates);
        Assert.Contains(loaded.Warnings, w => w.Contains("broken.json"));
    }

    [Fact]
    public void LayoutIsTheLabsFixedSubfolders()
    {
        var provider = Provider();
        provider.SaveSettings(new AppSettings { StorageRoot = _dir, PrinterName = "PMR_SlideMate" });
        provider.SaveTemplate(SampleTemplate());

        Assert.True(File.Exists(Path.Combine(_dir, "Quill Settings", "settings.json")));
        Assert.True(File.Exists(Path.Combine(_dir, "Shared Templates", "Cortex 8-set.json")));
        Assert.Equal(2, Directory.EnumerateFileSystemEntries(_dir).Count());
        Assert.Equal("PMR_SlideMate", provider.LoadSettings().PrinterName);
        Assert.Empty(LocalFolderStorageProvider.MissingSubfolders(_dir));
    }

    [Fact]
    public void MissingSubfoldersNamesWhatTheLabStillHasToCreate()
    {
        Assert.Equal(new[] { "Quill Settings", "Shared Templates" }, LocalFolderStorageProvider.MissingSubfolders(Path.Combine(_dir, "nope")));
        Assert.Equal(new[] { "Quill Settings", "Shared Templates" }, LocalFolderStorageProvider.MissingSubfolders(""));

        Directory.CreateDirectory(Path.Combine(_dir, "Shared Templates"));
        Assert.Equal(new[] { "Quill Settings" }, LocalFolderStorageProvider.MissingSubfolders(_dir));
    }

    [Fact]
    public void AtomicWrite_ReplacesContentAndLeavesNoTempFiles()
    {
        Directory.CreateDirectory(_dir);
        var target = Path.Combine(_dir, "file.json");
        LocalFolderStorageProvider.AtomicWrite(target, "first");
        LocalFolderStorageProvider.AtomicWrite(target, "second");

        Assert.Equal("second", File.ReadAllText(target));
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
    }

    [Fact]
    public void OldPlaceholderLabelSizeMigratesTo22mm()
    {
        var provider = Provider();
        var s = provider.LoadSettings();
        Assert.Equal(22, s.LabelWidthMm);
        Assert.Equal(22, s.LabelHeightMm);

        // A file from before versioning that still carries the placeholder pair migrates once.
        // Corrected 2026-12-01 (review C18, with the user's yes): the file used to be written to
        // <root>\settings.json, which the provider never reads, so the assertions below passed
        // on plain defaults. It goes where settings live.
        var settingsDir = Path.Combine(_dir, LocalFolderStorageProvider.SettingsFolderName);
        Directory.CreateDirectory(settingsDir);
        File.WriteAllText(Path.Combine(settingsDir, "settings.json"),
            "{ \"LabelWidthMm\": 24, \"LabelHeightMm\": 20, \"PrintOutput\": \"Mock\", \"PrinterName\": null }");
        var migrated = provider.LoadSettings();
        Assert.Equal(22, migrated.LabelWidthMm);
        Assert.Equal(22, migrated.LabelHeightMm);
        Assert.Equal(AppSettings.CurrentSettingsVersion, migrated.SettingsVersion);
        Assert.Equal("", migrated.PrinterName);

        // A versioned file keeps a deliberate 24 x 20.
        migrated.LabelWidthMm = 24;
        migrated.LabelHeightMm = 20;
        provider.SaveSettings(migrated);
        var kept = provider.LoadSettings();
        Assert.Equal(24, kept.LabelWidthMm);
        Assert.Equal(20, kept.LabelHeightMm);
    }

    [Fact]
    public void TemplateWithNullsLoadsNormalized()
    {
        var templates = Path.Combine(_dir, LocalFolderStorageProvider.TemplatesFolderName);
        Directory.CreateDirectory(templates);
        File.WriteAllText(Path.Combine(templates, "nulls.json"),
            "{ \"Name\": \"Nulls\", \"Fields\": [ null, { \"Kind\": \"Literal\", \"Literal\": null, \"DefaultText\": null, \"CustomName\": null, \"FontFamily\": null, \"FontStyleName\": null, \"DateFormat\": null, \"FontSize\": 0, \"WidthChars\": 0 } ] }");
        File.WriteAllText(Path.Combine(templates, "nofields.json"), "{ \"Name\": \"NoFields\", \"Fields\": null }");
        var loaded = Provider().LoadTemplates();
        Assert.Empty(loaded.Warnings);
        var nulls = Assert.Single(loaded.Templates, t => t.Name == "Nulls");
        var f = Assert.Single(nulls.Fields);
        Assert.Equal("", f.Literal);
        Assert.Equal("", f.DefaultText);
        Assert.Equal("Segoe UI", f.FontFamily);
        Assert.Equal("Regular", f.FontStyleName);
        Assert.Equal("MM/dd/yy", f.DateFormat);
        Assert.Equal(8, f.FontSize);
        Assert.Equal(1, f.WidthChars);
        var none = Assert.Single(loaded.Templates, t => t.Name == "NoFields");
        Assert.Empty(none.Fields);
    }

    [Fact]
    public void SettingsRoundTrip()
    {
        var provider = Provider();
        var s = provider.LoadSettings();
        s.QueuePreviewPerRow = 7;
        s.PrinterName = "Epredia SlideMate AS";
        s.DefaultTemplateName = "Cortex 8-set";
        s.Dpi = 305;
        provider.SaveSettings(s);

        var reloaded = Provider().LoadSettings();
        Assert.Equal(7, reloaded.QueuePreviewPerRow);
        Assert.Equal("Epredia SlideMate AS", reloaded.PrinterName);
        Assert.Equal("Cortex 8-set", reloaded.DefaultTemplateName);
        Assert.Equal(305, reloaded.Dpi);
    }

    [Fact]
    public void SanitizeFileName_ReplacesInvalidChars()
    {
        Assert.Equal("a_b_c", LocalFolderStorageProvider.SanitizeFileName("a/b:c"));
        Assert.Equal("_", LocalFolderStorageProvider.SanitizeFileName(""));
    }
}
