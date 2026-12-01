using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using Quill.App.ViewModels;
using Quill.Core.Help;

namespace Quill.App.Views;

/// <summary>Turns one Help page into a FlowDocument in the app's theme (every brush from Theme.xaml).</summary>
internal static class HelpDocumentBuilder
{
    private static Brush Brush(string key) =>
        Application.Current?.TryFindResource(key) as Brush ?? Brushes.White;

    private static readonly FontFamily Mono = new("Courier New");

    public static FlowDocument Build(HelpViewModel vm)
    {
        var doc = new FlowDocument
        {
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 14,
            Foreground = Brush("TextBrush"),
            Background = Brushes.Transparent,
            PagePadding = new Thickness(28, 20, 28, 24),
            LineHeight = 20,
            TextAlignment = TextAlignment.Left,
        };

        var page = vm.CurrentPage;
        if (vm.IsCover)
        {
            doc.Blocks.Add(Heading(1, vm.VersionLabel));
            doc.Blocks.Add(new Paragraph(new Run("HELP"))
            {
                Foreground = Brush("MutedBrush"),
                FontSize = 15,
                Margin = new Thickness(0, 0, 0, 10),
            });
            foreach (var block in page.Blocks.Where(b => b is not HelpHeading { Level: 1 }))
                doc.Blocks.Add(Convert(block));
            doc.Blocks.Add(new Paragraph(new Run("CONTENTS"))
            {
                Foreground = Brush("MutedBrush"),
                FontSize = 12,
                Margin = new Thickness(0, 18, 0, 4),
            });
            doc.Blocks.Add(Contents(vm));
            return doc;
        }

        foreach (var block in page.Blocks) doc.Blocks.Add(Convert(block));
        return doc;
    }

    private static Block Contents(HelpViewModel vm)
    {
        var table = new Table { CellSpacing = 0 };
        table.Columns.Add(new TableColumn { Width = new GridLength(36) });
        table.Columns.Add(new TableColumn { Width = GridLength.Auto });
        var group = new TableRowGroup();
        for (int i = 1; i < vm.Titles.Count; i++)
        {
            int index = i;
            var link = new Hyperlink(new Run(vm.Titles[i]))
            {
                // Off-white and underlined: maize is for the main button and the selected item (2026-12-01)
                Foreground = Brush("TextBrush"),
                Cursor = System.Windows.Input.Cursors.Hand,
            };
            link.Click += (_, _) => vm.GoToCommand.Execute(index);
            var row = new TableRow();
            row.Cells.Add(new TableCell(new Paragraph(new Run(i.ToString())) { Foreground = Brush("MutedBrush"), Margin = new Thickness(0) })
                { Padding = new Thickness(0, 4, 8, 4) });
            row.Cells.Add(new TableCell(new Paragraph(link) { Margin = new Thickness(0) }) { Padding = new Thickness(0, 4, 0, 4) });
            group.Rows.Add(row);
        }
        table.RowGroups.Add(group);
        return table;
    }

    private static Block Convert(HelpBlock block) => block switch
    {
        HelpHeading h => Heading(h.Level, h.Text),
        HelpParagraph p => new Paragraph { Inlines = { Inlines(p.Inlines) }, Margin = new Thickness(0, 6, 0, 6) },
        HelpList l => ListBlock(l),
        HelpTable t => TableBlock(t),
        _ => new Paragraph(),
    };

    private static Paragraph Heading(int level, string text) => new(new Run(text))
    {
        FontSize = level switch { 1 => 24, 2 => 19, _ => 15 },
        FontWeight = level == 3 ? FontWeights.SemiBold : FontWeights.Bold,
        Foreground = Brush("TextBrush"),   // headings were maize until the 2026-12-01 restyle
        Margin = level switch { 1 => new Thickness(0, 0, 0, 6), 2 => new Thickness(0, 0, 0, 8), _ => new Thickness(0, 14, 0, 4) },
        LineHeight = double.NaN,
    };

    private static Span Inlines(IReadOnlyList<HelpInline> runs)
    {
        var span = new Span();
        foreach (var r in runs)
        {
            var run = new Run(r.Text);
            if (r.Bold) run.FontWeight = FontWeights.Bold;
            if (r.Code)
            {
                // A key or a literal value: the monospace face on an off-white, semi-bold run
                // (it was maize until the 2026-12-01 restyle).
                run.FontFamily = Mono;
                run.FontSize = 13;
                run.FontWeight = FontWeights.SemiBold;
                run.Foreground = Brush("TextBrush");
            }
            span.Inlines.Add(run);
        }
        return span;
    }

    private static List ListBlock(HelpList l)
    {
        var list = new List
        {
            MarkerStyle = l.Ordered ? TextMarkerStyle.Decimal : TextMarkerStyle.Disc,
            MarkerOffset = 12,
            Padding = new Thickness(24, 0, 0, 0),
            Margin = new Thickness(0, 4, 0, 8),
        };
        foreach (var item in l.Items)
            list.ListItems.Add(new ListItem(new Paragraph { Inlines = { Inlines(item) }, Margin = new Thickness(0, 0, 0, 5) }));
        return list;
    }

    private static Table TableBlock(HelpTable t)
    {
        var table = new Table { CellSpacing = 0, Margin = new Thickness(0, 6, 0, 10) };
        var border = Brush("BorderBrush");
        var group = new TableRowGroup();
        var header = new TableRow();
        foreach (var cell in t.Header)
            header.Cells.Add(Cell(cell, border, isHeader: true));
        group.Rows.Add(header);
        foreach (var row in t.Rows)
        {
            var tr = new TableRow();
            foreach (var cell in row) tr.Cells.Add(Cell(cell, border, isHeader: false));
            group.Rows.Add(tr);
        }
        table.RowGroups.Add(group);
        return table;
    }

    private static TableCell Cell(IReadOnlyList<HelpInline> runs, Brush border, bool isHeader)
    {
        var para = new Paragraph { Inlines = { Inlines(runs) }, Margin = new Thickness(0), LineHeight = 19 };
        if (isHeader) { para.Foreground = Brush("MutedBrush"); para.FontSize = 12; }
        return new TableCell(para)
        {
            Padding = new Thickness(0, 5, 14, 5),
            BorderBrush = border,
            BorderThickness = new Thickness(0, 0, 0, 1),
        };
    }
}
