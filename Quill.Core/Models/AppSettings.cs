namespace Quill.Core.Models;

public sealed class AppSettings
{
    /// <summary>
    /// The folder Quill.exe runs from. Filled in by the storage provider on every load and
    /// save; a value in an old settings.json is ignored (2026-11-15: no folder is picked).
    /// </summary>
    public string StorageRoot { get; set; } = "";

    /// <summary>Installed Windows printer name (the Pyramid Innovation driver's queue).</summary>
    public string PrinterName { get; set; } = "";

    // HopperWarningThreshold lived here until 2026-10-14 (the Layout hopper banner it fed was
    // dropped); an old settings.json still carrying it loads fine, the key is ignored.

    /// <summary>
    /// Bumped when a stored value's meaning changes. Files from before 2026-09-11
    /// have no version (deserialize as 0; 24 × 20 was an uncalibrated placeholder
    /// then). SaveSettings always stamps the current version.
    /// </summary>
    public int SettingsVersion { get; set; }
    public const int CurrentSettingsVersion = 2;

    public string DefaultTemplateName { get; set; } = "";

    // Printable label area. 22 x 22 mm fits the SlideMate AS slide (2026-09-11:
    // the earlier 24 x 20 placeholder clipped text on the printed slide).
    public double LabelWidthMm { get; set; } = 22;
    public double LabelHeightMm { get; set; } = 22;
    public int Dpi { get; set; } = 300;

    // Template Designer editing aids (never affect the printed label).
    public int DesignerGridPt { get; set; } = 4;    // 0 = no grid
    public bool DesignerSnap { get; set; } = true;
    public bool DesignerGuides { get; set; } = true;   // alignment guides while dragging

    // Print tab preferences.
    public bool PrintSortNumbersDesc { get; set; }
    public bool PrintSortLettersDesc { get; set; }
    public int PrintPreviewPerRow { get; set; } = 5;

    // Print Queue tab: thumbnails per row (its own value — the queue shows more, smaller tiles).
    public int QueuePreviewPerRow { get; set; } = 8;
    // History tab: the same tile grid as the queue, its own value (2026-10-13).
    public int HistoryPreviewPerRow { get; set; } = 8;

    public AppSettings Clone() => (AppSettings)MemberwiseClone();
}
