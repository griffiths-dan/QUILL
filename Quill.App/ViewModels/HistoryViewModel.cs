using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Quill.App.Services;
using Quill.Core.Models;
using Quill.Core.Services;

namespace Quill.App.ViewModels;

/// <summary>One printed slide: the queue's own thumbnail, handed over as it printed.</summary>
public partial class HistoryEntry : ObservableObject
{
    public required string LabelText { get; init; }
    public required DateTime Timestamp { get; init; }
    public required string Status { get; init; }
    public required ResolvedLabel Label { get; init; }
    public ImageSource? Image { get; init; }
    public bool Failed { get; init; }
    public string TimeText => Timestamp.ToString("HH:mm:ss");

    [ObservableProperty] private bool isSelected;
}

/// <summary>
/// Everything printed since the app opened, shown as tiles exactly like the Print Queue
/// (the user, 2026-10-13). Reprints go back through the Print Queue in selection order.
/// </summary>
public partial class HistoryViewModel : ObservableObject
{
    private readonly AppState? _state;

    public ObservableCollection<HistoryEntry> Entries { get; } = new();

    /// <summary>Click order — Reprint Selected queues in exactly this order.</summary>
    public List<HistoryEntry> SelectedEntries { get; } = new();
    private HistoryEntry? _anchor;

    /// <summary>Wired by MainViewModel: appends labels to the Print Queue, returns how many.</summary>
    public Func<IEnumerable<ResolvedLabel>, int>? EnqueueReprints { get; set; }

    [ObservableProperty] private bool hasSelection;
    /// <summary>The window's status bar: reprints and clears are reported there.</summary>
    public StatusBar Status { get; }
    /// <summary>True while anything has printed this session; the toolbar keys off it.</summary>
    [ObservableProperty] private bool hasEntries;
    /// <summary>Toolbar labels, same pattern as the Print Queue (UI review 2026-10-12).</summary>
    [ObservableProperty] private string selectToggleText = "Select All";
    [ObservableProperty] private string reprintText = "Reprint Selected (0)";
    /// <summary>Thumbnails per row, 2–12, remembered across sessions like the queue's.</summary>
    [ObservableProperty] private int previewPerRow = 8;

    /// <summary>True when every entry is selected, so the toggle knows to unselect.</summary>
    public bool AllSelected => Entries.Count > 0 && SelectedEntries.Count == Entries.Count;

    /// <summary>The state is optional only for harnesses; the app always passes it.</summary>
    public HistoryViewModel(AppState? state = null, StatusBar? status = null)
    {
        _state = state;
        Status = status ?? new StatusBar();
        if (state is not null)
        {
            PreviewPerRow = Math.Clamp(state.Settings.HistoryPreviewPerRow, 2, 12);
            state.SettingsChanged += () => PreviewPerRow = Math.Clamp(state.Settings.HistoryPreviewPerRow, 2, 12);
        }
        Entries.CollectionChanged += (_, _) => UpdateState();
    }

    partial void OnPreviewPerRowChanged(int value)
    {
        if (value < 2) { PreviewPerRow = 2; return; }
        if (value > 12) { PreviewPerRow = 12; return; }
        if (_state is null || _state.Settings.HistoryPreviewPerRow == value) return;
        var updated = _state.Settings.Clone();
        updated.HistoryPreviewPerRow = value;
        _state.SaveSettings(updated);
    }

    [RelayCommand] private void PerRowUp() => PreviewPerRow = Math.Min(12, PreviewPerRow + 1);
    [RelayCommand] private void PerRowDown() => PreviewPerRow = Math.Max(2, PreviewPerRow - 1);

    /// <summary>
    /// History holds the newest 999 slides, the same number as the Print Queue (the user,
    /// 2026-12-01); older ones drop off. Each entry keeps a full-size picture, so a Quill left
    /// open for many days of printing would otherwise keep growing.
    /// </summary>
    public const int MaxEntries = 999;

    public void Add(ResolvedLabel label, SlidePrintResult result, ImageSource? image = null)
    {
        while (Entries.Count >= MaxEntries)
        {
            var oldest = Entries[0];
            SelectedEntries.Remove(oldest);
            if (ReferenceEquals(_anchor, oldest)) _anchor = null;
            Entries.RemoveAt(0);
        }
        Entries.Add(new HistoryEntry
        {
            LabelText = label.FullText,
            Timestamp = DateTime.Now,
            Status = result.Success ? "Sent" : "Failed: " + result.Detail,
            Failed = !result.Success,
            Label = label,
            Image = image,
        });
    }

    /// <summary>Click toggles; Ctrl behaves the same; Shift ranges from the anchor — as on the queue.</summary>
    public void TileClicked(HistoryEntry entry, bool ctrl, bool shift)
    {
        _ = ctrl;
        if (shift && _anchor is not null && Entries.Contains(_anchor))
        {
            int a = Entries.IndexOf(_anchor);
            int b = Entries.IndexOf(entry);
            if (a > b) (a, b) = (b, a);
            foreach (var t in Entries) SetSelected(t, false);
            for (int i = a; i <= b; i++) SetSelected(Entries[i], true);
        }
        else
        {
            SetSelected(entry, !entry.IsSelected);
            _anchor = entry;
        }
        UpdateState();
    }

    /// <summary>Replaces the selection with exactly these entries, in this order (harness + tests).</summary>
    public void UpdateSelection(IEnumerable<HistoryEntry> selected)
    {
        foreach (var e in Entries) SetSelected(e, false);
        foreach (var e in selected) SetSelected(e, true);
        UpdateState();
    }

    private void SetSelected(HistoryEntry entry, bool selected)
    {
        if (entry.IsSelected == selected) return;
        entry.IsSelected = selected;
        if (selected) SelectedEntries.Add(entry);
        else SelectedEntries.Remove(entry);
    }

    [RelayCommand(CanExecute = nameof(HasEntries))]
    private void ToggleSelectAll()
    {
        bool all = AllSelected;
        foreach (var e in Entries) SetSelected(e, !all);
        _anchor = all ? null : Entries.LastOrDefault();
        UpdateState();
    }

    private void UpdateState()
    {
        SelectedEntries.RemoveAll(e => !Entries.Contains(e));
        int selected = SelectedEntries.Count;
        HasEntries = Entries.Count > 0;
        HasSelection = selected > 0;
        ReprintText = $"Reprint Selected ({selected})";
        SelectToggleText = AllSelected ? "Unselect All" : "Select All";
        ReprintCommand.NotifyCanExecuteChanged();
        ClearHistoryCommand.NotifyCanExecuteChanged();
        ToggleSelectAllCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Reprint()
    {
        if (EnqueueReprints is null || SelectedEntries.Count == 0) return;
        var labels = SelectedEntries.Select(e => e.Label).ToList();
        int added = EnqueueReprints(labels);
        // When some did not fit, the queue has already said "Error: Print Queue full" with the
        // count refused; a routine "added" line must not replace it (review 2026-11-30).
        if (added == labels.Count) Status.Show($"{StatusBar.Count(added, "slide")} added to Print Queue");
    }

    [RelayCommand(CanExecute = nameof(HasEntries))]
    private void ClearHistory()
    {
        if (Entries.Count == 0) return;
        if (!Views.QuillDialog.Confirm("Clear Print History",
                $"Clear all {Entries.Count} entries from the print history?", "Clear", "Cancel"))
            return;
        SelectedEntries.Clear();
        _anchor = null;
        Entries.Clear();   // CollectionChanged refreshes the toolbar
        Status.Show("Print history cleared");
    }
}
