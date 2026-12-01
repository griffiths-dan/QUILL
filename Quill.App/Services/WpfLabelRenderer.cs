using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Quill.Core.Models;
using Quill.Core.Services;

namespace Quill.App.Services;

/// <summary>
/// Shared text/layout math for labels, used by the renderer, the designer canvas,
/// and overlap checks — one source of truth so the canvas is exactly what prints.
/// Positions are physical: X/Y are a box's top-left corner in POINTS inside the
/// fixed 4 pt border. The designer grid is an editing aid only (0–10 pt, 0 = off)
/// and never moves placed fields. A field's box is WidthChars × the width of the
/// digit zero ("ch" convention) wide and one font line tall.
/// </summary>
public static class LabelMetrics
{
    public const double MmPerInch = 25.4;
    public const double BorderPt = 4; // margin around the label's usable area, in points

    public static double PxPerMm(int dpi) => dpi / MmPerInch;
    public static double PtPx(int dpi) => dpi / 72.0;
    public static double FontPx(double fontSizePt, int dpi) => Math.Max(1, fontSizePt * dpi / 72.0);
    public static double PadPx(int dpi) => BorderPt * dpi / 72.0;

    private static readonly Dictionary<string, IReadOnlyList<string>> StyleCache = new();

    /// <summary>Face names available for a family (e.g. Regular, Bold, Italic, Semibold).</summary>
    public static IReadOnlyList<string> StylesFor(string family)
    {
        family = string.IsNullOrWhiteSpace(family) ? "Segoe UI" : family;
        if (StyleCache.TryGetValue(family, out var cached)) return cached;
        List<string> names;
        try
        {
            names = new FontFamily(family).FamilyTypefaces
                .Select(ft => ft.AdjustedFaceNames.Values.FirstOrDefault() ?? "Regular")
                .Distinct()
                .ToList();
        }
        catch
        {
            names = new List<string>();
        }
        if (names.Count == 0) names.Add("Regular");
        StyleCache[family] = names;
        return names;
    }

    /// <summary>Typeface for a family + face name; unknown names fall back to the regular face.</summary>
    public static Typeface MakeTypeface(string family, string styleName = "Regular")
    {
        family = string.IsNullOrWhiteSpace(family) ? "Segoe UI" : family;
        return TypefaceCache.GetOrAdd((family, styleName), key => ResolveTypeface(key.Item1, key.Item2));
    }

    // Box geometry is asked for constantly — every field on every designer mouse move,
    // hover and repaint — and each answer used to cost a font-family enumeration plus
    // two text measurements. Fonts don't change while the app runs, so both are memoized.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string, string), Typeface> TypefaceCache = new();
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(Typeface, double, int), (double CharPx, double LinePx)> BoxMetricsCache = new();

    private static (double CharPx, double LinePx) BoxMetrics(Typeface typeface, double fontSizePt, int dpi) =>
        BoxMetricsCache.GetOrAdd((typeface, fontSizePt, dpi), key =>
        {
            double px = FontPx(key.Item2, key.Item3);
            return (Format("0", key.Item1, px).Width, Format("Ag0", key.Item1, px).Height);
        });

    private static Typeface ResolveTypeface(string family, string styleName)
    {
        var ff = new FontFamily(family);
        try
        {
            foreach (var ft in ff.FamilyTypefaces)
            {
                if ((ft.AdjustedFaceNames.Values.FirstOrDefault() ?? "") == styleName)
                    return new Typeface(ff, ft.Style, ft.Weight, ft.Stretch);
            }
        }
        catch
        {
            // fall through to the regular face
        }
        return new Typeface(ff, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    }

    public static FormattedText Format(string text, Typeface typeface, double sizePx) => new(
        text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
        typeface, sizePx, Brushes.Black, pixelsPerDip: 1.0);

    /// <summary>Width of one "character" = the digit zero at the template font.</summary>
    public static double CharPx(Typeface typeface, double fontSizePt, int dpi) =>
        BoxMetrics(typeface, fontSizePt, dpi).CharPx;

    /// <summary>Height of a text box = one line of the font.</summary>
    public static double LineHeightPx(Typeface typeface, double fontSizePt, int dpi) =>
        BoxMetrics(typeface, fontSizePt, dpi).LinePx;

    /// <summary>A field's box in label pixel space (position given in points).</summary>
    public static Rect BoxRect(double xPt, double yPt, int widthChars,
                               Typeface typeface, double fontSizePt, int dpi)
    {
        double pad = PadPx(dpi);
        double pt = PtPx(dpi);
        return new Rect(
            pad + xPt * pt,
            pad + yPt * pt,
            Math.Max(1, widthChars) * CharPx(typeface, fontSizePt, dpi),
            LineHeightPx(typeface, fontSizePt, dpi));
    }

    /// <summary>X where the text starts inside its box, per the box's justification.</summary>
    public static double TextX(RowAlignment justify, double textWidth, Rect box) => justify switch
    {
        RowAlignment.Center => box.X + (box.Width - textWidth) / 2,
        RowAlignment.Right => box.Right - textWidth,
        _ => box.X,
    };
}

/// <summary>
/// Renders labels with WPF text services. Used for the preview grid, the designer
/// canvas math, and the (currently mocked) print path, so what you see is what
/// prints. Text ALWAYS renders at its exact font size (decision 2026-09-03: no
/// shrinking, no clipping at box edges). The box is a placement/justification
/// frame only — a value wider than its box extends past it at full size, flagged
/// as advisory. Ink is clipped solely at the physical label boundary.
/// </summary>
public sealed class WpfLabelRenderer : ILabelRenderer
{
    public RenderResult Render(ResolvedLabel label, double widthMm, double heightMm, int dpi)
    {
        int pxW = Math.Max(8, (int)Math.Round(widthMm * LabelMetrics.PxPerMm(dpi)));
        int pxH = Math.Max(8, (int)Math.Round(heightMm * LabelMetrics.PxPerMm(dpi)));
        var labelRect = new Rect(0, 0, pxW, pxH);
        bool flagged = false;

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, labelRect);
            dc.PushClip(new RectangleGeometry(labelRect)); // the physical label edge
            foreach (var field in label.Fields)
            {
                if (field.Text.Length == 0) continue;
                var typeface = LabelMetrics.MakeTypeface(field.FontFamily, field.FontStyleName);
                double fontPx = LabelMetrics.FontPx(field.FontSize, dpi);
                var box = LabelMetrics.BoxRect(field.X, field.Y, field.WidthChars, typeface, field.FontSize, dpi);
                var ft = LabelMetrics.Format(field.Text, typeface, fontPx);

                double x = LabelMetrics.TextX(field.Justify, ft.Width, box);
                if (ft.Width > box.Width + 0.1) flagged = true;                 // wider than its frame
                if (x < -0.5 || x + ft.Width > pxW + 0.5) flagged = true;      // reaches past the label, left or right
                // ... or top or bottom: after the label height is made smaller in Settings a saved
                // template's last line was cut at the edge with no flag (review 2026-11-30, C14).
                if (box.Y < -0.5 || box.Bottom > pxH + 0.5) flagged = true;

                dc.DrawText(ft, new Point(x, box.Y));
            }
            dc.Pop();
        }

        var bitmap = new RenderTargetBitmap(pxW, pxH, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var ms = new MemoryStream();
        encoder.Save(ms);
        return new RenderResult(ms.ToArray(), flagged);
    }
}
