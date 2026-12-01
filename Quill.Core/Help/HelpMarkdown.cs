namespace Quill.Core.Help;

/// <summary>A run of text inside a paragraph, list item or table cell.</summary>
public sealed record HelpInline(string Text, bool Bold = false, bool Code = false);

public abstract record HelpBlock;
public sealed record HelpHeading(int Level, string Text) : HelpBlock;
public sealed record HelpParagraph(IReadOnlyList<HelpInline> Inlines) : HelpBlock;
public sealed record HelpList(bool Ordered, IReadOnlyList<IReadOnlyList<HelpInline>> Items) : HelpBlock;
public sealed record HelpTable(IReadOnlyList<IReadOnlyList<HelpInline>> Header,
                               IReadOnlyList<IReadOnlyList<IReadOnlyList<HelpInline>>> Rows) : HelpBlock;

/// <summary>One page of the Help book: the text between two "---" rules. Its title is its first heading.</summary>
public sealed record HelpPage(string Title, IReadOnlyList<HelpBlock> Blocks);

/// <summary>
/// The small Markdown the Help book is written in (docs\quill_help.md, embedded in the
/// exe): "---" rules split pages; #, ## and ### headings; paragraphs; "-" and "1." lists;
/// pipe tables with a |---| separator row; **bold** and `code` inside any text. Nothing
/// else, so the WPF side stays a few dozen lines and the file stays readable raw.
/// </summary>
public static class HelpMarkdown
{
    public static IReadOnlyList<HelpPage> ParsePages(string markdown)
    {
        var pages = new List<HelpPage>();
        var chunk = new List<string>();
        void Flush()
        {
            var blocks = ParseBlocks(string.Join("\n", chunk));
            chunk.Clear();
            if (blocks.Count == 0) return;
            var title = blocks.OfType<HelpHeading>().FirstOrDefault()?.Text ?? "Help";
            pages.Add(new HelpPage(title, blocks));
        }
        foreach (var raw in markdown.Replace("\r\n", "\n").Split('\n'))
        {
            if (raw.Trim() == "---") Flush();
            else chunk.Add(raw);
        }
        Flush();
        return pages;
    }

    public static IReadOnlyList<HelpBlock> ParseBlocks(string markdown)
    {
        var blocks = new List<HelpBlock>();
        var paragraph = new List<string>();
        List<IReadOnlyList<HelpInline>>? list = null;
        bool listOrdered = false;
        List<IReadOnlyList<IReadOnlyList<HelpInline>>>? table = null;

        void FlushParagraph()
        {
            if (paragraph.Count == 0) return;
            blocks.Add(new HelpParagraph(ParseInlines(string.Join(" ", paragraph))));
            paragraph.Clear();
        }
        void FlushList()
        {
            if (list is null) return;
            blocks.Add(new HelpList(listOrdered, list));
            list = null;
        }
        void FlushTable()
        {
            if (table is null) return;
            if (table.Count > 0) blocks.Add(new HelpTable(table[0], table.Skip(1).ToList()));
            table = null;
        }
        void FlushAll() { FlushParagraph(); FlushList(); FlushTable(); }

        foreach (var raw in markdown.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.TrimEnd();
            var trimmed = line.TrimStart();
            if (trimmed.Length == 0) { FlushAll(); continue; }

            if (trimmed.StartsWith('#'))
            {
                int level = trimmed.TakeWhile(c => c == '#').Count();
                if (level <= 3 && trimmed.Length > level && trimmed[level] == ' ')
                {
                    FlushAll();
                    blocks.Add(new HelpHeading(level, trimmed[(level + 1)..].Trim()));
                    continue;
                }
            }

            if (trimmed.StartsWith('|'))
            {
                FlushParagraph(); FlushList();
                var cells = SplitRow(trimmed);
                bool separator = cells.Count > 0 && cells.All(c => c.Length > 0 && c.All(ch => ch == '-' || ch == ':'));
                if (separator) continue;
                table ??= new List<IReadOnlyList<IReadOnlyList<HelpInline>>>();
                table.Add(cells.Select(ParseInlines).ToList());
                continue;
            }
            FlushTable();

            if (trimmed.StartsWith("- ") || trimmed.StartsWith("* "))
            {
                FlushParagraph();
                if (list is not null && listOrdered) FlushList();
                list ??= new List<IReadOnlyList<HelpInline>>();
                listOrdered = false;
                list.Add(ParseInlines(trimmed[2..].Trim()));
                continue;
            }
            int dot = trimmed.IndexOf(". ", StringComparison.Ordinal);
            if (dot > 0 && dot <= 3 && trimmed[..dot].All(char.IsDigit))
            {
                FlushParagraph();
                if (list is not null && !listOrdered) FlushList();
                list ??= new List<IReadOnlyList<HelpInline>>();
                listOrdered = true;
                list.Add(ParseInlines(trimmed[(dot + 2)..].Trim()));
                continue;
            }

            // A line indented under a list item continues that item.
            if (list is not null && raw.StartsWith("  ") && list.Count > 0)
            {
                var last = list[^1].ToList();
                last.Add(new HelpInline(" "));
                last.AddRange(ParseInlines(trimmed));
                list[^1] = last;
                continue;
            }
            FlushList();
            paragraph.Add(trimmed);
        }
        FlushAll();
        return blocks;
    }

    private static List<string> SplitRow(string line)
    {
        var inner = line.Trim();
        if (inner.StartsWith('|')) inner = inner[1..];
        if (inner.EndsWith('|')) inner = inner[..^1];
        return inner.Split('|').Select(c => c.Trim()).ToList();
    }

    /// <summary>**bold** and `code` runs; the markers never nest and an unclosed marker is kept as text.</summary>
    public static IReadOnlyList<HelpInline> ParseInlines(string text)
    {
        var runs = new List<HelpInline>();
        var buffer = new System.Text.StringBuilder();
        bool bold = false, code = false;
        void Flush()
        {
            if (buffer.Length == 0) return;
            runs.Add(new HelpInline(buffer.ToString(), bold, code));
            buffer.Clear();
        }
        for (int i = 0; i < text.Length; i++)
        {
            if (!code && text[i] == '*' && i + 1 < text.Length && text[i + 1] == '*'
                && (bold || text.IndexOf("**", i + 2, StringComparison.Ordinal) >= 0))
            {
                Flush(); bold = !bold; i++;
                continue;
            }
            if (text[i] == '`' && (code || text.IndexOf('`', i + 1) >= 0))
            {
                Flush(); code = !code;
                continue;
            }
            buffer.Append(text[i]);
        }
        Flush();
        return runs;
    }

    /// <summary>The page's text with the markup stripped, for searching or tests.</summary>
    public static string PlainText(HelpPage page)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var block in page.Blocks)
        {
            switch (block)
            {
                case HelpHeading h: sb.AppendLine(h.Text); break;
                case HelpParagraph p: sb.AppendLine(string.Concat(p.Inlines.Select(r => r.Text))); break;
                case HelpList l: foreach (var item in l.Items) sb.AppendLine(string.Concat(item.Select(r => r.Text))); break;
                case HelpTable t:
                    foreach (var row in new[] { t.Header }.Concat(t.Rows))
                        sb.AppendLine(string.Join(" | ", row.Select(c => string.Concat(c.Select(r => r.Text)))));
                    break;
            }
        }
        return sb.ToString();
    }
}
