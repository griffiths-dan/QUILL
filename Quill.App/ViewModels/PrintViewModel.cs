using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Quill.App.Services;
using Quill.Core.Models;
using Quill.Core.Services;

namespace Quill.App.ViewModels;

public partial class PreviewTile : ObservableObject
{
    public required ImageSource Image { get; init; }
    public required string CounterText { get; init; }
    public required bool Overflowed { get; init; }
    public required string FullText { get; init; }

    /// <summary>Excluded from sending (red badge, dimmed); click anywhere toggles.</summary>
    [ObservableProperty] private bool isRemoved;
}

public enum PrintInputKind { Text, Date, NumberCounter, LetterCounter }

/// <summary>
/// Where a Layout text field stands (the user, 2026-10-14): Empty prints nothing (red),
/// Default is the template's prefilled text nobody has visited (orange), Confirmed has
/// been clicked or tabbed into, whatever it says (green). Date and counter inputs are
/// None and keep the normal colours.
/// </summary>
public enum InputState { None, Empty, Default, Confirmed }

/// <summary>
/// One entry row on the Print tab, generated from the selected template's fields:
/// free text, a calendar-popup date, or Start/End/Range spins for the counters.
/// Start or End edits recompute Range; Range edits move End (decision 2026-09-02).
/// Letters never wrap: End is Start…Z.
/// </summary>
public partial class PrintInputViewModel : ObservableObject
{
    public required FieldRef Field { get; init; }
    public required PrintInputKind Kind { get; init; }
    public required string Label { get; init; }

    /// <summary>Set for a Custom field's input: the template field whose printed text it edits.</summary>
    public TemplateField? Source { get; init; }
    public bool IsCustom => Source is not null;

    public bool IsText => Kind == PrintInputKind.Text;
    public bool IsDate => Kind == PrintInputKind.Date;
    public bool IsNumber => Kind == PrintInputKind.NumberCounter;
    public bool IsLetter => Kind == PrintInputKind.LetterCounter;

    [ObservableProperty] private string text = "";
    [ObservableProperty] private DateTime date = Today();

    /// <summary>Today's date. The harness replaces it to check a Quill left open overnight.</summary>
    public static Func<DateTime> Today { get; set; } = () => DateTime.Today;

    /// <summary>
    /// True once the user has chosen a date. Until then the Date field follows the calendar
    /// (the user, 2026-12-01): Quill left open overnight used to print yesterday's date.
    /// </summary>
    public bool DatePicked { get; private set; }
    private bool _followingToday;

    /// <summary>Moves an unpicked date to today. True when it changed.</summary>
    public bool FollowToday()
    {
        if (!IsDate || DatePicked || Date == Today()) return false;
        _followingToday = true;
        try { Date = Today(); }
        finally { _followingToday = false; }
        return true;
    }

    /// <summary>Puts back a date kept across a template reload, with whether the user had picked it.</summary>
    public void RestoreDate(DateTime value, bool picked)
    {
        _followingToday = true;
        try { Date = value; }
        finally { _followingToday = false; }
        DatePicked = picked;
    }

    /// <summary>True once the user has clicked or tabbed into the box (the view sets it on keyboard focus).</summary>
    [ObservableProperty] private bool touched;

    /// <summary>Drives the caption and outline colour on Layout.</summary>
    public InputState State => !IsText ? InputState.None
        : Text.Trim().Length == 0 ? InputState.Empty
        : Touched ? InputState.Confirmed : InputState.Default;

    partial void OnTouchedChanged(bool value) => OnPropertyChanged(nameof(State));

    // Numbers (1..999) or letter indexes surfaced as strings for the letter kind.
    [ObservableProperty] private int start = 1;
    [ObservableProperty] private int end = 8;
    [ObservableProperty] private int range = 8;
    [ObservableProperty] private string startLetter = "A";
    [ObservableProperty] private string endLetter = "H";

    private bool _linking;
    public event Action? Changed;

    private int MaxValue => IsLetter ? 26 : CounterSettings.MaxSlideNumber;

    private static int LetterIndex(string s) =>
        s.Trim().ToUpperInvariant() is [>= 'A' and <= 'Z' and var c] ? c - 'A' + 1 : 1;
    private static string LetterAt(int oneBased) => ((char)('A' + Math.Clamp(oneBased, 1, 26) - 1)).ToString();

    private int StartVal => IsLetter ? LetterIndex(StartLetter) : Start;
    private int EndVal => IsLetter ? LetterIndex(EndLetter) : End;

    private void SetStartVal(int v) { if (IsLetter) StartLetter = LetterAt(v); else Start = v; }
    private void SetEndVal(int v) { if (IsLetter) EndLetter = LetterAt(v); else End = v; }

    private void Link(Action body)
    {
        if (_linking) return;
        _linking = true;
        try { body(); }
        finally { _linking = false; }
        Changed?.Invoke();
    }

    partial void OnTextChanged(string value)
    {
        OnPropertyChanged(nameof(State));
        Changed?.Invoke();
    }
    partial void OnDateChanged(DateTime value)
    {
        if (!_followingToday) DatePicked = true;
        Changed?.Invoke();
    }

    /// <summary>
    /// The most values this counter may hold so the whole batch stays within the Print Queue's
    /// 999 slides (the user, 2026-12-01: Layout does not accept more). Set by the Layout tab:
    /// for slide numbers it is 999 divided by the letters per set, and the other way round.
    /// </summary>
    public Func<int>? CountLimit { get; set; }
    /// <summary>Raised when a typed value was cut back to that limit.</summary>
    public event Action? Limited;
    // Never above MaxValue: "no limit" arrives as int.MaxValue, and Start + MaxCount would overflow.
    private int MaxCount => Math.Clamp(CountLimit?.Invoke() ?? MaxValue, 1, MaxValue);

    // Start/End edited → Range follows (End pushed up if Start passes it).
    partial void OnStartChanged(int value) => Link(AfterStartEdit);
    partial void OnStartLetterChanged(string value) => Link(AfterStartEdit);
    partial void OnEndChanged(int value) => Link(AfterEndEdit);
    partial void OnEndLetterChanged(string value) => Link(AfterEndEdit);
    // Range edited → End follows.
    partial void OnRangeChanged(int value) => Link(AfterRangeEdit);

    private void AfterStartEdit()
    {
        int s = Math.Clamp(StartVal, 1, MaxValue);
        SetStartVal(s);
        if (EndVal < s) SetEndVal(s);
        if (EndVal - s + 1 > MaxCount) { SetEndVal(s + MaxCount - 1); Limited?.Invoke(); }
        Range = EndVal - s + 1;
    }

    private void AfterEndEdit()
    {
        int s = StartVal;
        int top = Math.Min(MaxValue, s + MaxCount - 1);
        if (EndVal > top && top < MaxValue) Limited?.Invoke();
        int e = Math.Clamp(EndVal, s, top);
        SetEndVal(e);
        Range = e - s + 1;
    }

    private void AfterRangeEdit()
    {
        int s = StartVal;
        int most = Math.Min(MaxValue - s + 1, MaxCount);
        if (Range > most && most < MaxValue - s + 1) Limited?.Invoke();
        int r = Math.Clamp(Range, 1, most);
        Range = r;
        SetEndVal(s + r - 1);
    }

    [RelayCommand] private void StartUp() { if (StartVal < MaxValue) SetStartVal(StartVal + 1); }
    [RelayCommand] private void StartDown() { if (StartVal > 1) SetStartVal(StartVal - 1); }
    [RelayCommand] private void EndUp() { if (EndVal < MaxValue) SetEndVal(EndVal + 1); }
    [RelayCommand] private void EndDown() { if (EndVal > StartVal) SetEndVal(EndVal - 1); }
    [RelayCommand] private void RangeUp() => Range = Range + 1;   // AfterRangeEdit holds it to what fits
    [RelayCommand] private void RangeDown() => Range = Math.Max(1, Range - 1);

    /// <summary>
    /// Slide numbers only: moves Start to the number after End and keeps the count, so the
    /// next batch carries on where this one stopped (1 to 8 sent, next is 9 to 16). Does
    /// nothing at the top of the range, where there is no next number.
    /// </summary>
    public void AdvanceToNextRun()
    {
        if (!IsNumber) return;
        int count = CountValue, next = EndVal + 1;
        if (next > MaxValue) return;
        Start = next;     // End follows up to it, count drops to 1
        Range = count;    // then the count is put back (clamped to what is left)
    }

    public int CountValue => Math.Max(1, EndVal - StartVal + 1);
    public int StartValue => Math.Clamp(StartVal, 1, MaxValue);
    public char StartLetterChar => LetterAt(StartVal)[0];
}

/// <summary>
/// The LAYOUT tab (renamed from Print 2026-09-03): the user picks a template,
/// enters values, curates the batch with the green/red badges, sorts it, and
/// sends it to the Print Queue. Printing happens on the Print Queue tab.
/// </summary>
public partial class PrintViewModel : ObservableObject
{
    private readonly AppState _state;
    private readonly ILabelRenderer _renderer;
    private readonly PrintQueueViewModel _queue;
    private readonly DispatcherTimer _previewTimer;

    /// <summary>Wired by MainViewModel for the Manage button.</summary>
    public Action? NavigateToDesigner { get; set; }

    [ObservableProperty] private LabelTemplate? selectedTemplate;
    [ObservableProperty] private string validationText = "";
    [ObservableProperty] private string sendText = "Send to Print Queue (0)";
    [ObservableProperty] private bool canSend;

    /// <summary>The window's status bar: "8 slides added to the Print Queue." goes there.</summary>
    public StatusBar Status { get; }

    /// <summary>Entry rows, one per distinct field kind, in the template's reading order.</summary>
    public ObservableCollection<PrintInputViewModel> Inputs { get; } = new();
    public ObservableCollection<PreviewTile> PreviewTiles { get; } = new();
    public ObservableCollection<LabelTemplate> Templates => _state.Templates;

    /// <summary>Counter texts excluded from sending; survives preview rebuilds.</summary>
    private readonly HashSet<string> _removed = new();

    // Preview-bar preferences (persisted): print/preview order and thumbnail density.
    [ObservableProperty] private bool sortNumbersDesc;
    [ObservableProperty] private bool sortLettersDesc;
    [ObservableProperty] private int previewPerRow = 5;
    [ObservableProperty] private string sortSlidesText = "Slides: 1 → N";
    [ObservableProperty] private string sortSetsText = "Sets: A → Z";
    [ObservableProperty] private bool hasNumberCounter;
    [ObservableProperty] private bool hasLetterCounter;
    private bool _loadingPrefs;

    partial void OnSortNumbersDescChanged(bool value) { PersistPrintPrefs(); SchedulePreview(); }
    partial void OnSortLettersDescChanged(bool value) { PersistPrintPrefs(); SchedulePreview(); }

    partial void OnPreviewPerRowChanged(int value)
    {
        if (value < 2) { PreviewPerRow = 2; return; }
        if (value > 12) { PreviewPerRow = 12; return; }
        PersistPrintPrefs();
    }

    private void PersistPrintPrefs()
    {
        if (_loadingPrefs) return;
        var s = _state.Settings;
        if (s.PrintSortNumbersDesc == SortNumbersDesc && s.PrintSortLettersDesc == SortLettersDesc
            && s.PrintPreviewPerRow == PreviewPerRow) return;
        var updated = s.Clone();
        updated.PrintSortNumbersDesc = SortNumbersDesc;
        updated.PrintSortLettersDesc = SortLettersDesc;
        updated.PrintPreviewPerRow = PreviewPerRow;
        _state.SaveSettings(updated);
    }

    [RelayCommand] private void ToggleSortSlides() => SortNumbersDesc = !SortNumbersDesc;
    [RelayCommand] private void ToggleSortSets() => SortLettersDesc = !SortLettersDesc;
    [RelayCommand] private void PerRowUp() => PreviewPerRow = Math.Min(12, PreviewPerRow + 1);
    [RelayCommand] private void PerRowDown() => PreviewPerRow = Math.Max(2, PreviewPerRow - 1);

    /// <summary>Counters in the chosen print order: number direction, then letter direction.</summary>
    private List<SlideCounter> OrderedCounters(CounterSettings settings)
    {
        var counters = CounterGenerator.Generate(settings).ToList();
        counters.Sort((a, b) =>
        {
            int byNumber = a.Number.CompareTo(b.Number);
            if (byNumber != 0) return SortNumbersDesc ? -byNumber : byNumber;
            int byLetter = (a.Letter ?? ' ').CompareTo(b.Letter ?? ' ');
            return SortLettersDesc ? -byLetter : byLetter;
        });
        return counters;
    }

    private void UpdateSortLabels()
    {
        var number = Input(PrintInputKind.NumberCounter);
        var letter = Input(PrintInputKind.LetterCounter);
        HasNumberCounter = number is not null;
        HasLetterCounter = letter is not null;
        if (number is not null)
            SortSlidesText = SortNumbersDesc
                ? $"Slides: {number.End} → {number.Start}"
                : $"Slides: {number.Start} → {number.End}";
        if (letter is not null)
            SortSetsText = SortLettersDesc
                ? $"Sets: {letter.EndLetter} → {letter.StartLetter}"
                : $"Sets: {letter.StartLetter} → {letter.EndLetter}";
    }

    // Send feedback lives on the button itself: it briefly reads
    // "Sending Slide Labels to Print Queue…" instead of a status line below.
    private readonly DispatcherTimer _sendFlashTimer;
    private readonly DispatcherTimer _todayTimer;
    private bool _sendFlashing;

    public PrintViewModel(AppState state, ILabelRenderer renderer, PrintQueueViewModel queue, StatusBar? status = null)
    {
        _state = state;
        _renderer = renderer;
        _queue = queue;
        Status = status ?? new StatusBar();

        _previewTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _previewTimer.Tick += (_, _) => { _previewTimer.Stop(); RebuildPreview(); };

        _sendFlashTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.8) };
        _sendFlashTimer.Tick += (_, _) =>
        {
            _sendFlashTimer.Stop();
            _sendFlashing = false;
            UpdatePrintState();
        };

        // Once a minute: has the day changed under a Date field nobody picked a date in?
        _todayTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        _todayTimer.Tick += (_, _) => FollowToday();
        _todayTimer.Start();

        _loadingPrefs = true;
        SortNumbersDesc = state.Settings.PrintSortNumbersDesc;
        SortLettersDesc = state.Settings.PrintSortLettersDesc;
        PreviewPerRow = Math.Clamp(state.Settings.PrintPreviewPerRow, 2, 12);
        _loadingPrefs = false;

        _state.TemplatesReloading += OnTemplatesReloading;
        _state.TemplatesReloaded += OnTemplatesReloaded;
        _state.SettingsChanged += SchedulePreview;
        OnTemplatesReloaded();
    }

    // ---- Template reloads (every Designer save, storage-root change) must not
    // wipe what was typed here (review 2026-09-11). The list is cleared and
    // rebuilt, which also makes the template ComboBox push null; so the state
    // is snapshotted before the clear and restored once the same-named template
    // is back.
    private bool _reloading;
    private string? _reloadName;
    private List<InputSnapshot> _reloadInputs = new();
    private HashSet<string> _reloadRemoved = new();

    private sealed record InputSnapshot(PrintInputKind Kind, FieldRef Field, string? CustomName, int CustomIndex,
                                        string Text, bool Touched, DateTime Date, bool DatePicked, int Start, int End, string StartLetter, string EndLetter);

    private void OnTemplatesReloading()
    {
        _reloading = true;
        _reloadName = SelectedTemplate?.Name;
        _reloadRemoved = new HashSet<string>(_removed);
        _reloadInputs = Inputs.Select(i => new InputSnapshot(
            i.Kind, i.Field,
            i.Source is null ? null : (string.IsNullOrWhiteSpace(i.Source.CustomName) ? "Custom" : i.Source.CustomName.Trim()),
            i.Source is null || SelectedTemplate is null ? -1 : SelectedTemplate.Fields.IndexOf(i.Source),
            i.Text, i.Touched, i.Date, i.DatePicked, i.Start, i.End, i.StartLetter, i.EndLetter)).ToList();
    }

    private void OnTemplatesReloaded()
    {
        var target = _reloadName is null ? null : Templates.FirstOrDefault(t => t.Name == _reloadName);
        bool sameTemplate = target is not null;
        target ??= _state.DefaultTemplate;

        _reloading = true;               // the setter's handler stays quiet while we swap
        SelectedTemplate = target;
        _reloading = false;

        RebuildInputs();
        if (sameTemplate)
        {
            // What was typed was already within the limit; putting it back one box at a time
            // must not be cut against the other box's not-yet-restored default.
            _restoringInputs = true;
            try { RestoreInputs(); }
            finally { _restoringInputs = false; }
            _removed.Clear();
            _removed.UnionWith(_reloadRemoved);
        }
        else
        {
            _removed.Clear();
        }
        _reloadName = null;
        _reloadInputs.Clear();
        _reloadRemoved.Clear();
        SchedulePreview();
    }

    /// <summary>Puts snapshotted values back into the rebuilt inputs (custom fields match by Field Name, then position).</summary>
    private void RestoreInputs()
    {
        var pool = _reloadInputs.ToList();
        foreach (var input in Inputs)
        {
            InputSnapshot? snap;
            if (input.IsCustom)
            {
                string name = string.IsNullOrWhiteSpace(input.Source!.CustomName) ? "Custom" : input.Source.CustomName.Trim();
                int index = SelectedTemplate?.Fields.IndexOf(input.Source) ?? -1;
                snap = pool.FirstOrDefault(s => s.CustomName == name && s.CustomIndex == index)
                    ?? pool.FirstOrDefault(s => s.CustomName == name)
                    ?? pool.FirstOrDefault(s => s.CustomName is not null && s.CustomIndex == index);
            }
            else
            {
                snap = pool.FirstOrDefault(s => s.CustomName is null && s.Kind == input.Kind && s.Field == input.Field);
            }
            if (snap is null) continue;
            pool.Remove(snap);
            switch (input.Kind)
            {
                case PrintInputKind.Text: input.Text = snap.Text; input.Touched = snap.Touched; break;
                case PrintInputKind.Date: input.RestoreDate(snap.Date, snap.DatePicked); break;
                case PrintInputKind.NumberCounter: input.Start = snap.Start; input.End = snap.End; break;
                case PrintInputKind.LetterCounter: input.StartLetter = snap.StartLetter; input.EndLetter = snap.EndLetter; break;
            }
        }
    }

    private bool _restoringInputs;
    private LabelTemplate? _lastUsable;

    partial void OnSelectedTemplateChanged(LabelTemplate? value)
    {
        // A damaged template is listed (red, not selectable) so it does not look deleted, but
        // it has nothing to print: anything that still selects it is put back.
        if (value is { IsDamaged: true })
        {
            SelectedTemplate = _lastUsable is not null && Templates.Contains(_lastUsable) ? _lastUsable : _state.DefaultTemplate;
            return;
        }
        _lastUsable = value;
        if (_reloading) return;
        _removed.Clear();
        RebuildInputs();
        SchedulePreview();
    }

    /// <summary>
    /// 999 slides at most in one batch, the size of the Print Queue (the user, 2026-12-01).
    /// Each counter may hold as many values as 999 divided by the other counter's count.
    /// </summary>
    private int CountLimitFor(PrintInputViewModel input)
    {
        if (_restoringInputs) return int.MaxValue;
        var other = Input(input.IsNumber ? PrintInputKind.LetterCounter : PrintInputKind.NumberCounter);
        return PrintQueueViewModel.MaxQueued / Math.Max(1, other?.CountValue ?? 1);
    }

    private void OnCountLimited() =>
        Status.ShowProblem("Error: 999 slides at most",
            $"A batch holds at most {PrintQueueViewModel.MaxQueued} slides, the size of the Print Queue. The value was set to the most that fits.");

    /// <summary>
    /// Moves a Date field nobody picked a date in to today. Called every minute, when the
    /// preview is rebuilt and before a send, so a Quill left open overnight prints the new date.
    /// </summary>
    public void FollowToday()
    {
        bool moved = false;
        foreach (var input in Inputs) moved |= input.FollowToday();
        if (moved) SchedulePreview();
    }

    /// <summary>
    /// One input per distinct session field kind, plus one per Custom field, ordered
    /// by first appearance on the label (top to bottom, left to right). Text inputs
    /// are prefilled with the template's default text (decision 2026-09-11); a
    /// Custom input is captioned with its Field Name and edits the printed text for
    /// this batch only — the template itself is never changed here.
    /// </summary>
    private void RebuildInputs()
    {
        foreach (var input in Inputs) { input.Changed -= SchedulePreview; input.Limited -= OnCountLimited; }
        Inputs.Clear();
        if (SelectedTemplate is null) return;

        var seen = new HashSet<FieldRef>();
        foreach (var f in SelectedTemplate.Fields.OrderBy(f => f.Y).ThenBy(f => f.X))
        {
            PrintInputViewModel input;
            if (f.Kind == RowItemKind.Literal)
            {
                input = new PrintInputViewModel
                {
                    Field = FieldRef.Lab, // unused for custom inputs; Source identifies the field
                    Kind = PrintInputKind.Text,
                    Label = CustomCaption(f),
                    Source = f,
                    Text = f.Literal,
                };
            }
            else
            {
                if (!seen.Add(f.Field)) continue;
                input = f.Field switch
                {
                    FieldRef.Date => new PrintInputViewModel { Field = f.Field, Kind = PrintInputKind.Date, Label = "DATE" },
                    FieldRef.SlideNumber => new PrintInputViewModel { Field = f.Field, Kind = PrintInputKind.NumberCounter, Label = "SLIDE NUMBER" },
                    FieldRef.SlideLetter => new PrintInputViewModel { Field = f.Field, Kind = PrintInputKind.LetterCounter, Label = "SLIDE LETTER" },
                    _ => new PrintInputViewModel
                    {
                        Field = f.Field,
                        Kind = PrintInputKind.Text,
                        Label = f.Field switch
                        {
                            FieldRef.AnimalId => "ANIMAL ID",
                            _ => f.Field.ToString().ToUpperInvariant(),
                        },
                        Text = f.DefaultText,
                    },
                };
            }
            input.Changed += SchedulePreview;
            if (input.IsNumber || input.IsLetter)
            {
                var counter = input;
                counter.CountLimit = () => CountLimitFor(counter);
                counter.Limited += OnCountLimited;
            }
            Inputs.Add(input);
        }
    }

    /// <summary>"ANIMAL ID" → "Animal Id", for the confirm that lists fields.</summary>
    private static string Pretty(PrintInputViewModel i) =>
        System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(i.Label.ToLowerInvariant());

    private static string CustomCaption(TemplateField f) =>
        (string.IsNullOrWhiteSpace(f.CustomName) ? "Custom" : f.CustomName.Trim()).ToUpperInvariant();

    /// <summary>
    /// The selected template with each Custom field's printed text replaced by what
    /// was typed in its Layout input. A per-batch copy; the stored template is untouched.
    /// </summary>
    private LabelTemplate EffectiveTemplate()
    {
        var t = SelectedTemplate!.Clone();
        foreach (var input in Inputs)
        {
            if (input.Source is null) continue;
            int i = SelectedTemplate.Fields.IndexOf(input.Source);
            if (i >= 0) t.Fields[i].Literal = input.Text;
        }
        return t;
    }

    private void SchedulePreview()
    {
        _previewTimer.Stop();
        _previewTimer.Start();
    }

    [RelayCommand]
    private void ManageTemplates() => NavigateToDesigner?.Invoke();

    /// <summary>Flips a slide between included (green ✓) and excluded (red ✕) —
    /// clicking the tile body or the badge both land here.</summary>
    [RelayCommand]
    private void ToggleRemoveTile(PreviewTile? tile)
    {
        if (tile is null) return;
        tile.IsRemoved = !tile.IsRemoved;
        if (tile.IsRemoved) _removed.Add(tile.CounterText);
        else _removed.Remove(tile.CounterText);
        UpdatePrintState();
    }

    private PrintInputViewModel? Input(PrintInputKind kind) => Inputs.FirstOrDefault(i => i.Kind == kind);

    private SessionInfo BuildSession()
    {
        string TextOf(FieldRef field) =>
            Inputs.FirstOrDefault(i => i.Kind == PrintInputKind.Text && !i.IsCustom && i.Field == field)?.Text ?? "";
        return new SessionInfo
        {
            Lab = TextOf(FieldRef.Lab),
            Experiment = TextOf(FieldRef.Experiment),
            Initials = TextOf(FieldRef.Initials),
            AnimalId = TextOf(FieldRef.AnimalId),
            Date = Input(PrintInputKind.Date)?.Date ?? DateTime.Today,
        };
    }

    /// <summary>
    /// Number only → continuous numbers; letter only → one lettered run;
    /// both → set mode; neither → a single slide.
    /// </summary>
    private (CounterSettings Settings, List<string> Errors) BuildCounterSettings()
    {
        var errors = new List<string>();
        var number = Input(PrintInputKind.NumberCounter);
        var letter = Input(PrintInputKind.LetterCounter);

        CounterSettings s;
        if (number is not null && letter is not null)
        {
            s = new CounterSettings
            {
                Mode = CounterMode.Set,
                SlidesPerSet = letter.CountValue,
                NumberOfSets = number.CountValue,
                StartSetNumber = number.StartValue,
                StartLetter = letter.StartLetterChar,
            };
        }
        else if (number is not null)
        {
            s = new CounterSettings
            {
                Mode = CounterMode.Continuous,
                StartNumber = number.StartValue,
                SlideCount = number.CountValue,
            };
        }
        else if (letter is not null)
        {
            s = new CounterSettings
            {
                Mode = CounterMode.Set,
                SlidesPerSet = letter.CountValue,
                NumberOfSets = 1,
                StartSetNumber = 1,
                StartLetter = letter.StartLetterChar,
            };
        }
        else
        {
            s = new CounterSettings { Mode = CounterMode.Continuous, StartNumber = 1, SlideCount = 1 };
        }

        errors.AddRange(CounterGenerator.Validate(s));
        return (s, errors);
    }

    private void UpdatePrintState()
    {
        int active = PreviewTiles.Count(t => !t.IsRemoved);
        if (_sendFlashing) return; // keep the confirmation text until the flash ends
        SendText = $"Send to Print Queue ({active})";
        // With something stopping the batch the button stays live: pressing it says what, in
        // the status bar, now that the red line under the fields is gone (the user, 2026-12-01).
        CanSend = active > 0 || ValidationText.Length > 0;
        SendToQueueCommand.NotifyCanExecuteChanged();
    }

    /// <summary>The short status-bar line for what stops the batch; its reason is <see cref="ValidationText"/>.</summary>
    private string _validationShort = "";
    private bool _previewBuiltOnce;

    /// <summary>Says in the status bar why the batch cannot be built (red, the reason as tooltip).</summary>
    private void ReportValidation() => Status.ShowProblem(_validationShort, ValidationText);

    private void RebuildPreview()
    {
        foreach (var input in Inputs) input.FollowToday();   // no reschedule: this is the rebuild
        PreviewTiles.Clear();
        var errors = new List<string>();
        string shortLine = "";
        if (SelectedTemplate is null)
        {
            shortLine = "Error: no template selected";
            errors.Add("No template selected. Create one in the Template Designer (Ctrl+T).");
        }
        else if (SelectedTemplate.Fields.Count == 0)
        {
            shortLine = "Error: template has no fields";
            errors.Add("This template has no fields. Add some in the Template Designer (Ctrl+T).");
        }

        CounterSettings? counterSettings = null;
        if (SelectedTemplate is not null)
        {
            var (s, counterErrors) = BuildCounterSettings();
            errors.AddRange(counterErrors);
            if (counterErrors.Count == 0) counterSettings = s;
            else if (shortLine.Length == 0) shortLine = "Error: slide numbers not valid";
        }

        // What stops a batch goes to the one status bar, not a line of its own on this tab
        // (the user, 2026-12-01). It is said when it first appears or changes; never for the
        // state Quill opens in, which would cover the launch messages about the printer and
        // the folder. Pressing Send says it again.
        var text = string.Join("\n", errors);
        bool changed = text != ValidationText;
        ValidationText = text;
        _validationShort = shortLine;
        if (text.Length > 0 && changed && _previewBuiltOnce) ReportValidation();
        _previewBuiltOnce = true;

        UpdateSortLabels();
        if (counterSettings is not null && SelectedTemplate is not null)
        {
            var session = BuildSession();
            var template = EffectiveTemplate();
            var settings = _state.Settings;
            var current = new HashSet<string>();
            foreach (var counter in OrderedCounters(counterSettings))
            {
                var label = LabelComposer.Resolve(template, session, counter);
                var render = _renderer.Render(label, settings.LabelWidthMm, settings.LabelHeightMm, settings.Dpi);
                var key = counter.ToString();
                current.Add(key);
                PreviewTiles.Add(new PreviewTile
                {
                    Image = ToImage(render.PngBytes),
                    CounterText = key,
                    Overflowed = render.Overflowed,
                    FullText = label.FullText,
                    IsRemoved = _removed.Contains(key),
                });
            }
            _removed.RemoveWhere(k => !current.Contains(k)); // forget slides no longer in the batch
        }

        UpdatePrintState();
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

    /// <summary>
    /// A field left empty or at its default text is also put to the user before anything
    /// is queued (the user, 2026-10-14): colour alone is easy to miss on the way to the
    /// button, and "Animal ID" on fifty slides is a wasted batch. True = go ahead.
    /// </summary>
    private bool ConfirmUnfinishedFields()
    {
        var texts = Inputs.Where(i => i.IsText).ToList();
        var empty = texts.Where(i => i.State == InputState.Empty).Select(Pretty).ToList();
        var untouched = texts.Where(i => i.State == InputState.Default).Select(Pretty).ToList();
        if (empty.Count == 0 && untouched.Count == 0) return true;

        var lines = new List<string>();
        if (empty.Count > 0) lines.Add("Empty: " + string.Join(", ", empty));
        if (untouched.Count > 0) lines.Add("Still the default text: " + string.Join(", ", untouched));
        return Views.QuillDialog.Confirm("Check the fields",
            "Warning: some fields are empty or still contain their default text.\n\n" + string.Join("\n", lines) +
            "\n\nSend the slides to the Print Queue anyway?", "Send", "Cancel");
    }

    /// <summary>
    /// Sends the included slides, in the current sort order, to the Print Queue.
    /// Asks about unfinished fields, then before adding slides whose labels are already queued.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanSend))]
    private void SendToQueue()
    {
        if (ValidationText.Length > 0) { ReportValidation(); return; }
        if (SelectedTemplate is null) return;
        FollowToday();
        var (counterSettings, errors) = BuildCounterSettings();
        if (errors.Count > 0)
        {
            ValidationText = string.Join("\n", errors);
            _validationShort = "Error: slide numbers not valid";
            ReportValidation();
            return;
        }

        var session = BuildSession();
        var template = EffectiveTemplate();
        var labels = OrderedCounters(counterSettings)
            .Where(c => !_removed.Contains(c.ToString()))
            .Select(c => LabelComposer.Resolve(template, session, c))
            .ToList();
        if (labels.Count == 0) return;

        // A batch goes in whole or not at all (review 2026-11-30). Part of a series in the queue,
        // with the slide numbers already moved on past the rest, printed a set with a gap.
        int room = PrintQueueViewModel.MaxQueued - _queue.Items.Count;
        if (labels.Count > room)
        {
            Status.ShowProblem("Error: Print Queue full",
                $"The Print Queue holds at most {PrintQueueViewModel.MaxQueued} slides and has room for {room}; this batch is {labels.Count}. Nothing was added. Print or remove some before sending more.");
            return;
        }

        if (!ConfirmUnfinishedFields()) return;

        int dupes = _queue.CountAlreadyQueued(labels);
        if (dupes > 0 && !Views.QuillDialog.Confirm("Duplicate slides",
                $"{dupes} of these {labels.Count} slides are already in the Print Queue. Add them anyway?",
                "Add anyway", "Cancel"))
            return;

        int added = _queue.Enqueue(labels);
        if (added == 0) return;   // capacity refused everything: Enqueue already warned
        Status.Show($"{StatusBar.Count(added, "slide")} added to Print Queue");

        // Ready for the next batch (the user, 2026-11-15): the typed text stays as it is and
        // the slide numbers move on to the next set. Nothing is stored; it lasts until Quill closes.
        foreach (var input in Inputs) input.AdvanceToNextRun();

        // Confirmation on the button itself — makes the destination unmistakable.
        _sendFlashing = true;
        SendText = "Sending Slide Labels to Print Queue…";
        CanSend = false;
        SendToQueueCommand.NotifyCanExecuteChanged();
        _sendFlashTimer.Stop();
        _sendFlashTimer.Start();
    }
}
