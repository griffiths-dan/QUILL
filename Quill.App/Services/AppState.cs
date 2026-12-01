using System.Collections.ObjectModel;
using System.IO;
using Quill.Core.Models;
using Quill.Core.Services;

namespace Quill.App.Services;

/// <summary>
/// Shared application state: settings, the template list, and the storage provider behind them.
/// </summary>
public sealed class AppState
{
    // The data sits beside Quill.exe. QUILL_STORAGE_ROOT: dev/testing override so the
    // harness or a second instance can run against scratch data instead.
    public LocalFolderStorageProvider Storage { get; } =
        new(Environment.GetEnvironmentVariable("QUILL_STORAGE_ROOT"));
    public AppSettings Settings { get; private set; } = new();
    public ObservableCollection<LabelTemplate> Templates { get; } = new();

    public event Action? TemplatesReloaded;
    /// <summary>Raised just before the template list is cleared and rebuilt, so views can snapshot state.</summary>
    public event Action? TemplatesReloading;
    public event Action? SettingsChanged;
    /// <summary>Non-blocking problem report, surfaced as a toast.</summary>
    public event Action<string>? Warning;

    /// <summary>
    /// A storage problem found at launch, before anything listens to <see cref="Warning"/>:
    /// the short status-bar line and its reason. Null when the folder and settings are fine.
    /// </summary>
    public (string Short, string Detail)? StartupProblem { get; private set; }

    public void Initialize()
    {
        try
        {
            Storage.EnsureFolders();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StartupProblem = ("Error: Quill folder not writable",
                $"Quill could not make its data folders in “{Storage.Root}”: {ex.Message} Templates and settings cannot be saved until this Windows login may write there.");
        }
        // The folders can exist and still refuse this Windows login (a locked-down PC, or the
        // folder put somewhere protected): say so now, not at the first failed save.
        if (StartupProblem is null && Storage.WriteProblem() is { } why)
            StartupProblem = ("Error: Quill folder not writable",
                $"This Windows login cannot save in {why} Templates and settings cannot be saved until it may write there.");
        Settings = Storage.LoadSettings();
        if (Storage.SettingsUnreadable)
            StartupProblem = ("Error: settings file unreadable",
                $"settings.json in “{Path.Combine(Storage.Root, LocalFolderStorageProvider.SettingsFolderName)}” could not be read. Quill is using default settings and will not overwrite the file. Fix or delete it, then restart Quill.");
        ReloadTemplates();
    }

    public void ReloadTemplates()
    {
        var result = Storage.LoadTemplates();
        TemplatesReloading?.Invoke();
        Templates.Clear();
        // A template file that could not be read stays in the lists under its file name: red,
        // the reason as its tooltip, not selectable (the user, 2026-12-01). It used to be
        // skipped with a status-bar line nobody saw at launch, and looked deleted.
        foreach (var t in result.Templates.Concat(result.Damaged).OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase))
            Templates.Add(t);
        TemplatesReloaded?.Invoke();
    }

    /// <summary>The template Layout opens on: the one chosen in Settings, else the first that can be used.</summary>
    public LabelTemplate? DefaultTemplate =>
        Templates.FirstOrDefault(t => t.IsUsable && t.Name == Settings.DefaultTemplateName)
        ?? Templates.FirstOrDefault(t => t.IsUsable);

    /// <summary>
    /// Saves what differs between the settings in force and <paramref name="updated"/>, on top
    /// of what is in the file now, so another Windows login's Quill never has its choices
    /// overwritten by this one's older copy. False when the save failed (the reason is raised
    /// as a warning). After a save the settings in force are the merged ones.
    /// </summary>
    public bool SaveSettings(AppSettings updated)
    {
        try
        {
            Settings = Storage.SaveSettingsChanges(Settings, updated);
            SettingsChanged?.Invoke();
            return true;
        }
        catch (Exception ex)
        {
            Warning?.Invoke("Could not save settings: " + ex.Message);
            return false;
        }
    }

    public bool SaveTemplate(LabelTemplate template)
    {
        try
        {
            Storage.SaveTemplate(template);
            ReloadTemplates();
            return true;
        }
        catch (Exception ex)
        {
            Warning?.Invoke("Could not save template: " + ex.Message);
            return false;
        }
    }

    /// <summary>False when Windows refused the delete (file open elsewhere, no rights): the caller must not report it as done.</summary>
    public bool DeleteTemplate(string name)
    {
        try
        {
            Storage.DeleteTemplate(name);
            ReloadTemplates();
            return true;
        }
        catch (Exception ex)
        {
            Warning?.Invoke("Could not delete template: " + ex.Message);
            return false;
        }
    }

    public void RaiseWarning(string message) => Warning?.Invoke(message);
}
