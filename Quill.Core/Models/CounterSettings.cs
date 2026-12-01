namespace Quill.Core.Models;

/// <summary>
/// Inputs for slide counter generation. Continuous mode uses StartNumber/SlideCount;
/// Set mode uses SlidesPerSet/NumberOfSets/StartSetNumber/StartLetter.
/// </summary>
public sealed class CounterSettings
{
    public const int MaxSlideNumber = 999;

    public CounterMode Mode { get; set; } = CounterMode.Continuous;

    // Continuous
    public int StartNumber { get; set; } = 1;
    public int SlideCount { get; set; } = 1;

    // Set
    public int SlidesPerSet { get; set; } = 8;
    public int NumberOfSets { get; set; } = 1;
    public int StartSetNumber { get; set; } = 1;
    public char StartLetter { get; set; } = 'A';

    public CounterSettings Clone() => (CounterSettings)MemberwiseClone();
}

/// <summary>One slide's counter value. Letter is null in Continuous mode.</summary>
public readonly record struct SlideCounter(int Number, char? Letter)
{
    public override string ToString() => Letter is null ? Number.ToString() : $"{Number}{Letter}";
}
