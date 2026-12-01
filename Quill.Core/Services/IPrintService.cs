using Quill.Core.Models;

namespace Quill.Core.Services;

public sealed record SlidePrintResult(bool Success, string Detail);

public interface IPrintService
{
    /// <summary>Begins a new print batch (one Send click). Returns a human-readable batch description.</summary>
    string StartBatch();

    /// <summary>Prints one slide. Called once per slide, in order.</summary>
    Task<SlidePrintResult> PrintSlideAsync(ResolvedLabel label, int slideIndex);
}
