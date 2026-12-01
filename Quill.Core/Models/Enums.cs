namespace Quill.Core.Models;

/// <summary>Session/counter fields a template row item can reference.</summary>
public enum FieldRef
{
    Lab,
    Experiment,
    Initials,
    AnimalId,
    Date,
    SlideNumber,
    SlideLetter,
}

public enum CounterMode
{
    Continuous,
    Set,
}

public enum RowItemKind
{
    Field,
    Literal,
}

public enum RowAlignment
{
    Left,
    Center,
    Right,
}
