using Quill.Core.Models;

namespace Quill.Core.Services;

public static class CounterGenerator
{
    /// <summary>Returns human-readable validation errors; empty list means the settings are valid.</summary>
    public static IReadOnlyList<string> Validate(CounterSettings s)
    {
        var errors = new List<string>();
        if (s.Mode == CounterMode.Continuous)
        {
            if (s.StartNumber < 1 || s.StartNumber > CounterSettings.MaxSlideNumber)
                errors.Add($"Start Number must be 1–{CounterSettings.MaxSlideNumber}.");
            if (s.SlideCount < 1)
                errors.Add("Slide Count must be at least 1.");
            else if (s.StartNumber >= 1 && s.StartNumber + s.SlideCount - 1 > CounterSettings.MaxSlideNumber)
                errors.Add($"Slide numbers would exceed {CounterSettings.MaxSlideNumber} (last would be {s.StartNumber + s.SlideCount - 1}).");
        }
        else
        {
            if (s.SlidesPerSet < 1 || s.SlidesPerSet > 26)
                errors.Add("Slides per Set must be 1–26.");
            if (s.NumberOfSets < 1)
                errors.Add("Number of Sets must be at least 1.");
            if (s.StartSetNumber < 1 || s.StartSetNumber > CounterSettings.MaxSlideNumber)
                errors.Add($"Start Set Number must be 1–{CounterSettings.MaxSlideNumber}.");
            else if (s.NumberOfSets >= 1 && s.StartSetNumber + s.NumberOfSets - 1 > CounterSettings.MaxSlideNumber)
                errors.Add($"Set numbers would exceed {CounterSettings.MaxSlideNumber} (last would be {s.StartSetNumber + s.NumberOfSets - 1}).");
            if (s.StartLetter is < 'A' or > 'Z')
                errors.Add("Start Letter must be A–Z.");
        }
        return errors;
    }

    public static int TotalSlides(CounterSettings s) =>
        s.Mode == CounterMode.Continuous ? Math.Max(0, s.SlideCount) : Math.Max(0, s.SlidesPerSet * s.NumberOfSets);

    /// <summary>
    /// Generates the counter value for every slide in order.
    /// Continuous: number increments per slide, no letter.
    /// Set: letter cycles within a set (wrapping past Z), number increments when a set completes.
    /// </summary>
    public static IReadOnlyList<SlideCounter> Generate(CounterSettings s)
    {
        var errors = Validate(s);
        if (errors.Count > 0)
            throw new ArgumentException("Invalid counter settings: " + string.Join(" ", errors));

        var result = new List<SlideCounter>(TotalSlides(s));
        if (s.Mode == CounterMode.Continuous)
        {
            for (int i = 0; i < s.SlideCount; i++)
                result.Add(new SlideCounter(s.StartNumber + i, null));
        }
        else
        {
            for (int set = 0; set < s.NumberOfSets; set++)
            {
                int number = s.StartSetNumber + set;
                for (int k = 0; k < s.SlidesPerSet; k++)
                {
                    char letter = (char)('A' + (s.StartLetter - 'A' + k) % 26);
                    result.Add(new SlideCounter(number, letter));
                }
            }
        }
        return result;
    }
}
