using Quill.Core.Models;
using Quill.Core.Services;
using Xunit;

namespace Quill.Tests;

/// <summary>
/// Review 2026-11-30: a template's name and its file are not the same thing. Windows file
/// names ignore letter case and cannot hold some characters, so two different names can be
/// one file, and a file copied by hand carries the old name inside it.
/// </summary>
public class TemplateFileTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "quill-tplfile-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    private LocalFolderStorageProvider Provider() => new(rootOverride: _dir);
    private string TemplatesDir => Path.Combine(_dir, LocalFolderStorageProvider.TemplatesFolderName);

    private static LabelTemplate Template(string name, int fields)
    {
        var t = new LabelTemplate { Name = name };
        for (int i = 0; i < fields; i++)
            t.Fields.Add(new TemplateField { Kind = RowItemKind.Field, Field = FieldRef.AnimalId, X = 0, Y = i * 12, WidthChars = 4, DefaultText = "A" });
        return t;
    }

    [Fact]
    public void NamesThatDifferOnlyByCaseAreTheSameFile()
    {
        Assert.True(LocalFolderStorageProvider.SameFile("brain", "Brain"));
        Assert.True(LocalFolderStorageProvider.SameFile("Brain", "Brain"));
    }

    [Fact]
    public void NamesThatDifferOnlyByForbiddenCharactersAreTheSameFile()
    {
        Assert.True(LocalFolderStorageProvider.SameFile("A/B", "A_B"));
        Assert.True(LocalFolderStorageProvider.SameFile("a:b", "A_B"));
    }

    [Fact]
    public void DifferentNamesAreDifferentFiles()
    {
        Assert.False(LocalFolderStorageProvider.SameFile("Brain", "Brain v2"));
        Assert.False(LocalFolderStorageProvider.SameFile("Brain", ""));
    }

    [Fact]
    public void FileCopiedByHandLoadsUnderItsFileName()
    {
        var provider = Provider();
        provider.SaveTemplate(Template("Brain", fields: 1));
        File.Copy(Path.Combine(TemplatesDir, "Brain.json"), Path.Combine(TemplatesDir, "Brain - Copy.json"));

        var names = provider.LoadTemplates().Templates.Select(t => t.Name).ToList();

        Assert.Equal(new[] { "Brain", "Brain - Copy" }, names);
    }

    [Fact]
    public void SavingTheCopyLeavesTheOriginalAlone()
    {
        var provider = Provider();
        provider.SaveTemplate(Template("Brain", fields: 1));
        File.Copy(Path.Combine(TemplatesDir, "Brain.json"), Path.Combine(TemplatesDir, "Brain - Copy.json"));

        var copy = provider.LoadTemplates().Templates.First(t => t.Name != "Brain");
        copy.Fields.Add(new TemplateField { Kind = RowItemKind.Field, Field = FieldRef.Initials, X = 0, Y = 24, WidthChars = 3, DefaultText = "INT" });
        provider.SaveTemplate(copy);

        var after = provider.LoadTemplates().Templates;
        Assert.Single(after.First(t => t.Name == "Brain").Fields);
        Assert.Equal(2, after.First(t => t.Name == "Brain - Copy").Fields.Count);
    }

    [Fact]
    public void NameWithForbiddenCharacterKeepsItsName()
    {
        var provider = Provider();
        provider.SaveTemplate(Template("A/B", fields: 1));

        Assert.Equal("A/B", provider.LoadTemplates().Templates.Single().Name);
    }

    [Fact]
    public void NameThatDiffersFromItsFileOnlyByCaseKeepsItsName()
    {
        var provider = Provider();
        provider.SaveTemplate(Template("Brain", fields: 1));
        File.Move(Path.Combine(TemplatesDir, "Brain.json"), Path.Combine(TemplatesDir, "brain.json"));

        Assert.Equal("Brain", provider.LoadTemplates().Templates.Single().Name);
    }
}
