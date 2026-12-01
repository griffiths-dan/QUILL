using Quill.Core.Models;

namespace Quill.Core.Services;

/// <summary>PNG bytes of a rendered label. Overflowed means text had to be shrunk to fit.</summary>
public sealed record RenderResult(byte[] PngBytes, bool Overflowed);

/// <summary>
/// Renders a resolved label to a bitmap at physical size. The same implementation backs
/// both the on-screen preview and print output so what you see is what prints.
/// </summary>
public interface ILabelRenderer
{
    RenderResult Render(ResolvedLabel label, double widthMm, double heightMm, int dpi);
}
