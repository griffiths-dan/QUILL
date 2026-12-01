namespace Quill.Core.Models;

/// <summary>
/// One text box placed on the label canvas. X/Y locate the box's top-left corner
/// in POINTS from the label's usable area (inside the 4 pt border) — physical, so
/// designer grid/snap changes never move placed fields (decision 2026-09-02).
/// WidthChars sizes the box in multiples of the digit zero's width; Justify
/// aligns the value INSIDE the box. DefaultText is what the designer canvas
/// displays for the field AND what prefills its box on the Layout tab (decision
/// 2026-09-11) — for session fields it defaults to the field's name; Date and the
/// two counters ignore it and are always entered on Layout. For Custom fields
/// CustomName is the caption shown on Layout and DefaultText/Literal is the
/// text that prints unless changed there.
/// </summary>
public sealed class TemplateField
{
    public RowItemKind Kind { get; set; } = RowItemKind.Field;
    public FieldRef Field { get; set; } = FieldRef.AnimalId;
    public string Literal { get; set; } = "";
    /// <summary>Layout caption for a Custom field (Kind==Literal); empty in older files means "Custom".</summary>
    public string CustomName { get; set; } = "";
    /// <summary>.NET date format string, used only when Kind==Field and Field==Date.</summary>
    public string DateFormat { get; set; } = "MM/dd/yy";
    public RowAlignment Justify { get; set; } = RowAlignment.Left;
    public double X { get; set; }
    public double Y { get; set; }
    public int WidthChars { get; set; } = 8;
    public string DefaultText { get; set; } = "";

    // Per-field typography (moved from template level 2026-09-02).
    public string FontFamily { get; set; } = "Segoe UI";
    public double FontSize { get; set; } = 8;
    /// <summary>Face name from the family's available styles, e.g. "Regular", "Bold", "Italic".</summary>
    public string FontStyleName { get; set; } = "Regular";

    public TemplateField Clone() => (TemplateField)MemberwiseClone();
}

/// <summary>
/// A saved label layout: the placed field boxes, each with its own typography.
/// Templates carry no session/counter defaults (dropped 2026-09-01) — the Print
/// screen owns those per batch.
/// </summary>
public sealed class LabelTemplate
{
    public string Name { get; set; } = "";

    public List<TemplateField> Fields { get; set; } = new();

    /// <summary>
    /// Set only for a template file that could not be read: why. Such a template is listed
    /// under its file name, in red, with this text as its tooltip, and cannot be picked (the
    /// user, 2026-12-01: a damaged template must not just vanish from the lists). Never saved.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? LoadError { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsDamaged => LoadError is not null;

    /// <summary>False for a damaged template: the lists bind their rows' IsEnabled to this.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsUsable => LoadError is null;

    // Shown by the template ComboBoxes (the custom dark ComboBox template bypasses DisplayMemberPath)
    public override string ToString() => Name;

    public LabelTemplate Clone() => new()
    {
        Name = Name,
        Fields = Fields.Select(f => f.Clone()).ToList(),
    };
}
