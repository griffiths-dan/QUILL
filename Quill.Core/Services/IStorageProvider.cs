using Quill.Core.Models;

namespace Quill.Core.Services;

public sealed record TemplateLoadResult(IReadOnlyList<LabelTemplate> Templates, IReadOnlyList<string> Warnings)
{
    /// <summary>
    /// One entry per template file that could not be read: named after the file, no fields,
    /// <see cref="LabelTemplate.LoadError"/> saying why. Kept apart from <see cref="Templates"/>
    /// so nothing prints or edits one by accident; the app lists them in red.
    /// </summary>
    public IReadOnlyList<LabelTemplate> Damaged { get; init; } = Array.Empty<LabelTemplate>();
}

public interface IStorageProvider
{
    /// <summary>The folder Quill.exe runs from; settings and templates sit in its two subfolders.</summary>
    string Root { get; }

    AppSettings LoadSettings();
    void SaveSettings(AppSettings settings);

    TemplateLoadResult LoadTemplates();
    void SaveTemplate(LabelTemplate template);
    void DeleteTemplate(string name);
}
