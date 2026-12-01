using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Quill.App.Services;
using Quill.Core.Models;
using Quill.Core.Services;

namespace Quill.App.ViewModels;

/// <summary>One queued slide — a snapshot taken when it was sent from Layout.</summary>
public partial class QueueItem : ObservableObject
{
    public required ResolvedLabel Label { get; init; }
    public required ImageSource Image { get; init; }
    public required string CounterText { get; init; }
    public required string FullText { get; init; }
    public required bool Overflowed { get; init; }
    public DateTime QueuedAt { get; } = DateTime.Now;

    [ObservableProperty] private bool isSelected;
}

/// <summary>
/// The Print Queue (added 2026-09-03): Layout sends slides here; the user selects
/// with click/Ctrl/Shift and prints. Print All prints in chronological (send)
/// order and empties the queue; Print Selected prints in SELECTION order and
/// removes only what was printed.
/// </summary>
public partial class PrintQueueViewModel : ObservableObject
{
    private readonly AppState _state;
    private readonly ILabelRenderer _renderer;
    private readonly IPrintService _print;
    private readonly HistoryViewModel _history;

    public ObservableCollection<QueueItem> Items { get; } = new();
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    /// <summary>The queue holds at most this many slides (user decision 2026-09-11).</summary>
    public const int MaxQueued = 999;

    /// <summary>Click sequence — Print Selected prints in exactly this order.</summary>
    private readonly List<QueueItem> _selectionOrder = new();
    private QueueItem? _anchor;

    [ObservableProperty] private string printAllText = "Print All (0)";
    [ObservableProperty] private string printSelectedText = "Print Selected (0)";
    [ObservableProperty] private bool canPrintAll;
    [ObservableProperty] private bool canPrintSelected;
    [ObservableProperty] private bool isEmpty = true;
    /// <summary>The window's status bar: progress, results and removals are reported there.</summary>
    public StatusBar Status { get; }
    // One toggle button: "Select All" until everything is selected, then "Unselect All".
    [ObservableProperty] private string selectToggleText = "Select All";
    [ObservableProperty] private string removeSelectedText = "Remove Selected (0)";
    [ObservableProperty] private bool canRemoveSelected;
    [ObservableProperty] private int previewPerRow = 8;

    public PrintQueueViewModel(AppState state, ILabelRenderer renderer, IPrintService print, HistoryViewModel history,
                               StatusBar? status = null)
    {
        _state = state;
        _renderer = renderer;
        _print = print;
        _history = history;
        Status = status ?? new StatusBar();
        PreviewPerRow = Math.Clamp(state.Settings.QueuePreviewPerRow, 2, 12);
        _state.SettingsChanged += () => PreviewPerRow = Math.Clamp(_state.Settings.QueuePreviewPerRow, 2, 12);
    }

    /// <summary>Clamped to 2–12 and remembered across sessions (separately from the Layout tab's value).</summary>
    partial void OnPreviewPerRowChanged(int value)
    {
        if (value < 2) { PreviewPerRow = 2; return; }
        if (value > 12) { PreviewPerRow = 12; return; }
        if (_state.Settings.QueuePreviewPerRow == value) return;
        var updated = _state.Settings.Clone();
        updated.QueuePreviewPerRow = value;
        _state.SaveSettings(updated);
    }

    [RelayCommand] private void PerRowUp() => PreviewPerRow = Math.Min(12, PreviewPerRow + 1);
    [RelayCommand] private void PerRowDown() => PreviewPerRow = Math.Max(2, PreviewPerRow - 1);

    /// <summary>
    /// Select All / Unselect All on one button (2026-09-11): selects every queued
    /// slide (unselected ones join the selection order in queue order) until all
    /// are selected, then clears the selection.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanPrintAll))]
    private void ToggleSelectAll()
    {
        bool allSelected = Items.Count > 0 && Items.All(i => i.IsSelected);
        foreach (var item in Items) SetSelected(item, !allSelected);
        _anchor = allSelected ? null : Items.LastOrDefault();
        UpdateState();
    }

    /// <summary>Drops the selected slides from the queue without printing (asks first for more than one).</summary>
    [RelayCommand(CanExecute = nameof(CanRemoveSelected))]
    private void RemoveSelected()
    {
        var doomed = Items.Where(i => i.IsSelected).ToList();
        if (doomed.Count == 0) return;
        if (doomed.Count > 1 && !Views.QuillDialog.Confirm("Remove slides",
                $"Remove the {doomed.Count} selected slides from the Print Queue?", "Remove", "Cancel"))
            return;
        foreach (var item in doomed)
        {
            Items.Remove(item);
            _selectionOrder.Remove(item);
        }
        _anchor = null;
        UpdateState();
        Status.Show($"{StatusBar.Count(doomed.Count, "slide")} removed from Print Queue");
    }

    /// <summary>How many of these labels already sit in the queue (for the duplicate confirm).</summary>
    public int CountAlreadyQueued(IEnumerable<ResolvedLabel> labels)
    {
        var queued = Items.Select(i => i.FullText).ToHashSet();
        return labels.Count(l => queued.Contains(l.FullText));
    }

    /// <summary>
    /// Appends slides in the given order, rendering each snapshot now. Stops at the
    /// 999-slide capacity and warns about whatever did not fit.
    /// </summary>
    public int Enqueue(IEnumerable<ResolvedLabel> labels)
    {
        var settings = _state.Settings;
        int added = 0, refused = 0;
        foreach (var label in labels)
        {
            if (Items.Count >= MaxQueued) { refused++; continue; }
            var render = _renderer.Render(label, settings.LabelWidthMm, settings.LabelHeightMm, settings.Dpi);
            Items.Add(new QueueItem
            {
                Label = label,
                Image = ToImage(render.PngBytes),
                CounterText = label.Counter.ToString(),
                FullText = label.FullText,
                Overflowed = render.Overflowed,
            });
            added++;
        }
        UpdateState();
        if (refused > 0)
            Status.ShowProblem("Error: Print Queue full",
                $"The Print Queue holds at most {MaxQueued} slides. {refused} of these were not added; print or remove some first.");
        return added;
    }

    /// <summary>Click toggles; Ctrl behaves the same; Shift ranges from the anchor.</summary>
    public void TileClicked(QueueItem item, bool ctrl, bool shift)
    {
        _ = ctrl;
        if (shift && _anchor is not null && Items.Contains(_anchor))
        {
            int a = Items.IndexOf(_anchor);
            int b = Items.IndexOf(item);
            if (a > b) (a, b) = (b, a);
            foreach (var t in Items) SetSelected(t, false);
            for (int i = a; i <= b; i++) SetSelected(Items[i], true);
        }
        else
        {
            SetSelected(item, !item.IsSelected);
            _anchor = item;
        }
        UpdateState();
    }

    private void SetSelected(QueueItem item, bool selected)
    {
        if (item.IsSelected == selected) return;
        item.IsSelected = selected;
        if (selected) _selectionOrder.Add(item);
        else _selectionOrder.Remove(item);
    }

    private void UpdateState()
    {
        int selected = Items.Count(i => i.IsSelected);
        PrintAllText = $"Print All ({Items.Count})";
        PrintSelectedText = $"Print Selected ({selected})";
        RemoveSelectedText = $"Remove Selected ({selected})";
        // While a batch prints, nothing else may print, remove or clear (see PrintCoreAsync).
        CanPrintAll = Items.Count > 0 && !_printing;
        CanPrintSelected = selected > 0 && !_printing;
        CanRemoveSelected = selected > 0 && !_printing;
        IsEmpty = Items.Count == 0;
        SelectToggleText = Items.Count > 0 && selected == Items.Count ? "Unselect All" : "Select All";
        PrintAllCommand.NotifyCanExecuteChanged();
        PrintAllFromShortcutCommand.NotifyCanExecuteChanged();
        PrintSelectedCommand.NotifyCanExecuteChanged();
        RemoveSelectedCommand.NotifyCanExecuteChanged();
        ToggleSelectAllCommand.NotifyCanExecuteChanged();
        ClearQueueCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// True while a batch is going to the printer. The loop yields between slides so the window
    /// repaints, and slides leave the queue only when the batch ends; without this a second
    /// print command took the same slides again (review 2026-11-30). A busy guard only: a
    /// running batch still cannot be stopped.
    /// </summary>
    private bool _printing;

    /// <summary>Chronological (send) order; empties the queue.</summary>
    [RelayCommand(CanExecute = nameof(CanPrintAll))]
    private Task PrintAllAsync() => PrintCoreAsync(Items.ToList());

    /// <summary>
    /// Ctrl+P from anywhere. The button on the queue tab is deliberate enough on its
    /// own; a keystroke that can fire from any tab confirms first, since printing
    /// consumes slides and cannot be undone (UI audit 2026-09-17, C4).
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanPrintAll))]
    private Task PrintAllFromShortcutAsync()
    {
        int n = Items.Count;
        if (!Views.QuillDialog.Confirm("Print All",
                $"Print all {n} queued slide{(n == 1 ? "" : "s")} now?", "Print", "Cancel"))
            return Task.CompletedTask;
        return PrintAllAsync();
    }

    /// <summary>Selection order; only the printed slides leave the queue.</summary>
    [RelayCommand(CanExecute = nameof(CanPrintSelected))]
    private Task PrintSelectedAsync() =>
        PrintCoreAsync(_selectionOrder.Where(i => Items.Contains(i) && i.IsSelected).ToList());

    private async Task PrintCoreAsync(List<QueueItem> toPrint)
    {
        if (toPrint.Count == 0 || _printing) return;

        string dir;
        try
        {
            dir = _print.StartBatch();
        }
        catch (Exception ex)
        {
            Status.ShowProblem(WindowsPrintService.NoPrinter, ex.Message);   // StartBatch only fails for printer reasons
            return;
        }

        int ok = 0, failed = 0;
        _printing = true;
        UpdateState();
        try
        {
            for (int i = 0; i < toPrint.Count; i++)
            {
                // Printing is synchronous on the UI thread; yield between slides so the
                // window repaints and the progress line is visible on long batches.
                Status.Show($"Printing {i + 1} of {toPrint.Count}");
                await _dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background);
                var result = await _print.PrintSlideAsync(toPrint[i].Label, i + 1);
                _history.Add(toPrint[i].Label, result, toPrint[i].Image);   // the tile moves to History
                if (result.Success) ok++; else failed++;
            }

            foreach (var item in toPrint)
            {
                Items.Remove(item);
                _selectionOrder.Remove(item);
            }
            _anchor = null;
        }
        finally
        {
            _printing = false;
            UpdateState();
        }

        if (failed == 0) Status.Show($"Printed {StatusBar.Count(ok, "slide")}", $"Printed {StatusBar.Count(ok, "slide")} on {dir}.");
        else Status.ShowProblem($"Error: {failed} of {toPrint.Count} slides failed", "Windows refused those slides. They are on History with the others: hover a tile for the reason, then reprint from there.");
    }

    [RelayCommand(CanExecute = nameof(CanPrintAll))]   // nothing to clear = disabled, not a dead click
    private void ClearQueue()
    {
        if (Items.Count == 0) return;
        if (!Views.QuillDialog.Confirm("Clear Print Queue",
                $"Remove all {Items.Count} slides from the Print Queue?", "Clear", "Cancel"))
            return;
        Items.Clear();
        _selectionOrder.Clear();
        _anchor = null;
        UpdateState();
        Status.Show("Print Queue cleared");
    }

    private static ImageSource ToImage(byte[] png)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = new MemoryStream(png);
        image.EndInit();
        image.Freeze();
        return image;
    }
}
