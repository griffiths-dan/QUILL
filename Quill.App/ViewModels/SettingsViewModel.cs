using System.Collections.ObjectModel;
using System.Printing;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Quill.App.Services;
using Quill.Core.Models;

namespace Quill.App.ViewModels;

public partial class SettingsViewModel : ObservableObject
{
    private readonly AppState _state;
    private readonly Quill.Core.Services.IPrintService _print;
    private readonly AppUpdater _updater;

    [ObservableProperty] private string printerName = "";
    [ObservableProperty] private string defaultTemplateName = "";
    [ObservableProperty] private string labelWidthMm = "22";
    [ObservableProperty] private string labelHeightMm = "22";
    [ObservableProperty] private string dpi = "300";

    /// <summary>The window's status bar: "Settings saved", or the value that was refused, in red.</summary>
    public StatusBar Status { get; }

    /// <summary>Set while the boxes are being filled from the saved settings, so that fill never re-saves.</summary>
    private bool _loading;

    public ObservableCollection<string> Printers { get; } = new();
    /// <summary>
    /// The DEFAULT TEMPLATE list: every template, a damaged one included (red, not
    /// selectable, like the other two template lists).
    /// </summary>
    public IReadOnlyList<LabelTemplate> TemplateChoices => _state.Templates.ToList();
    public string AppVersionText => $"Quill v{_updater.Current.ToString(3)}";

    // The data folder is not a setting: it is the folder Quill.exe runs from, the same for every
    // Windows login (the user, 2026-11-15), and since 2026-12-01 this tab does not show it either.

    public SettingsViewModel(AppState state, Quill.Core.Services.IPrintService print, AppUpdater updater, StatusBar? status = null)
    {
        _state = state;
        _print = print;
        _updater = updater;
        Status = status ?? new StatusBar();
        LoadPrinters();
        _state.TemplatesReloaded += () =>
        {
            OnPropertyChanged(nameof(TemplateChoices));
            // A list that is replaced blanks its selection: show the saved default again.
            _loading = true;
            try
            {
                DefaultTemplateName = _state.Settings.DefaultTemplateName;
                OnPropertyChanged(nameof(DefaultTemplateName));
            }
            finally { _loading = false; }
        };
        _state.SettingsChanged += LoadFromState;
        LoadFromState();
    }

    /// <summary>Reads the Windows printer list. An unreachable spooler leaves it empty; printing reports the error.</summary>
    private void LoadPrinters()
    {
        var names = new List<string>();
        try
        {
            using var server = new LocalPrintServer();
            names.AddRange(server.GetPrintQueues(new[] { EnumeratedPrintQueueTypes.Local, EnumeratedPrintQueueTypes.Connections })
                                 .Select(q => q.Name));
        }
        catch
        {
            // No print spooler access.
        }
        // The saved printer stays in the list even when Windows no longer has it, so the box
        // still shows the name the status bar is complaining about.
        var saved = _state.Settings.PrinterName;
        if (!string.IsNullOrEmpty(saved) && !names.Contains(saved)) names.Add(saved);

        _loading = true;
        try
        {
            Printers.Clear();
            foreach (var n in names) Printers.Add(n);
            PrinterName = saved;   // clearing the list blanks the selection; put it back
        }
        finally { _loading = false; }
    }

    /// <summary>
    /// Reads the printer list again: a driver installed while Quill is open shows up without
    /// a restart (review 2026-11-15, B4).
    /// </summary>
    [RelayCommand]
    private void RefreshPrinters() => LoadPrinters();   // no status line (the user, 2026-12-01)

    private void LoadFromState()
    {
        var s = _state.Settings;
        _loading = true;
        try
        {
            PrinterName = s.PrinterName;
            DefaultTemplateName = s.DefaultTemplateName;
            LabelWidthMm = s.LabelWidthMm.ToString();
            LabelHeightMm = s.LabelHeightMm.ToString();
            Dpi = s.Dpi.ToString();
        }
        finally { _loading = false; }
    }

    // Every box and list saves ITSELF the moment its value is committed (text boxes on focus
    // loss or Enter, lists on pick), and only itself: a wrong number in one box never stops
    // another box from saving (2026-11-15: a printer picked while another value was refused
    // was silently not saved, and people had to come back and set it again). A Save button
    // was dropped 2026-10-12: users forgot to press it.
    partial void OnPrinterNameChanged(string value)
    {
        if (_loading || value is null) return;
        if (!Save(s => s.PrinterName = value)) return;
        // A printer that is not there is worth more than "saved" (the user, 2026-10-14).
        if (WindowsPrintService.PrinterProblem(value) is { } reason)
            Status.ShowProblem(WindowsPrintService.NoPrinter, reason);
    }

    partial void OnDefaultTemplateNameChanged(string value)
    {
        if (_loading || value is null) return;
        Save(s => s.DefaultTemplateName = value);
    }

    partial void OnLabelWidthMmChanged(string value) => SaveMm(value, "Label width", (s, v) => s.LabelWidthMm = v);
    partial void OnLabelHeightMmChanged(string value) => SaveMm(value, "Label height", (s, v) => s.LabelHeightMm = v);

    partial void OnDpiChanged(string value)
    {
        if (_loading) return;
        if (int.TryParse(value.Trim(), out var v) && v is >= 72 and <= 1200) Save(s => s.Dpi = v);
        else Status.ShowProblem("Error: DPI must be 72–1200", "DPI must be a whole number 72–1200. The last good value stays in force.");
    }

    private void SaveMm(string text, string name, Action<AppSettings, double> apply)
    {
        if (_loading) return;
        // The Pyramid driver prints a 1 in × 1 in page; anything wider is clipped silently.
        if (double.TryParse(text.Trim(), out var v) && double.IsFinite(v) && v is > 0 and <= 25.4) Save(s => apply(s, v));
        else Status.ShowProblem($"Error: {name.ToLowerInvariant()} must be 0–25.4 mm",
                                $"{name} must be between 0 and 25.4 mm (the printer's 1-inch page). The last good value stays in force.");
    }

    /// <summary>
    /// Applies one change to a copy of the settings in force and saves it. False when the
    /// save failed; AppState has then already put the reason in the status bar.
    /// </summary>
    private bool Save(Action<AppSettings> change)
    {
        var updated = _state.Settings.Clone();
        change(updated);
        if (!_state.SaveSettings(updated)) return false;
        Status.Show("Settings saved");
        return true;
    }

    /// <summary>
    /// Sends one test slide to the CURRENTLY SAVED printer so the SlideMate
    /// hookup can be verified without building a batch.
    /// </summary>
    [RelayCommand]
    private async Task TestPrintAsync()
    {
        var label = new Quill.Core.Models.ResolvedLabel
        {
            Fields = new[]
            {
                new Quill.Core.Models.ResolvedField("QUILL TEST", Quill.Core.Models.RowAlignment.Center,
                    0, 8, 12, "Segoe UI", 10, "Bold"),
                new Quill.Core.Models.ResolvedField(DateTime.Now.ToString("MM/dd/yy HH:mm"),
                    Quill.Core.Models.RowAlignment.Center, 0, 26, 16, "Segoe UI", 7, "Regular"),
            },
            Counter = new Quill.Core.Models.SlideCounter(1, null),
        };

        try
        {
            var dest = _print.StartBatch();
            var result = await _print.PrintSlideAsync(label, 1);
            if (result.Success) Status.Show("Test slide sent", $"Test slide sent to {dest}.");
            else Status.ShowProblem("Error: test slide failed", result.Detail);
        }
        catch (Exception ex)
        {
            Status.ShowProblem(WindowsPrintService.NoPrinter, ex.Message);   // StartBatch only fails for printer reasons
        }
    }

    /// <summary>
    /// Prints the measurable calibration pattern (border at nominal bounds, mm
    /// ticks, center cross) to the currently SAVED printer.
    /// </summary>
    [RelayCommand]
    private void PrintCalibration()
    {
        try
        {
            var dest = Quill.App.Services.CalibrationSlide.Print(_state.Settings);
            Status.Show("Calibration slide sent", $"Calibration slide sent to {dest}.");
        }
        catch (Exception ex)
        {
            Status.ShowProblem("Error: calibration slide failed", ex.Message);
        }
    }
}
