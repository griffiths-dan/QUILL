namespace Quill.Core.Models;

/// <summary>One text box of a label with its value substituted, ready to render.</summary>
public sealed record ResolvedField(
    string Text, RowAlignment Justify, double X, double Y, int WidthChars,
    string FontFamily, double FontSize, string FontStyleName);

/// <summary>The exact content of one slide label, ready to render.</summary>
public sealed class ResolvedLabel
{
    public required IReadOnlyList<ResolvedField> Fields { get; init; }
    public required SlideCounter Counter { get; init; }

    /// <summary>
    /// Single-line summary in reading order (top to bottom, left to right),
    /// used in history and mock-print filenames.
    /// </summary>
    public string FullText => string.Join(" | ", Fields
        .OrderBy(f => f.Y).ThenBy(f => f.X)
        .Select(f => f.Text).Where(t => t.Length > 0));
}
