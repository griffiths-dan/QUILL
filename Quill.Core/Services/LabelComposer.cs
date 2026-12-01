using System.Globalization;
using Quill.Core.Models;

namespace Quill.Core.Services;

public static class LabelComposer
{
    /// <summary>Substitutes session and counter values into a template's placed fields.</summary>
    public static ResolvedLabel Resolve(LabelTemplate template, SessionInfo session, SlideCounter counter)
    {
        return new ResolvedLabel
        {
            Fields = template.Fields
                .Select(f => new ResolvedField(ResolveItem(f, session, counter), f.Justify, f.X, f.Y,
                                               f.WidthChars, f.FontFamily, f.FontSize, f.FontStyleName))
                .ToList(),
            Counter = counter,
        };
    }

    public static string ResolveItem(TemplateField item, SessionInfo session, SlideCounter counter)
    {
        if (item.Kind == RowItemKind.Literal)
            return item.Literal;

        return item.Field switch
        {
            FieldRef.Date => FormatDate(session.Date, item.DateFormat),
            // Zero-padded to three digits, matching the designer's 001 placeholder
            FieldRef.SlideNumber => counter.Number.ToString("000", CultureInfo.InvariantCulture),
            FieldRef.SlideLetter => counter.Letter?.ToString() ?? "",
            _ => session.GetField(item.Field),
        };
    }

    private static string FormatDate(DateTime date, string format)
    {
        if (string.IsNullOrWhiteSpace(format)) format = "MM/dd/yy";
        try
        {
            return date.ToString(format, CultureInfo.InvariantCulture);
        }
        catch (FormatException)
        {
            return date.ToString("MM/dd/yy", CultureInfo.InvariantCulture);
        }
    }
}
