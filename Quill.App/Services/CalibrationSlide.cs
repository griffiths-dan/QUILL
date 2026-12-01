using System.Globalization;
using System.IO;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Quill.Core.Models;

namespace Quill.App.Services;

/// <summary>
/// Renders and prints a measurable calibration pattern: a border at the exact
/// nominal label bounds, 5 mm tick marks (numbered every 10 mm), and a center
/// cross. Comparing a printed slide against a ruler reveals whether the label
/// size, scale, or offset needs adjusting.
/// </summary>
public static class CalibrationSlide
{
    public static BitmapSource Render(AppSettings s)
    {
        double ppm = s.Dpi / 25.4;                       // pixels per mm
        int pxW = Math.Max(8, (int)Math.Round(s.LabelWidthMm * ppm));
        int pxH = Math.Max(8, (int)Math.Round(s.LabelHeightMm * ppm));
        var black = Brushes.Black;
        var thin = new Pen(black, Math.Max(2, s.Dpi / 75.0)); // ~4px at 300dpi (doubled 2026-09-11: 2px printed too faint)
        thin.Freeze();

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, pxW, pxH));

            // Border exactly at the nominal bounds (stroke kept fully inside)
            double half = thin.Thickness / 2;
            dc.DrawRectangle(null, thin, new Rect(half, half, pxW - thin.Thickness, pxH - thin.Thickness));

            var typeface = new Typeface("Segoe UI");
            void Text(string t, double x, double y, double pt)
            {
                var ft = new FormattedText(t, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    typeface, pt * s.Dpi / 72.0, black, 1.0);
                dc.DrawText(ft, new Point(x, y));
            }

            // Ticks along the top (vertical) and left (horizontal), every 5 mm
            for (int mm = 5; mm < s.LabelWidthMm; mm += 5)
            {
                double x = mm * ppm;
                double len = (mm % 10 == 0 ? 3.0 : 1.8) * ppm;
                dc.DrawLine(thin, new Point(x, 0), new Point(x, len));
                if (mm % 10 == 0) Text(mm.ToString(), x - 2.0 * ppm, len + 0.3 * ppm, 4);
            }
            for (int mm = 5; mm < s.LabelHeightMm; mm += 5)
            {
                double y = mm * ppm;
                double len = (mm % 10 == 0 ? 3.0 : 1.8) * ppm;
                dc.DrawLine(thin, new Point(0, y), new Point(len, y));
                if (mm % 10 == 0) Text(mm.ToString(), len + 0.3 * ppm, y - 1.4 * ppm, 4);
            }

            // Center cross (3 mm arms)
            double cx = pxW / 2.0, cy = pxH / 2.0, arm = 3 * ppm;
            dc.DrawLine(thin, new Point(cx - arm, cy), new Point(cx + arm, cy));
            dc.DrawLine(thin, new Point(cx, cy - arm), new Point(cx, cy + arm));

            // Nominal geometry, for the record — kept clear of the 20 mm tick label
            Text($"{s.LabelWidthMm:0.#}x{s.LabelHeightMm:0.#}mm {s.Dpi}dpi",
                 5 * ppm, pxH - 7 * ppm, 5);
        }

        var bmp = new RenderTargetBitmap(pxW, pxH, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(visual);
        bmp.Freeze();
        return bmp;
    }

    /// <summary>Prints the pattern to the saved printer. Returns the destination.</summary>
    public static string Print(AppSettings s)
    {
        var bmp = Render(s);
        if (string.IsNullOrWhiteSpace(s.PrinterName))
            throw new InvalidOperationException("No printer selected — pick the SlideMate's Windows printer first.");

        const double DipPerInch = 96;
        var page = new FixedPage { Width = DipPerInch, Height = DipPerInch };
        var img = new Image
        {
            Source = bmp,
            Width = s.LabelWidthMm / 25.4 * DipPerInch,
            Height = s.LabelHeightMm / 25.4 * DipPerInch,
            Stretch = Stretch.Fill,
        };
        FixedPage.SetLeft(img, 0);
        FixedPage.SetTop(img, 0);
        page.Children.Add(img);
        page.Measure(new Size(DipPerInch, DipPerInch));
        page.Arrange(new Rect(0, 0, DipPerInch, DipPerInch));
        page.UpdateLayout();

        using var server = new LocalPrintServer();
        using var queue = server.GetPrintQueue(s.PrinterName);
        PrintQueue.CreateXpsDocumentWriter(queue).Write(page, WindowsPrintService.SlidePageTicket(queue));
        return $"printer “{s.PrinterName}”";
    }
}
