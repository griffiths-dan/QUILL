using System.Text.Json;
using System.Text.Json.Serialization;
using Quill.Core.Models;

namespace Quill.Core.Services;

/// <summary>
/// JSON storage in the folder Quill.exe runs from, on the computer's local drive (the user,
/// 2026-11-15: the synced Lab Apps folder was too slow, and a folder remembered per Windows
/// account made every new login start from nothing). Every login sees the same data:
///   &lt;root&gt;\Quill Settings\settings.json
///   &lt;root&gt;\Shared Templates\&lt;template name&gt;.json
///   &lt;root&gt;\mock-print\  (harness and tests only)
/// Nothing is picked and nothing is remembered elsewhere; <see cref="EnsureFolders"/> makes
/// the two subfolders when they are missing. All writes are atomic (temp file then rename).
/// A settings file that exists but cannot be read is never overwritten.
/// </summary>
public sealed class LocalFolderStorageProvider : IStorageProvider
{
    public const string SettingsFolderName = "Quill Settings";
    public const string TemplatesFolderName = "Shared Templates";
    public static readonly IReadOnlyList<string> RequiredSubfolders = new[] { SettingsFolderName, TemplatesFolderName };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _root;

    /// <param name="rootOverride">Harness and tests: a scratch folder (QUILL_STORAGE_ROOT in the app).</param>
    /// <param name="appFolder">The folder Quill.exe is in; defaults to the running process's folder.</param>
    public LocalFolderStorageProvider(string? rootOverride = null, string? appFolder = null)
    {
        _root = rootOverride
                ?? appFolder
                ?? Path.GetDirectoryName(Environment.ProcessPath)
                ?? AppContext.BaseDirectory;
    }

    public string Root => _root;

    /// <summary>
    /// True when settings.json exists but could not be read at the last load (damaged, or
    /// locked). Defaults are in force and <see cref="SaveSettings"/> refuses, so an automatic
    /// save cannot replace the lab's settings with defaults.
    /// </summary>
    public bool SettingsUnreadable { get; private set; }

    /// <summary>Makes the two data subfolders beside Quill.exe when they are not there yet.</summary>
    public void EnsureFolders()
    {
        Directory.CreateDirectory(SettingsDir);
        Directory.CreateDirectory(TemplatesDir);
    }

    private string SettingsDir => Path.Combine(_root, SettingsFolderName);
    private string TemplatesDir => Path.Combine(_root, TemplatesFolderName);
    private string SettingsFile => Path.Combine(SettingsDir, "settings.json");

    /// <summary>The required subfolders that are absent from <paramref name="root"/>, in display order.</summary>
    public static IReadOnlyList<string> MissingSubfolders(string root)
    {
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return RequiredSubfolders;
        return RequiredSubfolders.Where(name => !Directory.Exists(Path.Combine(root, name))).ToList();
    }

    public AppSettings LoadSettings()
    {
        SettingsUnreadable = false;
        try
        {
            if (File.Exists(SettingsFile))
            {
                var loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsFile), JsonOptions);
                if (loaded is not null)
                {
                    loaded.StorageRoot = _root; // the exe's folder, not the settings body, owns the root
                    loaded.PrinterName ??= "";
                    loaded.DefaultTemplateName ??= "";
                    // One-time migration (files without a version): the pre-calibration
                    // placeholder 24 x 20 clipped printed text and becomes 22 x 22. A
                    // versioned file keeps whatever was deliberately saved.
                    if (loaded.SettingsVersion < 2)
                    {
                        if (loaded.LabelWidthMm == 24 && loaded.LabelHeightMm == 20)
                        {
                            loaded.LabelWidthMm = 22;
                            loaded.LabelHeightMm = 22;
                        }
                        loaded.SettingsVersion = AppSettings.CurrentSettingsVersion;
                    }
                    return loaded;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // Defaults are in force, but the file is still there: flag it so no save replaces it.
            SettingsUnreadable = true;
        }
        return new AppSettings { StorageRoot = _root, SettingsVersion = AppSettings.CurrentSettingsVersion };
    }

    public void SaveSettings(AppSettings settings)
    {
        if (SettingsUnreadable)
            throw new IOException(
                $"“{SettingsFile}” could not be read when Quill started, so Quill is using default settings and will not overwrite the file. Fix or delete it, then restart Quill.");
        settings.StorageRoot = _root;
        settings.SettingsVersion = AppSettings.CurrentSettingsVersion;
        AtomicWrite(SettingsFile, JsonSerializer.Serialize(settings, JsonOptions));
    }

    /// <summary>
    /// Saves only what changed between <paramref name="before"/> (the settings this Quill has
    /// had in force) and <paramref name="after"/>, on top of what is in the file NOW, and
    /// returns the result. Every Windows login shares one settings.json, and two of them can
    /// have Quill open at once: writing the whole in-memory object put this login's old printer
    /// name back over the one the other login had just picked (review 2026-11-30, C6).
    /// </summary>
    public AppSettings SaveSettingsChanges(AppSettings before, AppSettings after)
    {
        var current = LoadSettings();          // flags an unreadable file, which SaveSettings then refuses
        foreach (var p in typeof(AppSettings).GetProperties())
        {
            if (!p.CanRead || !p.CanWrite) continue;
            if (p.Name is nameof(AppSettings.StorageRoot) or nameof(AppSettings.SettingsVersion)) continue;
            var was = p.GetValue(before);
            var now = p.GetValue(after);
            if (!Equals(was, now)) p.SetValue(current, now);
        }
        SaveSettings(current);
        return current;
    }

    /// <summary>
    /// Why this Windows login cannot save here, or null when it can: a small file is written
    /// and removed in each data folder. Making a folder that already exists succeeds without
    /// write rights, so <see cref="EnsureFolders"/> alone never notices (review 2026-11-30, M1).
    /// </summary>
    public string? WriteProblem()
    {
        foreach (var dir in new[] { SettingsDir, TemplatesDir })
        {
            var probe = Path.Combine(dir, $".quill-write-test-{Guid.NewGuid():N}.tmp");
            try
            {
                File.WriteAllText(probe, "");
                File.Delete(probe);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                try { if (File.Exists(probe)) File.Delete(probe); } catch { }
                return $"“{dir}”: {ex.Message}";
            }
        }
        return null;
    }

    public TemplateLoadResult LoadTemplates()
    {
        var templates = new List<LabelTemplate>();
        var warnings = new List<string>();
        var damaged = new List<LabelTemplate>();
        void Damaged(string file, string why)
        {
            var fileName = Path.GetFileName(file);
            damaged.Add(new LabelTemplate
            {
                Name = Path.GetFileNameWithoutExtension(file),
                LoadError = $"Quill could not read “{fileName}” in “{TemplatesFolderName}”: {why} Replace the file with a good copy, or delete it.",
            });
        }
        if (Directory.Exists(TemplatesDir))
        {
            foreach (var file in Directory.EnumerateFiles(TemplatesDir, "*.json").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    var t = JsonSerializer.Deserialize<LabelTemplate>(File.ReadAllText(file), JsonOptions);
                    if (t is null || string.IsNullOrWhiteSpace(t.Name))
                    {
                        warnings.Add($"Skipped invalid template file: {Path.GetFileName(file)}");
                        Damaged(file, "it holds no template.");
                    }
                    else
                    {
                        // A file copied or renamed by hand still carries the old name inside.
                        // The file is what gets saved over and deleted, so its name wins;
                        // otherwise two templates share a name and edits land in the wrong file.
                        var stem = Path.GetFileNameWithoutExtension(file);
                        if (!SameFile(t.Name, stem)) t.Name = stem;
                        templates.Add(Normalize(t));
                    }
                }
                catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
                {
                    warnings.Add($"Skipped unreadable template file: {Path.GetFileName(file)}");
                    Damaged(file, ex is JsonException ? "its contents are damaged." : ex.Message);
                }
            }
        }
        return new TemplateLoadResult(
            templates.OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ToList(), warnings)
        {
            Damaged = damaged,
        };
    }

    /// <summary>
    /// A hand-edited or foreign file can carry nulls where the app expects strings
    /// and lists; they would throw deep inside Layout or the designer, so every
    /// slot is filled with its default here and null field entries are dropped.
    /// </summary>
    private static LabelTemplate Normalize(LabelTemplate t)
    {
        t.Fields ??= new List<TemplateField>();
        t.Fields.RemoveAll(f => f is null);
        foreach (var f in t.Fields)
        {
            f.Literal ??= "";
            f.CustomName ??= "";
            f.DefaultText ??= "";
            f.DateFormat = string.IsNullOrWhiteSpace(f.DateFormat) ? "MM/dd/yy" : f.DateFormat;
            f.FontFamily = string.IsNullOrWhiteSpace(f.FontFamily) ? "Segoe UI" : f.FontFamily;
            f.FontStyleName = string.IsNullOrWhiteSpace(f.FontStyleName) ? "Regular" : f.FontStyleName;
            if (!double.IsFinite(f.X) || f.X < 0) f.X = 0;
            if (!double.IsFinite(f.Y) || f.Y < 0) f.Y = 0;
            if (!double.IsFinite(f.FontSize) || f.FontSize <= 0) f.FontSize = 8;
            if (f.WidthChars < 1) f.WidthChars = 1;
        }
        return t;
    }

    public void SaveTemplate(LabelTemplate template)
    {
        if (string.IsNullOrWhiteSpace(template.Name))
            throw new ArgumentException("Template name is required.");
        AtomicWrite(TemplateFile(template.Name), JsonSerializer.Serialize(template, JsonOptions));
    }

    public void DeleteTemplate(string name)
    {
        var file = TemplateFile(name);
        if (File.Exists(file)) File.Delete(file);
    }

    private string TemplateFile(string name) => Path.Combine(TemplatesDir, SanitizeFileName(name) + ".json");

    public static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
        return cleaned.Length == 0 ? "_" : cleaned;
    }

    /// <summary>
    /// True when two template names are stored in one file: Windows file names ignore letter
    /// case, and characters a file name cannot hold all become "_". "brain" and "Brain" are
    /// one file, and so are "A/B" and "A_B" (review 2026-11-30: a case-only rename used to
    /// delete the template it had just saved).
    /// </summary>
    public static bool SameFile(string a, string b) =>
        string.Equals(SanitizeFileName(a), SanitizeFileName(b), StringComparison.OrdinalIgnoreCase);

    /// <summary>Write to a temp file in the same directory, then rename over the target.</summary>
    public static void AtomicWrite(string path, string content)
    {
        var dir = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(dir);
        var tmp = Path.Combine(dir, $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");
        try
        {
            // Flushed through to the disk before the rename: a power cut then leaves the old
            // file or the new one, never an empty one (review 2026-11-30, C23).
            using (var stream = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                var bytes = new System.Text.UTF8Encoding(false).GetBytes(content);
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(flushToDisk: true);
            }
            File.Move(tmp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }
}
