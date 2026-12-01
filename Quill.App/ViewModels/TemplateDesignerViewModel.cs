using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Quill.App.Services;
using Quill.Core.Models;
using Quill.Core.Services;

namespace Quill.App.ViewModels;

/// <summary>One placed field, as edited in the designer.</summary>
public partial class FieldViewModel : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayName), nameof(IsDateField), nameof(IsLiteral))]
    private RowItemKind kind;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayName), nameof(IsDateField))]
    private FieldRef field = FieldRef.AnimalId;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayName))]
    private string literal = "";

    /// <summary>Custom fields only: the caption Layout shows above the field's input.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayName))]
    private string customName = "Custom";

    [ObservableProperty] private string dateFormat = "MM/dd/yy";

    /// <summary>
    /// What the designer canvas shows in this box and what prefills the field's
    /// Layout input (defaults to the field's name). For custom text fields this IS
    /// the printed literal, so the setter mirrors it.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayName))]
    private string defaultText = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLeft), nameof(IsCenter), nameof(IsRight))]
    private RowAlignment justify = RowAlignment.Left;

    /// <summary>Box top-left corner in grid units (1 unit = half the template font size).</summary>
    [ObservableProperty] private double x;
    [ObservableProperty] private double y;

    /// <summary>Box width in multiples of the digit zero's width.</summary>
    [ObservableProperty] private int widthChars = 8;

    // Per-field typography. Changing the family revalidates the style against
    // what that font actually provides.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AvailableStyles))]
    private string fontFamily = "Segoe UI";

    [ObservableProperty] private double fontSize = TemplateDesignerViewModel.DefaultFontPt;
    [ObservableProperty] private string fontStyleName = "Regular";

    public IReadOnlyList<string> AvailableStyles => Services.LabelMetrics.StylesFor(FontFamily);

    /// <summary>Part of the designer's current (possibly multi-field) selection.</summary>
    [ObservableProperty] private bool isSelected;
    public event Action<FieldViewModel>? SelectionChanged;
    partial void OnIsSelectedChanged(bool value) => SelectionChanged?.Invoke(this);

    public bool IsDateField => Kind == RowItemKind.Field && Field == FieldRef.Date;
    public bool IsLiteral => Kind == RowItemKind.Literal;
    public bool IsLeft => Justify == RowAlignment.Left;
    public bool IsCenter => Justify == RowAlignment.Center;
    public bool IsRight => Justify == RowAlignment.Right;

    public string DisplayName => Kind == RowItemKind.Literal
        ? (CustomName.Trim().Length > 0 ? CustomName.Trim() : "Custom")
        : Field switch
        {
            FieldRef.AnimalId => "Animal ID",
            FieldRef.SlideNumber => "Slide Number",
            FieldRef.SlideLetter => "Slide Letter",
            _ => Field.ToString(),
        };

    public event Action<FieldViewModel>? Changed;
    partial void OnLiteralChanged(string value) => Changed?.Invoke(this);
    partial void OnCustomNameChanged(string value) => Changed?.Invoke(this);

    partial void OnDateFormatChanged(string value)
    {
        SyncDateDefaultText();
        Changed?.Invoke(this);
    }
    partial void OnJustifyChanged(RowAlignment value) => Changed?.Invoke(this);
    /// <summary>Widest box anyone could need (a 6 pt "0" is ~3 pt, so 60 mm of label is ~55 chars).</summary>
    public const int MaxWidthChars = 200;

    // "NaN" and "Infinity" parse as doubles; neither is a position or a size (review 2026-09-11).
    partial void OnXChanged(double value)
    {
        if (!double.IsFinite(value)) { X = 0; return; }
        Changed?.Invoke(this);
    }
    partial void OnYChanged(double value)
    {
        if (!double.IsFinite(value)) { Y = 0; return; }
        Changed?.Invoke(this);
    }
    partial void OnWidthCharsChanged(int value)
    {
        var clamped = Math.Clamp(value, 1, MaxWidthChars);
        if (clamped != value) { WidthChars = clamped; return; }
        Changed?.Invoke(this);
    }

    partial void OnDefaultTextChanged(string value)
    {
        if (IsLiteral && Literal != value) Literal = value;
        Changed?.Invoke(this);
    }

    partial void OnFontFamilyChanged(string value)
    {
        if (!AvailableStyles.Contains(FontStyleName))
            FontStyleName = AvailableStyles.Contains("Regular") ? "Regular" : AvailableStyles[0];
        Changed?.Invoke(this);
    }

    /// <summary>Typed sizes are clamped to the allowed range when they commit (the SIZE box updates on focus loss).</summary>
    partial void OnFontSizeChanged(double value)
    {
        if (!double.IsFinite(value)) { FontSize = TemplateDesignerViewModel.DefaultFontPt; return; }
        var clamped = Math.Clamp(value, TemplateDesignerViewModel.MinFontPt, TemplateDesignerViewModel.MaxFontPt);
        if (clamped != value) { FontSize = clamped; return; }
        Changed?.Invoke(this);
    }
    partial void OnFontStyleNameChanged(string value) => Changed?.Invoke(this);

    /// <summary>
    /// A Date box always displays its format, uppercased for legibility (MM/DD/YY);
    /// the real case-sensitive .NET format is kept in DateFormat and the date
    /// itself is entered on Print.
    /// </summary>
    public void SyncDateDefaultText()
    {
        if (IsDateField) DefaultText = DateFormat.ToUpperInvariant();
    }

    public TemplateField ToModel() => new()
    {
        Kind = Kind, Field = Field, Literal = Literal, DateFormat = DateFormat,
        CustomName = Kind == RowItemKind.Literal ? DisplayName : "",
        Justify = Justify, X = X, Y = Y, WidthChars = WidthChars, DefaultText = DefaultText,
        FontFamily = FontFamily, FontSize = FontSize, FontStyleName = FontStyleName,
    };

    public static FieldViewModel FromModel(TemplateField m)
    {
        var vm = new FieldViewModel
        {
            Kind = m.Kind,
            Field = m.Field,
            Literal = m.Literal,
            CustomName = string.IsNullOrWhiteSpace(m.CustomName) ? "Custom" : m.CustomName.Trim(),
            DateFormat = string.IsNullOrWhiteSpace(m.DateFormat) ? "MM/dd/yy" : m.DateFormat,
            Justify = m.Justify,
            X = double.IsFinite(m.X) ? Math.Max(0, m.X) : 0,
            Y = double.IsFinite(m.Y) ? Math.Max(0, m.Y) : 0,
            WidthChars = Math.Clamp(m.WidthChars, 1, MaxWidthChars),
            FontFamily = string.IsNullOrWhiteSpace(m.FontFamily) ? "Segoe UI" : m.FontFamily,
            FontSize = m.FontSize > 0
                ? Math.Clamp(m.FontSize, TemplateDesignerViewModel.MinFontPt, TemplateDesignerViewModel.MaxFontPt)
                : TemplateDesignerViewModel.DefaultFontPt,
            FontStyleName = string.IsNullOrWhiteSpace(m.FontStyleName) ? "Regular" : m.FontStyleName,
            // Empty default text is a choice (Layout then starts the box empty and red) and stays
            // empty. It used to come back as the field's internal name ("AnimalId") on every
            // reopen and undo, and the next Save wrote that into the template (review 2026-11-30).
            DefaultText = m.DefaultText.Length > 0 ? m.DefaultText
                        : m.Kind == RowItemKind.Literal ? m.Literal : "",
        };
        vm.SyncDateDefaultText();
        return vm;
    }
}

/// <summary>
/// Canvas-based template designer. The header is modal (redesign 2026-09-01):
/// Idle shows [Load][New]; Load shows [✕][template dropdown][✓]; New shows
/// [✕][name field][+]. ✓/+ saves the editing session, ✕ discards it; both
/// return to Idle and clear the designer. One font family/size per template.
/// </summary>
public partial class TemplateDesignerViewModel : ObservableObject
{
    // 6–24 pt, default 8 (user decision 2026-09-11 after the 22 mm calibration):
    // 6 pt is the legibility floor at 300 dpi; 24 pt still leaves room for a second line.
    public const double MinFontPt = 6;
    public const double MaxFontPt = 24;
    public const double DefaultFontPt = 8;
    private const double FontStep = 0.5;

    private readonly AppState _state;

    public ObservableCollection<LabelTemplate> Templates => _state.Templates;
    public static IReadOnlyList<string> FontFamilies { get; } =
        System.Windows.Media.Fonts.SystemFontFamilies.Select(f => f.Source).OrderBy(s => s).ToList();

    // ---- Header (fixed layout, redesigned 2026-09-02): the Load dropdown, the
    // Name box, and the New/Save/Save As/Cancel buttons are always present and
    // never move. Save overwrites (or renames) the loaded template; Save As
    // creates a new one under the Name box's text; Cancel reverts unsaved edits.

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLoadedTemplate))]
    private LabelTemplate? selectedTemplate;
    private bool _suppressLoad;
    private string _loadedName = "";

    public bool HasLoadedTemplate => SelectedTemplate is not null;

    [ObservableProperty] private string name = "";

    /// <summary>True whenever the editor differs from the last loaded/saved state.</summary>
    [ObservableProperty] private bool isDirty;

    /// <summary>The window's status bar: saves, opens, deletes and refused moves are reported there.</summary>
    public StatusBar Status { get; }

    // Add controls
    // Lab removed from the menu 2026-09-02 (older templates containing it still work).
    public IReadOnlyList<string> AddChoices { get; } = new[]
    {
        "Experiment", "Initials", "Animal ID", "Date", "Slide Number", "Slide Letter", "Custom text",
    };
    private static readonly FieldRef[] AddFieldMap =
    {
        FieldRef.Experiment, FieldRef.Initials, FieldRef.AnimalId,
        FieldRef.Date, FieldRef.SlideNumber, FieldRef.SlideLetter,
    };
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCustomSelected))]
    private int addIndex;
    public bool IsCustomSelected => AddIndex == AddChoices.Count - 1;

    /// <summary>Standard date formats offered for Date fields (default MM/dd/yy).</summary>
    public static IReadOnlyList<string> DateFormats { get; } = new[]
    {
        "MM/dd/yy", "MM/dd/yyyy", "M/d/yy", "yyyy-MM-dd", "dd-MMM-yy", "ddMMMyy",
    };

    // Designer editing aids, persisted app-wide (never part of the label itself).
    [ObservableProperty] private int gridSizePt = 4;   // 0 = no grid
    [ObservableProperty] private bool snapOn = true;
    [ObservableProperty] private bool guidesOn = true; // alignment guides (snap + line) while dragging

    partial void OnGridSizePtChanged(int value)
    {
        if (value < 0) { GridSizePt = 0; return; }
        if (value > 10) { GridSizePt = 10; return; }
        PersistDesignerAids();
        RaiseCanvasChanged();
    }
    partial void OnSnapOnChanged(bool value) => PersistDesignerAids();
    partial void OnGuidesOnChanged(bool value) => PersistDesignerAids();

    private void PersistDesignerAids()
    {
        if (_loading) return;
        var s = _state.Settings;
        if (s.DesignerGridPt == GridSizePt && s.DesignerSnap == SnapOn && s.DesignerGuides == GuidesOn) return;
        var updated = s.Clone();
        updated.DesignerGridPt = GridSizePt;
        updated.DesignerSnap = SnapOn;
        updated.DesignerGuides = GuidesOn;
        _state.SaveSettings(updated);
    }

    [RelayCommand] private void GridSizeUp() => GridSizePt = Math.Min(10, GridSizePt + 1);
    [RelayCommand] private void GridSizeDown() => GridSizePt = Math.Max(0, GridSizePt - 1);

    /// <summary>Reading order (top to bottom, then left to right) is maintained here.</summary>
    public ObservableCollection<FieldViewModel> Fields { get; } = new();

    // ---- Selection (multi-select 2026-09-11). SelectedField is the PRIMARY: the most
    // recently selected field, which the property panel edits. Every selected field
    // carries IsSelected; _selectionOrder remembers the click order.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFieldSelection), nameof(SelectionTitle),
                              nameof(EditX), nameof(EditY), nameof(EditWidthChars))]
    private FieldViewModel? selectedField;
    private readonly List<FieldViewModel> _selectionOrder = new();
    private bool _syncingSelection;
    private bool _propagating;

    public bool HasFieldSelection => SelectedField is not null;
    public IReadOnlyList<FieldViewModel> Selected => _selectionOrder;
    public int SelectionCount => _selectionOrder.Count;
    public string SelectionTitle => _selectionOrder.Count > 1
        ? $"{_selectionOrder.Count} FIELDS SELECTED"
        : SelectedField?.DisplayName ?? "NO FIELD SELECTED";

    // ---- Property-panel X / Y / WIDTH boxes. They edit the primary field; while the
    // canvas is dragging they show the candidate geometry live (2026-09-17), and a
    // refused or abandoned drag simply falls back to the field's real values.
    private (double X, double Y, int Chars)? _preview;

    public double? EditX
    {
        get => _preview?.X ?? SelectedField?.X;
        set { if (value is { } v && SelectedField is { } f) f.X = v; }
    }
    public double? EditY
    {
        get => _preview?.Y ?? SelectedField?.Y;
        set { if (value is { } v && SelectedField is { } f) f.Y = v; }
    }
    public int? EditWidthChars
    {
        get => _preview?.Chars ?? SelectedField?.WidthChars;
        set { if (value is { } v && SelectedField is { } f) f.WidthChars = v; }
    }

    /// <summary>The canvas's in-flight geometry for the primary field (points, chars).</summary>
    public void SetDragPreview(double xPt, double yPt, int chars)
    {
        // Most mouse moves land on the value already shown (grid plateaus, a fixed width).
        var (oldX, oldY, oldChars) = (EditX, EditY, EditWidthChars);
        _preview = (xPt, yPt, chars);
        if (oldX != xPt) OnPropertyChanged(nameof(EditX));
        if (oldY != yPt) OnPropertyChanged(nameof(EditY));
        if (oldChars != chars) OnPropertyChanged(nameof(EditWidthChars));
    }

    public void ClearDragPreview()
    {
        if (_preview is null) return;
        _preview = null;
        RaiseEditGeometry();
    }

    private void RaiseEditGeometry()
    {
        OnPropertyChanged(nameof(EditX));
        OnPropertyChanged(nameof(EditY));
        OnPropertyChanged(nameof(EditWidthChars));
    }

    partial void OnSelectedFieldChanged(FieldViewModel? oldValue, FieldViewModel? newValue)
    {
        if (oldValue is not null) oldValue.PropertyChanged -= PrimaryPropertyChanged;
        if (newValue is not null) newValue.PropertyChanged += PrimaryPropertyChanged;
        if (!_syncingSelection)
        {
            // Set directly (canvas, harness): behaves like a plain click.
            if (newValue is null) ClearSelection(); else SelectOnly(newValue);
        }
        RaiseCanvasChanged();
    }

    private void OnFieldSelectionChanged(FieldViewModel f)
    {
        _selectionOrder.Remove(f);
        if (f.IsSelected) _selectionOrder.Add(f);
        SyncPrimary();
    }

    private void SyncPrimary()
    {
        _syncingSelection = true;
        try { SelectedField = _selectionOrder.LastOrDefault(); }
        finally { _syncingSelection = false; }
        OnPropertyChanged(nameof(SelectionTitle));
        OnPropertyChanged(nameof(SelectionCount));
        RaiseCanvasChanged();
    }

    public void ClearSelection()
    {
        foreach (var f in Fields) f.IsSelected = false;
    }

    public void SelectOnly(FieldViewModel f)
    {
        foreach (var o in Fields) if (!ReferenceEquals(o, f)) o.IsSelected = false;
        f.IsSelected = true;
        if (!ReferenceEquals(SelectedField, f)) { _selectionOrder.Remove(f); _selectionOrder.Add(f); SyncPrimary(); }
    }

    /// <summary>
    /// Click semantics (user spec 2026-09-11): plain click selects only that field;
    /// Ctrl+click adds it, or removes it if already selected; Shift+click selects
    /// every field between the primary and it in reading order, or resets the
    /// selection to just it when it is already selected.
    /// </summary>
    public void ClickSelect(FieldViewModel f, bool shift, bool ctrl)
    {
        if (ctrl) { f.IsSelected = !f.IsSelected; return; }
        if (shift)
        {
            var anchor = SelectedField;
            int a = anchor is null ? -1 : Fields.IndexOf(anchor), b = Fields.IndexOf(f);
            if (f.IsSelected || a < 0 || b < 0) { SelectOnly(f); return; }
            int lo = Math.Min(a, b), hi = Math.Max(a, b);
            for (int i = 0; i < Fields.Count; i++) Fields[i].IsSelected = i >= lo && i <= hi;
            _selectionOrder.Remove(anchor!);   // the anchor stays primary for the next Shift+click
            _selectionOrder.Add(anchor!);
            SyncPrimary();
            return;
        }
        SelectOnly(f);
    }

    /// <summary>Font, size, style and justification edits on the primary apply to every selected field.</summary>
    private void PrimaryPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FieldViewModel.DisplayName)) OnPropertyChanged(nameof(SelectionTitle));
        if (e.PropertyName == nameof(FieldViewModel.X)) OnPropertyChanged(nameof(EditX));
        if (e.PropertyName == nameof(FieldViewModel.Y)) OnPropertyChanged(nameof(EditY));
        if (e.PropertyName == nameof(FieldViewModel.WidthChars)) OnPropertyChanged(nameof(EditWidthChars));
        if (_propagating || sender is not FieldViewModel p || _selectionOrder.Count < 2) return;
        if (e.PropertyName is not (nameof(FieldViewModel.FontFamily) or nameof(FieldViewModel.FontSize)
                                or nameof(FieldViewModel.FontStyleName) or nameof(FieldViewModel.Justify))) return;
        _propagating = true;
        try
        {
            foreach (var f in _selectionOrder.Where(f => !ReferenceEquals(f, p)).ToList())
            {
                switch (e.PropertyName)
                {
                    case nameof(FieldViewModel.FontFamily): f.FontFamily = p.FontFamily; break;
                    case nameof(FieldViewModel.FontSize): f.FontSize = p.FontSize; break;
                    case nameof(FieldViewModel.FontStyleName):
                        if (f.AvailableStyles.Contains(p.FontStyleName)) f.FontStyleName = p.FontStyleName;
                        break;
                    case nameof(FieldViewModel.Justify): f.Justify = p.Justify; break;
                }
            }
        }
        finally { _propagating = false; }
    }

    /// <summary>Raised whenever anything the canvas draws may have changed.</summary>
    public event Action? CanvasChanged;
    private bool _loading;

    public TemplateDesignerViewModel(AppState state, ILabelRenderer renderer, StatusBar? status = null)
    {
        _state = state;
        Status = status ?? new StatusBar();
        _ = renderer; // renderer parity lives in LabelMetrics; kept for DI compatibility
        _state.TemplatesReloaded += () => OnPropertyChanged(nameof(Templates));
        _state.SettingsChanged += OnSettingsChanged;
        _loading = true;
        GridSizePt = Math.Clamp(_state.Settings.DesignerGridPt, 0, 10);
        SnapOn = _state.Settings.DesignerSnap;
        GuidesOn = _state.Settings.DesignerGuides;
        _loading = false;
        ClearEditor();
    }

    private void RaiseCanvasChanged()
    {
        if (!_loading) CanvasChanged?.Invoke();
    }

    /// <summary>A label size/DPI change re-clamps whatever is open, the same way a load does.</summary>
    private void OnSettingsChanged()
    {
        if (!_loading && Fields.Count > 0)
        {
            int pulled = 0;
            foreach (var f in Fields.ToList()) if (EnforceBounds(f)) pulled++;
            if (pulled > 0) ReportPulled(pulled);
        }
        RaiseCanvasChanged();
    }

    private LabelTemplate? _currentSelection;

    partial void OnSelectedTemplateChanged(LabelTemplate? value)
    {
        if (_suppressLoad) { _currentSelection = value; return; }
        if (value is null) { _currentSelection = null; return; }

        // A damaged template is listed in red so it does not look deleted; it cannot be opened.
        if (value.IsDamaged)
        {
            _suppressLoad = true;
            SelectedTemplate = _currentSelection;
            _suppressLoad = false;
            return;
        }

        if (IsDirty && !ConfirmDiscard())
        {
            var revert = _currentSelection;
            _suppressLoad = true;
            SelectedTemplate = revert;
            _suppressLoad = false;
            return;
        }
        _currentSelection = value;
        LoadEditor(value);
    }

    private bool ConfirmDiscard()
    {
        var what = _loadedName.Length > 0 ? $"“{_loadedName}”" : "the new template";
        return Views.QuillDialog.Confirm("Unsaved changes",
            $"Discard unsaved changes to {what}?", "Discard", "Keep editing");
    }

    private void MarkDirty()
    {
        if (!_loading) IsDirty = true;
    }

    // The name is not a field edit, so it marks the template unsaved without adding an undo step.
    partial void OnNameChanged(string value) => MarkDirty();

    // ---- Header commands ----

    [RelayCommand]
    private void New()
    {
        if (IsDirty && !ConfirmDiscard()) return;
        ClearEditor();
        Status.Show("New template");
    }

    /// <summary>Fields that hung past the label edge were moved in: red, the where and why as the tooltip.</summary>
    private void ReportPulled(int pulled) =>
        Status.ShowProblem("Error: fields outside label",
            $"{StatusBar.Count(pulled, "field")} {(pulled == 1 ? "was" : "were")} outside the {LabelWidthMm:0.#} × {LabelHeightMm:0.#} mm label and {(pulled == 1 ? "was" : "were")} pulled inside. Check the layout, then Save.");

    /// <summary>Overwrites (or renames) the loaded template; creates it when never saved.</summary>
    [RelayCommand]
    private void Save()
    {
        var name = Name.Trim();
        if (name.Length == 0) { Status.ShowProblem("Error: no template name", "Type a name in the Name box, then Save."); return; }
        if (!ValidateLayoutForSave()) return;

        // A DIFFERENT template already has this name: ask, never clobber silently. This used to be
        // a one-line refusal in the status bar, which the user missed; Layout then showed the old
        // template under that name and the new layout looked "missing fields" (2026-10-13).
        //
        // "Another template" and "this name" are judged by the FILE (review 2026-11-30): Windows
        // ignores letter case and "/" is stored as "_", so "brain" and "Brain" are one file.
        // A case-only rename is therefore a plain overwrite: deleting the "old" file afterwards
        // deleted the template that had just been saved.
        bool sameFileAsLoaded = _loadedName.Length > 0 && LocalFolderStorageProvider.SameFile(name, _loadedName);
        if (!sameFileAsLoaded && ClashingTemplate(name) is { } clash && !ConfirmReplace(clash)) return;

        var oldName = _loadedName;
        bool renamed = oldName.Length > 0 && !string.Equals(oldName, name, StringComparison.Ordinal);
        if (!_state.SaveTemplate(BuildTemplate(name))) return;
        bool oldFileGone = !renamed || sameFileAsLoaded || _state.DeleteTemplate(oldName);

        // The default template follows its new name; Layout would otherwise open on another one.
        if (renamed && _state.Settings.DefaultTemplateName == oldName)
        {
            var settings = _state.Settings.Clone();
            settings.DefaultTemplateName = name;
            _state.SaveSettings(settings);
        }
        // When the old file could not be removed, the storage warning stays in the status bar.
        FinishSave(name, oldFileGone ? $"Saved “{name}”" : null);
    }

    /// <summary>The name of a template other than the loaded one that is stored in the same file as <paramref name="name"/>.</summary>
    private string? ClashingTemplate(string name) =>
        Templates.FirstOrDefault(t => LocalFolderStorageProvider.SameFile(t.Name, name))?.Name;

    /// <summary>Creates a new template under the Name box's text; the loaded original stays.</summary>
    [RelayCommand]
    private void SaveAs()
    {
        var name = Name.Trim();
        if (name.Length == 0) { Status.ShowProblem("Error: no template name", "Type the new name in the Name box, then Save As."); return; }
        if (string.Equals(name, _loadedName, StringComparison.Ordinal))
        {
            Status.ShowProblem("Error: same name", "Save As creates a new template. Change the name first, or use Save.");
            return;
        }
        if (!ValidateLayoutForSave()) return;
        if (ClashingTemplate(name) is { } clash && !ConfirmReplace(clash)) return;
        if (!_state.SaveTemplate(BuildTemplate(name))) return;
        FinishSave(name, $"Saved “{name}”");
    }

    /// <summary>
    /// The name is taken by another template: a dialog offers to replace it (Cancel is the
    /// safe default). Declining keeps the editor as it is, unsaved, and says so.
    /// </summary>
    private bool ConfirmReplace(string name)
    {
        if (Views.QuillDialog.Confirm("Template name in use",
                $"A template named “{name}” already exists.\n\nReplace it with this layout? The old “{name}” is lost.",
                "Replace", "Cancel"))
            return true;
        Status.ShowProblem("Error: name in use", $"Not saved: “{name}” is taken. Change the name, or Save again and choose Replace.");
        return false;
    }

    private bool ValidateLayoutForSave()
    {
        if (HasLayoutProblems(out var problem))
        {
            Status.ShowProblem("Error: layout not saved", problem + " Fix it before saving.");
            return false;
        }
        return true;
    }

    private void FinishSave(string name, string? status)
    {
        _loadedName = name;
        IsDirty = false;
        _suppressLoad = true;
        SelectedTemplate = Templates.FirstOrDefault(t => t.Name == name);
        _currentSelection = SelectedTemplate;
        _suppressLoad = false;
        if (status is not null) Status.Show(status);
    }

    /// <summary>Deletes the loaded template (confirmed; default No). Fixes up the default template.</summary>
    [RelayCommand]
    private void Delete()
    {
        if (SelectedTemplate is null) return;
        var name = SelectedTemplate.Name;
        if (!Views.QuillDialog.Confirm("Delete template",
                $"Delete template “{name}”? This cannot be undone.", "Delete", "Cancel"))
            return;

        if (!_state.DeleteTemplate(name)) return;   // refused: the storage warning says why, nothing else changes
        if (_state.Settings.DefaultTemplateName == name)
        {
            // The default is left empty, not handed to whichever template happens to be first
            // (the user, 2026-12-01). Layout still opens on the first usable template.
            var settings = _state.Settings.Clone();
            settings.DefaultTemplateName = "";
            _state.SaveSettings(settings);
        }
        ClearEditor();
        Status.Show($"Deleted “{name}”");
    }

    /// <summary>Reverts unsaved edits, after asking: reloads the saved template, or clears a new one.</summary>
    [RelayCommand]
    private void Cancel()
    {
        if (!IsDirty) return;
        // Undo is reset by the revert, so a mis-click here could not be taken back (review 2026-11-30).
        if (!ConfirmDiscard()) return;
        if (_loadedName.Length > 0 && Templates.FirstOrDefault(t => t.Name == _loadedName) is { } saved)
        {
            LoadEditor(saved);
            Status.Show($"Reverted “{_loadedName}”", $"Unsaved edits dropped; “{_loadedName}” is as last saved.");
        }
        else
        {
            ClearEditor();
            Status.Show("New template discarded");
        }
    }

    // ---- Font size spin box (acts on the selected field) ----

    [RelayCommand] private void FontSizeUp() => StepFont(+FontStep);
    [RelayCommand] private void FontSizeDown() => StepFont(-FontStep);

    private void StepFont(double delta)
    {
        if (SelectedField is not { } f) return;
        f.FontSize = Math.Clamp(f.FontSize + delta, MinFontPt, MaxFontPt);
    }

    // ---- Geometry shared with the canvas ----

    public int Dpi => _state.Settings.Dpi;
    public double LabelWidthMm => _state.Settings.LabelWidthMm;
    public double LabelHeightMm => _state.Settings.LabelHeightMm;
    public double LabelPxW => LabelWidthMm * LabelMetrics.PxPerMm(Dpi);
    public double LabelPxH => LabelHeightMm * LabelMetrics.PxPerMm(Dpi);

    /// <summary>The field's box in label pixel space (position overridable for drag previews).</summary>
    public Rect BoxFor(FieldViewModel f, double? xOverride = null, double? yOverride = null, int? widthOverride = null)
    {
        return LabelMetrics.BoxRect(xOverride ?? f.X, yOverride ?? f.Y, widthOverride ?? f.WidthChars,
                                    LabelMetrics.MakeTypeface(f.FontFamily, f.FontStyleName), f.FontSize, Dpi);
    }

    /// <summary>Usable area of the label (inside the border), in points.</summary>
    public double UsableWPt => (LabelPxW - 2 * LabelMetrics.PadPx(Dpi)) / LabelMetrics.PtPx(Dpi);
    public double UsableHPt => (LabelPxH - 2 * LabelMetrics.PadPx(Dpi)) / LabelMetrics.PtPx(Dpi);

    // The grid starts at the usable area's top-left corner and runs to its far
    // edges (2026-09-11: centering left a gap at the left edge).
    private double SnapAxis(double valuePt) =>
        SnapOn && GridSizePt > 0 ? Math.Round(valuePt / GridSizePt) * GridSizePt : Math.Round(valuePt);

    public double SnapX(double xPt) => SnapAxis(xPt);
    public double SnapY(double yPt) => SnapAxis(yPt);

    // ---- Bounds: nothing may sit outside the printable area (2026-09-11) ----

    /// <summary>Largest width (chars, at most the requested) whose box still ends inside the label from xPt.</summary>
    public int FitChars(FieldViewModel f, double xPt, int chars)
    {
        // Box width is linear in chars, so the answer is a division, not a
        // countdown (a typed 80,000,000 used to measure text that many times).
        double pad = LabelMetrics.PadPx(Dpi);
        double left = pad + Math.Max(0, xPt) * LabelMetrics.PtPx(Dpi);
        double charPx = LabelMetrics.CharPx(LabelMetrics.MakeTypeface(f.FontFamily, f.FontStyleName), f.FontSize, Dpi);
        double room = LabelPxW - pad - left;
        int fits = charPx > 0 ? (int)Math.Floor((room + 0.01) / charPx) : 1;
        return Math.Clamp(Math.Min(chars, fits), 1, FieldViewModel.MaxWidthChars);
    }

    /// <summary>Pulls a field fully inside the label (typed values, label size changes). True if anything changed.</summary>
    public bool EnforceBounds(FieldViewModel f)
    {
        bool changed = false;
        int chars = FitChars(f, f.X, f.WidthChars);   // capped where the box is; it never slides left
        if (chars != f.WidthChars) { f.WidthChars = chars; changed = true; }
        var (x, y) = ClampPosition(f, f.X, f.Y);
        if (x != f.X) { f.X = x; changed = true; }
        if (y != f.Y) { f.Y = y; changed = true; }
        return changed;
    }

    // ---- Group moves (multi-select) ----

    /// <summary>Limits a group delta (points) so every field in the group stays on the label.</summary>
    public (double Dx, double Dy) ClampGroupDelta(IReadOnlyList<FieldViewModel> group, double dx, double dy)
    {
        foreach (var f in group)
        {
            var (maxX, maxY) = ClampPosition(f, double.MaxValue, double.MaxValue);
            dx = Math.Clamp(dx, -f.X, Math.Max(-f.X, maxX - f.X));
            dy = Math.Clamp(dy, -f.Y, Math.Max(-f.Y, maxY - f.Y));
        }
        return (dx, dy);
    }

    public bool GroupOverlaps(IReadOnlyList<FieldViewModel> group, double dx, double dy)
    {
        var moved = group.Select(f => BoxFor(f, f.X + dx, f.Y + dy)).ToList();
        foreach (var other in Fields)
        {
            if (group.Contains(other)) continue;
            var ob = BoxFor(other);
            if (moved.Any(m => BoxesOverlap(m, ob))) return true;
        }
        return false;
    }

    public bool TryMoveGroup(IReadOnlyList<FieldViewModel> group, double dx, double dy)
    {
        (dx, dy) = ClampGroupDelta(group, dx, dy);
        if (dx == 0 && dy == 0) return false;
        if (GroupOverlaps(group, dx, dy))
        {
            Status.ShowProblem("Error: fields overlap", "Fields may touch but never overlap. Move it somewhere clear.");
            return false;
        }
        // X + dx can come back as 24.000000000000004, which would be saved and put the
        // field after a row-mate at exactly 24 in reading order. Rounding at 1e-9 pt
        // removes that noise without moving anything (the group stays rigid, and a
        // delta clamped to the label's edge still lands exactly on it).
        Apply(() =>
        {
            foreach (var f in group.ToList())
                (f.X, f.Y) = ClampPosition(f, Math.Round(f.X + dx, 9), Math.Round(f.Y + dy, 9));
        });
        return true;
    }

    /// <summary>
    /// Runs already-validated geometry edits without the per-property bounds pass,
    /// so a resize's X and width land together (the interim state used to be
    /// clamped against the OLD width and could shift the box — review 2026-09-11).
    /// </summary>
    private void Apply(Action edits)
    {
        bool was = _enforcing;
        _enforcing = true;
        try { edits(); }
        finally { _enforcing = was; }
    }

    /// <summary>One nudge/arrow step, in points.</summary>
    public double StepPt => GridSizePt > 0 ? GridSizePt : 1;

    /// <summary>
    /// The one overlap rule (label px). Boxes that merely touch — which is exactly where
    /// an edge-to-edge guide snap lands them — do not overlap; Rect.IntersectsWith
    /// counts a shared edge, so it refused every flush placement.
    /// </summary>
    public bool BoxesOverlap(Rect a, Rect b)
    {
        // Slack = one stored position step (positions are kept to 0.01 pt), in label px,
        // so the rule means the same physical thing at any DPI.
        double eps = 0.01 * LabelMetrics.PtPx(Dpi);
        a.Intersect(b);
        return !a.IsEmpty && a.Width > eps && a.Height > eps;
    }

    public bool OverlapsAnother(FieldViewModel f, double x, double y, int? widthOverride = null)
    {
        var candidate = BoxFor(f, x, y, widthOverride);
        foreach (var other in Fields)
        {
            if (ReferenceEquals(other, f)) continue;
            if (BoxesOverlap(candidate, BoxFor(other))) return true;
        }
        return false;
    }

    /// <summary>Clamps a box position so it stays fully on the label. Returns (x, y) in points.</summary>
    public (double X, double Y) ClampPosition(FieldViewModel f, double xPt, double yPt, int? widthOverride = null)
    {
        double pad = LabelMetrics.PadPx(Dpi);
        double pt = LabelMetrics.PtPx(Dpi);
        var box = BoxFor(f, 0, 0, widthOverride);
        double maxX = Math.Max(0, (LabelPxW - 2 * pad - box.Width) / pt);
        double maxY = Math.Max(0, (LabelPxH - 2 * pad - box.Height) / pt);
        return (Math.Clamp(xPt, 0, maxX), Math.Clamp(yPt, 0, maxY));
    }

    // ---- Alignment guides (2026-09-17). While the canvas drags, an edge or center of
    // the moving box that comes within AlignTolerancePt of a target snaps onto it
    // and a guide line is drawn there. Targets: every stationary field's edges and
    // centers, plus the printable area's edges and center lines. All in points,
    // measured from the printable area's top-left corner.
    private const double AlignTolerancePt = 2;
    private const double GuideEpsPt = 0.05;         // "lined up" after a snap
    private const int AlignCandidates = 5;          // nearest targets tried per axis before falling back to the grid
    private const double ResizeGuideEpsPt = 0.25;   // resizes step in whole chars: line only, ~1 px at 300 dpi

    /// <summary>A field's box in points from the printable area's top-left corner.</summary>
    public Rect BoxPt(FieldViewModel f)
    {
        double pad = LabelMetrics.PadPx(Dpi), pt = LabelMetrics.PtPx(Dpi);
        var b = BoxFor(f);
        return new Rect((b.X - pad) / pt, (b.Y - pad) / pt, b.Width / pt, b.Height / pt);
    }

    /// <summary>
    /// Everything alignment needs that cannot change while a drag is in flight: the
    /// targets, and the moving boxes where they started. Built once per drag
    /// (BeginAlign) — every box costs a typeface lookup and two text measurements,
    /// far too much to repeat on each mouse move.
    /// </summary>
    public sealed record AlignContext(IReadOnlyList<double> TargetXs, IReadOnlyList<double> TargetYs,
                                      IReadOnlyList<Rect> MovingRects);

    /// <summary>
    /// Starts alignment for a move; null with guides off. The moving lines are the
    /// group's outer box, plus the grabbed field's own box when several fields move together.
    /// </summary>
    public AlignContext? BeginAlign(IReadOnlyCollection<FieldViewModel> moving, FieldViewModel grabbed)
    {
        if (!GuidesOn) return null;
        var (xs, ys) = AlignTargets(moving);
        var outer = Rect.Empty;
        foreach (var f in moving) outer.Union(BoxPt(f));
        var rects = new List<Rect> { outer };
        if (moving.Count > 1) rects.Add(BoxPt(grabbed));
        return new AlignContext(xs, ys, rects);
    }

    private (List<double> Xs, List<double> Ys) AlignTargets(IReadOnlyCollection<FieldViewModel> moving)
    {
        var xs = new List<double> { 0, UsableWPt / 2, UsableWPt };
        var ys = new List<double> { 0, UsableHPt / 2, UsableHPt };
        foreach (var other in Fields)
        {
            if (moving.Contains(other)) continue;
            var r = BoxPt(other);
            AddLines(r, 0, 0, xs, ys);
        }
        return (xs.Distinct().ToList(), ys.Distinct().ToList());
    }

    /// <summary>A box's alignable lines: both edges and the center, per axis.</summary>
    private static void AddLines(Rect r, double dx, double dy, List<double> xs, List<double> ys)
    {
        xs.Add(r.Left + dx); xs.Add(r.Left + r.Width / 2 + dx); xs.Add(r.Right + dx);
        ys.Add(r.Top + dy); ys.Add(r.Top + r.Height / 2 + dy); ys.Add(r.Bottom + dy);
    }

    /// <summary>The moving boxes' alignable lines at a delta.</summary>
    private static (List<double> Xs, List<double> Ys) MovingEdges(AlignContext ctx, double dx, double dy)
    {
        var xs = new List<double>();
        var ys = new List<double>();
        foreach (var r in ctx.MovingRects)
        {
            AddLines(r, dx, dy, xs, ys);
        }
        return (xs, ys);
    }

    /// <summary>Every pull (target − edge) within tolerance, nearest first.</summary>
    private static List<double> Pulls(List<double> edges, IReadOnlyList<double> targets)
    {
        var pulls = new List<double>();
        foreach (var e in edges)
            foreach (var t in targets)
                if (Math.Abs(t - e) <= AlignTolerancePt) pulls.Add(t - e);
        return pulls.OrderBy(Math.Abs).ToList();
    }

    /// <summary>
    /// A drag's delta (points) with alignment applied: per axis, the raw pointer delta
    /// pulled onto the nearest target when one is in reach — alignment beats the grid —
    /// else the grid-snapped delta. With guides off (no context) this is just the snapped delta.
    /// When the nearest alignment would be refused (<paramref name="legal"/> says it
    /// overlaps), the next-nearest targets and then the grid are tried, so a guide never
    /// drags a box into a spot it cannot be dropped while a legal one is in reach
    /// (e.g. the flush position right next to it).
    /// </summary>
    public (double Dx, double Dy) AlignDelta(AlignContext? ctx, double rawDx, double rawDy, double snapDx, double snapDy,
                                             Func<double, double, bool> legal)
    {
        if (ctx is null) return (snapDx, snapDy);
        var (ex, ey) = MovingEdges(ctx, rawDx, rawDy);
        // Options per axis, best first; the grid-snapped delta is always the last resort.
        var xs = Pulls(ex, ctx.TargetXs).Take(AlignCandidates).Select(p => rawDx + p).Append(snapDx).Distinct().ToList();
        var ys = Pulls(ey, ctx.TargetYs).Take(AlignCandidates).Select(p => rawDy + p).Append(snapDy).Distinct().ToList();
        if (legal(xs[0], ys[0])) return (xs[0], ys[0]);
        for (int rank = 1; rank <= xs.Count + ys.Count - 2; rank++)
            for (int i = Math.Max(0, rank - ys.Count + 1); i <= Math.Min(rank, xs.Count - 1); i++)
                if (legal(xs[i], ys[rank - i])) return (xs[i], ys[rank - i]);
        return (xs[0], ys[0]);   // nothing legal in reach: show the nearest, outlined red
    }

    /// <summary>Guide lines for a move at its final delta: every target a moving line sits on.</summary>
    public List<(bool Vertical, double Pt)> MoveGuides(AlignContext? ctx, double dx, double dy)
    {
        var guides = new List<(bool, double)>();
        if (ctx is null) return guides;
        var (ex, ey) = MovingEdges(ctx, dx, dy);
        foreach (var t in ctx.TargetXs) if (ex.Any(e => Math.Abs(e - t) <= GuideEpsPt)) guides.Add((true, t));
        foreach (var t in ctx.TargetYs) if (ey.Any(e => Math.Abs(e - t) <= GuideEpsPt)) guides.Add((false, t));
        return guides;
    }

    /// <summary>Guide lines for an edge resize: shown when the dragged edge lines up (no snap — widths are whole chars).</summary>
    public List<(bool Vertical, double Pt)> ResizeGuides(AlignContext? ctx, double edgePt)
    {
        var guides = new List<(bool, double)>();
        if (ctx is null) return guides;
        foreach (var t in ctx.TargetXs) if (Math.Abs(edgePt - t) <= ResizeGuideEpsPt) guides.Add((true, t));
        return guides;
    }

    /// <summary>
    /// Attempts to move a field's box (positions in points). Snaps per the grid
    /// settings, clamps to the label, and refuses overlaps. Returns false on refusal.
    /// (Canvas drags arrive already snapped / aligned and commit through TryMoveGroup.)
    /// </summary>
    public bool TryMove(FieldViewModel f, double xPt, double yPt)
    {
        xPt = SnapX(xPt);
        yPt = SnapY(yPt);
        (xPt, yPt) = ClampPosition(f, xPt, yPt);
        if (OverlapsAnother(f, xPt, yPt))
        {
            Status.ShowProblem("Error: fields overlap", "Fields may touch but never overlap. Move it somewhere clear.");
            return false;
        }
        Apply(() => { f.X = xPt; f.Y = yPt; });
        return true;
    }

    /// <summary>
    /// Applies an edge-resize: new left position (points) and width (chars) together,
    /// so the untouched edge stays put. Refuses overlaps.
    /// </summary>
    public bool TryResize(FieldViewModel f, double xPt, int chars)
    {
        chars = FitChars(f, xPt, chars);
        var (cx, cy) = ClampPosition(f, xPt, f.Y, chars);
        if (OverlapsAnother(f, cx, cy, chars))
        {
            Status.ShowProblem("Error: fields overlap", "That width would run into another field. Move one of them first.");
            return false;
        }
        Apply(() => { f.X = cx; f.Y = cy; f.WidthChars = chars; });
        return true;
    }

    private bool TrySetWidth(FieldViewModel f, int chars)
    {
        chars = FitChars(f, f.X, chars);   // grows only as far as the label edge; the box stays put
        var (cx, cy) = ClampPosition(f, f.X, f.Y, chars);
        if (OverlapsAnother(f, cx, cy, chars))
        {
            Status.ShowProblem("Error: fields overlap", "That width would run into another field. Move one of them first.");
            return false;
        }
        Apply(() => { f.X = cx; f.Y = cy; f.WidthChars = chars; });
        return true;
    }

    /// <summary>True when any box overlaps another or hangs off the label — blocks saving.</summary>
    public bool HasLayoutProblems(out string problem)
    {
        var labelRect = new Rect(0, 0, LabelPxW, LabelPxH);
        var boxes = Fields.Select(f => (Field: f, Box: BoxFor(f))).ToList();
        foreach (var (field, box) in boxes)
        {
            if (!labelRect.Contains(box))
            {
                problem = $"“{field.DisplayName}” extends past the label edge.";
                return true;
            }
        }
        for (int i = 0; i < boxes.Count; i++)
            for (int j = i + 1; j < boxes.Count; j++)
                if (BoxesOverlap(boxes[i].Box, boxes[j].Box))
                {
                    problem = $"“{boxes[i].Field.DisplayName}” and “{boxes[j].Field.DisplayName}” overlap.";
                    return true;
                }
        problem = "";
        return false;
    }

    /// <summary>Keeps the list in reading order: top to bottom, then left to right.</summary>
    private void ResortFields()
    {
        var sorted = Fields.OrderBy(f => f.Y).ThenBy(f => f.X).ToList();
        for (int target = 0; target < sorted.Count; target++)
        {
            int current = Fields.IndexOf(sorted[target]);
            if (current != target) Fields.Move(current, target);
        }
    }

    private bool _enforcing;

    private void OnFieldEdited(FieldViewModel f)
    {
        // Typed X / Y / width can't leave the printable area either.
        if (!_enforcing && !_loading)
        {
            _enforcing = true;
            try { EnforceBounds(f); }
            finally { _enforcing = false; }
        }
        MarkDirty();
        if (!_loading) ResortFields();   // LoadEditor sorts once, after its own pass
        NoteEdit();
        RaiseCanvasChanged();
    }

    private void Attach(FieldViewModel f)
    {
        f.Changed += OnFieldEdited;
        f.SelectionChanged += OnFieldSelectionChanged;
    }

    private void Detach(FieldViewModel f)
    {
        f.Changed -= OnFieldEdited;
        f.SelectionChanged -= OnFieldSelectionChanged;
    }

    // ---- Add / remove / adjust ----

    [RelayCommand]
    private void Add()
    {
        var f = new FieldViewModel();

        // New fields inherit the typography of the selected (else last) field,
        // so a label designed in one font stays consistent (decision 2026-09-02).
        if ((SelectedField ?? Fields.LastOrDefault()) is { } source)
        {
            f.FontFamily = source.FontFamily;
            f.FontSize = source.FontSize;
            f.FontStyleName = source.FontStyleName;
        }

        if (IsCustomSelected)
        {
            // Placed immediately as "Custom"/"Custom"; the Field Name (Layout
            // caption) and default text are edited afterwards in the property
            // panel (decisions 2026-09-02, 2026-09-11).
            f.Kind = RowItemKind.Literal;
            f.CustomName = "Custom";
            f.Literal = "Custom";
            f.DefaultText = "Custom";
            f.WidthChars = 6;
        }
        else
        {
            f.Kind = RowItemKind.Field;
            f.Field = AddFieldMap[AddIndex];
            // Default text starts as the field's name (it prefills Layout, 2026-09-11).
            (f.DefaultText, f.WidthChars) = f.Field switch
            {
                FieldRef.Lab => ("Lab", 10),
                FieldRef.Experiment => ("Experiment", 10),
                FieldRef.Initials => ("INT", 3),
                FieldRef.AnimalId => ("Animal ID", 6),
                FieldRef.Date => (f.DateFormat.ToUpperInvariant(), 8),
                FieldRef.SlideNumber => ("001", 3),
                _ => ("A", 1),
            };
        }

        // Placed top to bottom, left to right: first free spot scanning down.
        var probe = ClampPosition(f, double.MaxValue, double.MaxValue);
        double maxX = probe.X, maxY = probe.Y, step = StepPt;
        (double X, double Y)? placed = null;
        for (double y = 0; y <= maxY + 1e-9 && placed is null; y += step)
            for (double x = 0; x <= maxX + 1e-9; x += step)
                if (!OverlapsAnother(f, x, y)) { placed = (x, y); break; }
        if (placed is null)
        {
            Status.ShowProblem("Error: no room on the label", "No free spot for this field. Shrink or remove another field first.");
            return;
        }

        (f.X, f.Y) = placed.Value;
        Attach(f);
        Fields.Add(f);
        ResortFields();
        SelectOnly(f);
        MarkDirty();
        NoteEdit();
        Status.Clear();
        RaiseCanvasChanged();
    }

    /// <summary>The ✕ on a row: removes that field, or the whole selection when the row is part of one.</summary>
    [RelayCommand]
    private void RemoveField(FieldViewModel? f)
    {
        if (f is null) return;
        if (f.IsSelected && _selectionOrder.Count > 1) { RemoveSelected(); return; }
        RemoveOne(f);
        MarkDirty();
        NoteEdit();
        RaiseCanvasChanged();
    }

    /// <summary>Delete key: removes every selected field (asks first when more than one).</summary>
    [RelayCommand]
    private void RemoveSelected()
    {
        var doomed = _selectionOrder.ToList();
        if (doomed.Count == 0) return;
        if (doomed.Count > 1 && !Views.QuillDialog.Confirm("Remove fields",
                $"Remove the {doomed.Count} selected fields?", "Remove", "Cancel"))
            return;
        foreach (var f in doomed) RemoveOne(f);
        MarkDirty();
        NoteEdit();
        RaiseCanvasChanged();
    }

    private void RemoveOne(FieldViewModel f)
    {
        f.IsSelected = false;
        Detach(f);
        Fields.Remove(f);
    }

    // Property-editor spinners: position steps by one grid cell (1 pt with no grid),
    // width in characters, justification of the text inside the box.
    // Public because the canvas's arrow keys use it too (one grid step, Shift = 1 pt).
    // snap:false moves by exactly dx/dy — a 1 pt step must not be pulled back onto the grid.
    public void Nudge(double dx, double dy, bool snap = true)
    {
        if (SelectedField is not { } f) return;
        if (_selectionOrder.Count > 1) TryMoveGroup(_selectionOrder, dx, dy);
        else if (snap) TryMove(f, f.X + dx, f.Y + dy);
        else TryMoveGroup(new[] { f }, dx, dy);   // clamps and refuses overlaps, never snaps
    }
    [RelayCommand] private void NudgeUp() => Nudge(0, -StepPt);
    [RelayCommand] private void NudgeDown() => Nudge(0, StepPt);
    [RelayCommand] private void NudgeLeft() => Nudge(-StepPt, 0);
    [RelayCommand] private void NudgeRight() => Nudge(StepPt, 0);
    [RelayCommand] private void WidthUp() { if (SelectedField is { } f) TrySetWidth(f, f.WidthChars + 1); }
    [RelayCommand] private void WidthDown() { if (SelectedField is { } f) TrySetWidth(f, f.WidthChars - 1); }
    [RelayCommand] private void JustifyLeft() { if (SelectedField is { } f) f.Justify = RowAlignment.Left; }
    [RelayCommand] private void JustifyCenter() { if (SelectedField is { } f) f.Justify = RowAlignment.Center; }
    [RelayCommand] private void JustifyRight() { if (SelectedField is { } f) f.Justify = RowAlignment.Right; }

    // ---- Undo / redo (the user, 2026-11-15) ----
    //
    // A step is the whole field list as it stood (the same models Save writes), so every kind
    // of edit is covered by one mechanism: move, resize, font, text, add, remove. Edits are
    // gathered into a step once they have stopped for a moment, so a drag, a held arrow key
    // or a typed word is one step, not one per pixel or letter. Loading a template, New and
    // Cancel start a fresh history; the template name is not part of it.

    private static readonly System.Text.Json.JsonSerializerOptions UndoJson = new();
    private const int MaxUndoSteps = 100;
    private readonly List<string> _undo = new();
    private readonly List<string> _redo = new();
    private string _undoBaseline = "[]";
    private bool _restoring;
    private System.Windows.Threading.DispatcherTimer? _undoTimer;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UndoCommand))]
    private bool canUndo;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RedoCommand))]
    private bool canRedo;

    private string UndoSnapshot() =>
        System.Text.Json.JsonSerializer.Serialize(Fields.Select(f => f.ToModel()).ToList(), UndoJson);

    /// <summary>Called after every edit: the step is taken once edits pause for 400 ms.</summary>
    private void NoteEdit()
    {
        if (_loading || _restoring) return;
        CanUndo = true;   // the pending edit itself can be undone
        _undoTimer ??= MakeUndoTimer();
        _undoTimer.Stop();
        _undoTimer.Start();
    }

    private System.Windows.Threading.DispatcherTimer MakeUndoTimer()
    {
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        timer.Tick += (_, _) => CommitUndoPoint();
        return timer;
    }

    /// <summary>
    /// Closes the step in progress: when the fields differ from the last recorded state,
    /// that state becomes an undo step. Undo and Redo call it first; the harness calls it
    /// in place of waiting for the pause.
    /// </summary>
    public void CommitUndoPoint()
    {
        _undoTimer?.Stop();
        if (_loading || _restoring) return;
        var now = UndoSnapshot();
        if (now != _undoBaseline)
        {
            _undo.Add(_undoBaseline);
            if (_undo.Count > MaxUndoSteps) _undo.RemoveAt(0);
            _redo.Clear();
            _undoBaseline = now;
        }
        CanUndo = _undo.Count > 0;
        CanRedo = _redo.Count > 0;
    }

    /// <summary>A load, New or Cancel: what is on the canvas now is the starting point.</summary>
    private void ResetUndo()
    {
        _undoTimer?.Stop();
        _undo.Clear();
        _redo.Clear();
        _undoBaseline = UndoSnapshot();
        CanUndo = CanRedo = false;
    }

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo()
    {
        CommitUndoPoint();
        if (_undo.Count == 0) return;
        _redo.Add(_undoBaseline);
        RestoreFields(Pop(_undo));
        Status.Show("Undone");
    }

    [RelayCommand(CanExecute = nameof(CanRedo))]
    private void Redo()
    {
        CommitUndoPoint();   // an edit made since the undo has already cleared the redo steps
        if (_redo.Count == 0) return;
        _undo.Add(_undoBaseline);
        RestoreFields(Pop(_redo));
        Status.Show("Redone");
    }

    private static string Pop(List<string> stack)
    {
        var top = stack[^1];
        stack.RemoveAt(stack.Count - 1);
        return top;
    }

    /// <summary>Rebuilds the field list from a recorded step. The selection is dropped.</summary>
    private void RestoreFields(string snapshot)
    {
        var models = System.Text.Json.JsonSerializer.Deserialize<List<TemplateField>>(snapshot, UndoJson) ?? new();
        _restoring = true;
        _loading = true;
        try
        {
            foreach (var f in Fields) { f.IsSelected = false; Detach(f); }
            Fields.Clear();
            _selectionOrder.Clear();
            foreach (var model in models)
            {
                var vm = FieldViewModel.FromModel(model);
                Attach(vm);
                Fields.Add(vm);
            }
            SelectedField = null;
        }
        finally
        {
            _loading = false;
            _restoring = false;
        }
        _undoBaseline = snapshot;
        IsDirty = true;
        CanUndo = _undo.Count > 0;
        CanRedo = _redo.Count > 0;
        CanvasChanged?.Invoke();
    }

    // ---- Editor load/build ----

    /// <summary>Empties the designer for a fresh, unsaved template.</summary>
    private void ClearEditor()
    {
        _loading = true;
        try
        {
            _loadedName = "";
            Name = "";
            _suppressLoad = true;
            SelectedTemplate = null;
            _currentSelection = null;
            _suppressLoad = false;
            foreach (var f in Fields) { f.IsSelected = false; Detach(f); }
            Fields.Clear();
            _selectionOrder.Clear();
            SelectedField = null;
            IsDirty = false;
        }
        finally
        {
            _loading = false;
        }
        ResetUndo();
        CanvasChanged?.Invoke();
    }

    private void LoadEditor(LabelTemplate t)
    {
        _loading = true;
        try
        {
            _loadedName = t.Name;
            Name = t.Name;
            foreach (var f in Fields) { f.IsSelected = false; Detach(f); }
            Fields.Clear();
            _selectionOrder.Clear();
            foreach (var field in t.Fields.OrderBy(f => f.Y).ThenBy(f => f.X))
            {
                var vm = FieldViewModel.FromModel(field);
                Attach(vm);
                Fields.Add(vm);
            }
            // A template saved for a larger label may hang past the edge now:
            // pull those fields inside and leave the template dirty so it is
            // saved back (or Cancel reverts).
            int pulled = 0;
            foreach (var vm in Fields.ToList()) if (EnforceBounds(vm)) pulled++;   // snapshot: pulling can change reading order
            ResortFields();
            SelectedField = null;
            IsDirty = pulled > 0;
            if (pulled > 0) ReportPulled(pulled);
            else Status.Show($"Opened “{t.Name}”");
        }
        finally
        {
            _loading = false;
        }
        ResetUndo();
        CanvasChanged?.Invoke();
    }

    private LabelTemplate BuildTemplate(string name) => new()
    {
        Name = name,
        Fields = Fields.Select(f => f.ToModel()).ToList(),
    };
}
