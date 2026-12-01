using Quill.Core.Help;
using Xunit;

namespace Quill.Tests;

public class HelpMarkdownTests
{
    private const string Sample = """
        # Quill

        Intro line one
        continues here.

        ---

        ## 1. First page

        A paragraph with **bold words** and `Ctrl+P` inside.

        - first item
        - second **item**
          continued on the next line

        1. step one
        2. step two

        | Keys | What |
        |---|---|
        | F1 | Help |
        | Esc | Back |

        ---

        ## 2. Second page

        Text.
        """;

    [Fact]
    public void Pages_split_on_rules_and_take_their_first_heading_as_title()
    {
        var pages = HelpMarkdown.ParsePages(Sample);
        Assert.Equal(3, pages.Count);
        Assert.Equal(new[] { "Quill", "1. First page", "2. Second page" }, pages.Select(p => p.Title));
    }

    [Fact]
    public void Paragraph_lines_join_with_a_space()
    {
        var page = HelpMarkdown.ParsePages(Sample)[0];
        var para = Assert.IsType<HelpParagraph>(page.Blocks[1]);
        Assert.Equal("Intro line one continues here.", string.Concat(para.Inlines.Select(r => r.Text)));
    }

    [Fact]
    public void Bold_and_code_runs_are_marked()
    {
        var runs = HelpMarkdown.ParseInlines("A paragraph with **bold words** and `Ctrl+P` inside.");
        Assert.Collection(runs,
            r => Assert.Equal(("A paragraph with ", false, false), (r.Text, r.Bold, r.Code)),
            r => Assert.Equal(("bold words", true, false), (r.Text, r.Bold, r.Code)),
            r => Assert.Equal((" and ", false, false), (r.Text, r.Bold, r.Code)),
            r => Assert.Equal(("Ctrl+P", false, true), (r.Text, r.Bold, r.Code)),
            r => Assert.Equal((" inside.", false, false), (r.Text, r.Bold, r.Code)));
    }

    [Fact]
    public void Unclosed_markers_stay_as_text()
    {
        var runs = HelpMarkdown.ParseInlines("22 ** 22 mm and a `tick");
        Assert.Single(runs);
        Assert.Equal("22 ** 22 mm and a `tick", runs[0].Text);
    }

    [Fact]
    public void Lists_keep_order_kind_and_continuation_lines()
    {
        var page = HelpMarkdown.ParsePages(Sample)[1];
        var lists = page.Blocks.OfType<HelpList>().ToList();
        Assert.Equal(2, lists.Count);
        Assert.False(lists[0].Ordered);
        Assert.Equal(2, lists[0].Items.Count);
        Assert.Equal("second item continued on the next line", string.Concat(lists[0].Items[1].Select(r => r.Text)));
        Assert.True(lists[1].Ordered);
        Assert.Equal("step two", string.Concat(lists[1].Items[1].Select(r => r.Text)));
    }

    [Fact]
    public void Tables_have_a_header_and_skip_the_separator_row()
    {
        var page = HelpMarkdown.ParsePages(Sample)[1];
        var table = Assert.Single(page.Blocks.OfType<HelpTable>());
        Assert.Equal(new[] { "Keys", "What" }, table.Header.Select(c => c[0].Text));
        Assert.Equal(2, table.Rows.Count);
        Assert.Equal("Esc", table.Rows[1][0][0].Text);
    }

    [Fact]
    public void The_shipped_help_file_parses_into_titled_pages()
    {
        // The file embedded in Quill.exe: every page has a heading, and the pages the
        // Help text promises (shortcuts, settings) exist.
        var path = FindHelpFile();
        var pages = HelpMarkdown.ParsePages(File.ReadAllText(path));
        Assert.True(pages.Count >= 6, $"{pages.Count} pages");
        Assert.All(pages, p => Assert.NotEqual("Help", p.Title));
        Assert.Contains(pages, p => p.Title.Contains("Shortcuts"));
        Assert.Contains(pages, p => p.Title.Contains("Settings"));
        Assert.DoesNotContain(pages, p => HelpMarkdown.PlainText(p).Contains("Save Settings"));
    }

    private static string FindHelpFile()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "docs", "quill_help.md");
            if (File.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        throw new FileNotFoundException("docs\\quill_help.md not found above the test directory");
    }
}
