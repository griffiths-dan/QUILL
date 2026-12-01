using System.Text.RegularExpressions;

namespace Quill.Core.Services;

/// <summary>A deploy zip found in the shared Quill folder that is newer than the running app.</summary>
public sealed record UpdateCandidate(string ZipPath, Version Version, DateOnly BuildDate)
{
    public string Label => $"v{Version.ToString(3)} ({BuildDate:yyyy-MM-dd})";
}

/// <summary>
/// Finds newer Quill builds dropped into the shared folder. A build is a deploy zip named
/// exactly the way make-deploy-zip.ps1 names it, <c>Quill_vX.Y.Z_YYYY-MM-DD.zip</c>; the
/// version in that name is what is compared, so the zip never has to be opened (on a
/// OneDrive folder that would download it). The zip may sit in the Quill folder itself or in
/// any folder one level below it, so the lab's "app versions" folder can be called anything.
/// </summary>
public static class UpdateScanner
{
    private static readonly Regex ZipName = new(
        @"^Quill_v(?<major>\d+)\.(?<minor>\d+)\.(?<build>\d+)_(?<date>\d{4}-\d{2}-\d{2})\.zip$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static bool TryParse(string fileName, out Version version, out DateOnly buildDate)
    {
        version = new Version(0, 0, 0);
        buildDate = default;
        var m = ZipName.Match(fileName);
        if (!m.Success) return false;
        if (!DateOnly.TryParseExact(m.Groups["date"].Value, "yyyy-MM-dd", out buildDate)) return false;
        version = new Version(int.Parse(m.Groups["major"].Value), int.Parse(m.Groups["minor"].Value), int.Parse(m.Groups["build"].Value));
        return true;
    }

    /// <summary>Every well-named deploy zip under <paramref name="root"/> (itself and one level down), newest first.</summary>
    public static IReadOnlyList<UpdateCandidate> ListBuilds(string root)
    {
        var found = new List<UpdateCandidate>();
        if (string.IsNullOrWhiteSpace(root)) return found;
        try
        {
            if (!Directory.Exists(root)) return found;
            var dirs = new List<string> { root };
            dirs.AddRange(Directory.EnumerateDirectories(root));
            foreach (var dir in dirs)
            {
                IEnumerable<string> files;
                try { files = Directory.EnumerateFiles(dir, "Quill_v*.zip"); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }
                foreach (var file in files)
                    if (TryParse(Path.GetFileName(file), out var v, out var d))
                        found.Add(new UpdateCandidate(file, v, d));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The synced folder is offline or unreadable: nothing to offer this launch.
        }
        return found.OrderByDescending(c => c.Version).ThenByDescending(c => c.BuildDate).ToList();
    }

    /// <summary>The newest build strictly newer than <paramref name="current"/>, or null.</summary>
    public static UpdateCandidate? FindNewer(string root, Version current)
    {
        var newest = ListBuilds(root).FirstOrDefault();
        return newest is not null && newest.Version > Normalize(current) ? newest : null;
    }

    /// <summary>Assembly versions carry a fourth part (0.1.3.0); zip names carry three.</summary>
    public static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));
}
