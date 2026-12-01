using Quill.Core.Models;

namespace Quill.Core.Services;

/// <summary>
/// Mock print service for the UI/UX beta: writes one PNG per slide to
/// &lt;storageRoot&gt;/mock-print/&lt;timestamp&gt;/. Swapped for the real SlideMate AS
/// service when printer integration lands.
/// </summary>
public sealed class PngPrintService : IPrintService
{
    private readonly ILabelRenderer _renderer;
    private readonly Func<AppSettings> _settings;
    private string? _batchDir;

    public PngPrintService(ILabelRenderer renderer, Func<AppSettings> settings)
    {
        _renderer = renderer;
        _settings = settings;
    }

    public string StartBatch()
    {
        var dir = Path.Combine(_settings().StorageRoot, "mock-print", DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(dir);
        _batchDir = dir;
        return dir;
    }

    public Task<SlidePrintResult> PrintSlideAsync(ResolvedLabel label, int slideIndex)
    {
        try
        {
            if (_batchDir is null) StartBatch();
            var s = _settings();
            var render = _renderer.Render(label, s.LabelWidthMm, s.LabelHeightMm, s.Dpi);
            var name = $"{slideIndex:D3}_{LocalFolderStorageProvider.SanitizeFileName(label.Counter.ToString())}.png";
            File.WriteAllBytes(Path.Combine(_batchDir!, name), render.PngBytes);
            return Task.FromResult(new SlidePrintResult(true, name));
        }
        catch (Exception ex)
        {
            return Task.FromResult(new SlidePrintResult(false, ex.Message));
        }
    }
}
