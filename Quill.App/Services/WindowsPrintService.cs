using System.IO;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media.Imaging;
using Quill.Core.Models;
using Quill.Core.Services;

namespace Quill.App.Services;

/// <summary>
/// Real printing via the Pyramid Innovation Windows driver (SlideMate AS).
/// Per PI006-D074: the printer accepts Windows Bitmap label images through its
/// Windows print queue; slide printer pages are 1&quot; × 1&quot; with zero margins. Each
/// slide is one print job — the label bitmap is placed at its exact physical
/// size at the page's top-left.
/// </summary>
public sealed class WindowsPrintService : IPrintService
{
    /// <summary>
    /// The 1 in × 1 in slide page ticket. Shared with the calibration slide so a
    /// calibration is measured on exactly the page setup real labels print with.
    /// </summary>
    public static PrintTicket? SlidePageTicket(PrintQueue queue)
    {
        var ticket = queue.DefaultPrintTicket?.Clone();
        if (ticket is null) return null;
        try
        {
            ticket.PageMediaSize = new PageMediaSize(96, 96);
        }
        catch
        {
            // driver may refuse a custom media size; its default is the slide page
        }
        return ticket;
    }

    private readonly ILabelRenderer _renderer;
    private readonly Func<AppSettings> _settings;

    public WindowsPrintService(ILabelRenderer renderer, Func<AppSettings> settings)
    {
        _renderer = renderer;
        _settings = settings;
    }

    /// <summary>The status-bar line for every printer problem; the reason is its tooltip.</summary>
    public const string NoPrinter = "Error: no printer connected";

    /// <summary>
    /// Null when the named Windows printer exists and is not offline; otherwise the
    /// reason it cannot be used. Asked at launch, when the printer setting changes
    /// and before every batch (the user, 2026-10-14).
    /// </summary>
    public static string? PrinterProblem(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "No printer chosen. Choose the SlideMate's Windows printer in Settings.";
        try
        {
            using var server = new LocalPrintServer();
            using var queue = server.GetPrintQueue(name);
            queue.Refresh();
            return queue.IsOffline ? $"“{name}” is offline." : null;
        }
        catch (Exception)
        {
            return $"“{name}” is not an installed printer.";
        }
    }

    /// <summary>Throws with the reason when the printer cannot be used; the caller words the status line.</summary>
    public string StartBatch()
    {
        var name = _settings().PrinterName;
        if (PrinterProblem(name) is { } reason) throw new InvalidOperationException(reason);
        return $"printer “{name}”";
    }

    public Task<SlidePrintResult> PrintSlideAsync(ResolvedLabel label, int slideIndex)
    {
        try
        {
            var s = _settings();
            var render = _renderer.Render(label, s.LabelWidthMm, s.LabelHeightMm, s.Dpi);

            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = new MemoryStream(render.PngBytes);
            image.EndInit();
            image.Freeze();

            const double DipPerInch = 96;
            const double MmPerInch = 25.4;
            var page = new FixedPage { Width = DipPerInch, Height = DipPerInch }; // 1" × 1", zero margins
            var img = new Image
            {
                Source = image,
                Width = s.LabelWidthMm / MmPerInch * DipPerInch,
                Height = s.LabelHeightMm / MmPerInch * DipPerInch,
                Stretch = System.Windows.Media.Stretch.Fill,
            };
            FixedPage.SetLeft(img, 0);
            FixedPage.SetTop(img, 0);
            page.Children.Add(img);
            page.Measure(new Size(DipPerInch, DipPerInch));
            page.Arrange(new Rect(0, 0, DipPerInch, DipPerInch));
            page.UpdateLayout();

            using var server = new LocalPrintServer();
            using var queue = server.GetPrintQueue(s.PrinterName);
            var writer = PrintQueue.CreateXpsDocumentWriter(queue);
            writer.Write(page, SlidePageTicket(queue));

            return Task.FromResult(new SlidePrintResult(true, label.FullText));
        }
        catch (Exception ex)
        {
            return Task.FromResult(new SlidePrintResult(false, ex.Message));
        }
    }
}
