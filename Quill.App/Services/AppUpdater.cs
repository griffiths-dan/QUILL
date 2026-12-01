using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using Quill.Core.Services;

namespace Quill.App.Services;

public sealed record UpdateCheckResult(bool FolderReachable, UpdateCandidate? NewestInFolder, UpdateCandidate? Newer);

/// <summary>
/// Self-update from the shared Quill folder. The lab drops a deploy zip into it; at launch
/// (and from Settings) the app looks for one newer than itself and, on "Update now", copies
/// the zip locally (which makes OneDrive download it), pulls Quill.exe out of it, checks the
/// version baked into that exe, swaps it in beside the running copy and restarts.
/// Windows lets a running exe be renamed but not overwritten, so the live file becomes
/// Quill.previous.exe (kept as the rollback) and the new one takes its name — the same
/// trick publish.ps1 uses. Nothing is deleted until the new exe is verified.
/// </summary>
public sealed class AppUpdater
{
    private readonly AppState _state;

    /// <param name="current">Test hook: the version to pretend to be (the harness is not Quill.exe).</param>
    public AppUpdater(AppState state, Version? current = null)
    {
        _state = state;
        Current = UpdateScanner.Normalize(current ?? Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(0, 0, 0));
    }

    /// <summary>The running build's version, three parts.</summary>
    public Version Current { get; }

    /// <summary>Result of the last check; null until one has run.</summary>
    public UpdateCheckResult? LastResult { get; private set; }

    /// <summary>Raised on the UI thread after every check.</summary>
    public event Action<UpdateCheckResult>? Checked;

    public async Task<UpdateCheckResult> CheckAsync()
    {
        var root = _state.Settings.StorageRoot;
        var result = await Task.Run(() =>
        {
            bool reachable = !string.IsNullOrWhiteSpace(root) && Directory.Exists(root);
            var builds = reachable ? UpdateScanner.ListBuilds(root) : Array.Empty<UpdateCandidate>();
            var newest = builds.FirstOrDefault();
            var newer = newest is not null && newest.Version > Current ? newest : null;
            return new UpdateCheckResult(reachable, newest, newer);
        });
        LastResult = result;
        Checked?.Invoke(result);
        return result;
    }

    /// <summary>
    /// Installs <paramref name="candidate"/> over the running exe and starts the new copy.
    /// Returns null on success (the caller then shuts this instance down) or a message
    /// saying what failed and why; on failure the running exe is left in place.
    /// <paramref name="exePath"/> and <paramref name="launch"/> are harness hooks: the
    /// updatetest swaps a scratch copy instead of the process that is running it.
    /// </summary>
    public async Task<string?> ApplyAsync(UpdateCandidate candidate, IProgress<string> progress,
                                          string? exePath = null, bool launch = true)
    {
        var exe = exePath ?? Environment.ProcessPath;
        if (string.IsNullOrEmpty(exe) || !File.Exists(exe))
            return "Quill cannot tell where its own exe is, so it cannot replace it.";
        var dir = Path.GetDirectoryName(exe)!;
        var staged = Path.Combine(Path.GetTempPath(), "Quill", Path.GetFileName(candidate.ZipPath));
        var newExe = Path.Combine(dir, "Quill.new.exe");

        try
        {
            await Task.Run(() =>
            {
                progress.Report($"Fetching {Path.GetFileName(candidate.ZipPath)}…");
                CopyWithProgress(candidate.ZipPath, staged, candidate.Label, progress);

                progress.Report($"Unpacking Quill {candidate.Label}…");
                if (File.Exists(newExe)) File.Delete(newExe);
                ExtractExe(staged, newExe);

                var baked = UpdateScanner.Normalize(ParseFileVersion(newExe));
                if (baked != candidate.Version)
                    throw new InvalidOperationException(
                        $"The zip is named v{candidate.Version} but the Quill.exe inside reports v{baked}. Not installed.");

                progress.Report("Installing…");
                Swap(exe, newExe, dir);
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException)
        {
            TryDelete(newExe);
            return ex.Message;
        }
        finally
        {
            TryDelete(staged);
        }

        if (!launch) return null;
        try
        {
            Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = dir });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return $"Quill {candidate.Label} is installed, but it could not be started: {ex.Message}. Start it by hand.";
        }
        return null;
    }

    /// <summary>
    /// A plain stream copy, chunked so a cloud-only OneDrive file shows download progress
    /// instead of a frozen window while the 160 MB zip hydrates.
    /// </summary>
    private static void CopyWithProgress(string source, string target, string label, IProgress<string> progress)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);
        using var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20);
        var buffer = new byte[1 << 20];
        long total = input.Length, done = 0, lastReported = -1;
        int read;
        while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
        {
            output.Write(buffer, 0, read);
            done += read;
            var mb = done >> 20;
            if (mb != lastReported && (mb % 8 == 0 || done == total))
            {
                lastReported = mb;
                progress.Report($"Fetching Quill {label}… {mb} / {total >> 20} MB");
            }
        }
    }

    private static void ExtractExe(string zipPath, string target)
    {
        using var zip = ZipFile.OpenRead(zipPath);
        var entry = zip.Entries.FirstOrDefault(e =>
            string.Equals(Path.GetFileName(e.FullName), "Quill.exe", StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException("The zip does not contain Quill.exe.");
        entry.ExtractToFile(target, overwrite: true);
        // A real single-file build is ~160 MB; the floor only rejects an empty or truncated
        // entry (the harness feeds it the ~150 KB apphost stub, which has real version info).
        if (new FileInfo(target).Length < 100_000)
            throw new InvalidDataException("The Quill.exe inside the zip is too small to be a real build.");
    }

    private static Version ParseFileVersion(string exe)
    {
        var info = FileVersionInfo.GetVersionInfo(exe);
        return new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart, info.FilePrivatePart);
    }

    /// <summary>Rename the live exe aside, move the new one into its name; undo on failure.</summary>
    private static void Swap(string exe, string newExe, string dir)
    {
        var previous = Path.Combine(dir, "Quill.previous.exe");
        if (File.Exists(previous))
        {
            try { File.Delete(previous); }
            catch (IOException) { previous = Path.Combine(dir, $"Quill.previous-{DateTime.Now:yyyyMMdd-HHmmss}.exe"); }
        }
        File.Move(exe, previous);
        try
        {
            File.Move(newExe, exe);
        }
        catch
        {
            File.Move(previous, exe);
            throw;
        }
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
