using Quill.Core.Models;
using Quill.Core.Services;
using Xunit;

namespace Quill.Tests;

public class LabelComposerTests
{
    private static LabelTemplate CanvasTemplate() => new()
    {
        Name = "T",
        Fields =
        {
            new TemplateField { Kind = RowItemKind.Field, Field = FieldRef.AnimalId, Justify = RowAlignment.Left, Y = 0 },
            new TemplateField { Kind = RowItemKind.Literal, Literal = "§", Justify = RowAlignment.Right, Y = 0 },
            new TemplateField { Kind = RowItemKind.Field, Field = FieldRef.SlideNumber, Justify = RowAlignment.Left, Y = 3 },
            new TemplateField { Kind = RowItemKind.Field, Field = FieldRef.SlideLetter, Justify = RowAlignment.Center, Y = 3 },
            new TemplateField { Kind = RowItemKind.Field, Field = FieldRef.Date, DateFormat = "MM/dd/yy", Justify = RowAlignment.Right, Y = 6 },
        },
    };

    private static SessionInfo Session() => new()
    {
        Lab = "Example Lab",
        Experiment = "TBI-01",
        Initials = "DG",
        AnimalId = "M123",
        Date = new DateTime(2026, 9, 1),
    };

    [Fact]
    public void ResolvesFieldsLiteralsAndDateFormat()
    {
        var label = LabelComposer.Resolve(CanvasTemplate(), Session(), new SlideCounter(3, 'B'));
        Assert.Equal(5, label.Fields.Count);
        Assert.Equal("M123", label.Fields[0].Text);
        Assert.Equal("§", label.Fields[1].Text);
        Assert.Equal("003", label.Fields[2].Text);
        Assert.Equal("B", label.Fields[3].Text);
        Assert.Equal("09/01/26", label.Fields[4].Text);
    }

    [Fact]
    public void CarriesFontAndPlacementPerField()
    {
        var template = CanvasTemplate();
        template.Fields[4].FontFamily = "Courier New";
        template.Fields[4].FontSize = 10;
        template.Fields[4].FontStyleName = "Bold";
        var label = LabelComposer.Resolve(template, Session(), new SlideCounter(1, 'A'));
        Assert.Equal(RowAlignment.Right, label.Fields[4].Justify);
        Assert.Equal(6, label.Fields[4].Y);
        Assert.Equal("Courier New", label.Fields[4].FontFamily);
        Assert.Equal(10, label.Fields[4].FontSize);
        Assert.Equal("Bold", label.Fields[4].FontStyleName);
        Assert.Equal("Segoe UI", label.Fields[0].FontFamily);
    }

    [Fact]
    public void FullTextReadsInReadingOrder_TopToBottomLeftToRight()
    {
        // Row 0: AnimalId (left) then § (right); row 3: number then letter; row 6: date.
        var label = LabelComposer.Resolve(CanvasTemplate(), Session(), new SlideCounter(3, 'B'));
        Assert.Equal("M123 | § | 003 | B | 09/01/26", label.FullText);
    }

    [Fact]
    public void ContinuousMode_LetterFieldResolvesEmpty_AndSkipsInFullText()
    {
        var label = LabelComposer.Resolve(CanvasTemplate(), Session(), new SlideCounter(7, null));
        Assert.Equal("", label.Fields[3].Text);
        Assert.Equal("M123 | § | 007 | 09/01/26", label.FullText);
    }

    [Fact]
    public void BadDateFormatFallsBackToDefault()
    {
        var template = CanvasTemplate();
        template.Fields[4].DateFormat = "\"unterminated";
        var label = LabelComposer.Resolve(template, Session(), new SlideCounter(1, 'A'));
        Assert.Equal("09/01/26", label.Fields[4].Text);
    }
}
