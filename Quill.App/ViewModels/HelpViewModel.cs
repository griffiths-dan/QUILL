using System.IO;
using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Quill.Core.Help;

namespace Quill.App.ViewModels;

/// <summary>
/// The Help as a book, like MiniView's and MiniNote's (the user, 2026-10-12): one page
/// per section, turned with the arrows, the keys or the contents list; a cover that
/// lists the sections. The text is docs\quill_help.md, embedded in Quill.exe at build
/// so a single-file install can never lose it.
/// </summary>
public partial class HelpViewModel : ObservableObject
{
    public const string ResourceName = "quill_help.md";

    /// <summary>Pages[0] is the cover: the file's intro page plus the contents.</summary>
    public IReadOnlyList<HelpPage> Pages { get; }
    public List<string> Titles { get; } = new();
    public string VersionLabel { get; }

    [ObservableProperty] private int pageIndex;
    [ObservableProperty] private HelpPage currentPage;
    [ObservableProperty] private string counterText = "";

    public bool IsCover => PageIndex == 0;

    public HelpViewModel(string version, string markdown)
    {
        VersionLabel = $"Quill v{version}";
        var parsed = HelpMarkdown.ParsePages(markdown);
        if (parsed.Count == 0)
            parsed = HelpMarkdown.ParsePages("# Quill\n\nThe Help text was not found in this build.");
        Pages = parsed;
        Titles.Add("Contents");
        Titles.AddRange(parsed.Skip(1).Select(p => p.Title));
        currentPage = Pages[0];
        UpdateCounter();
    }

    public static string LoadEmbedded()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName);
        if (stream is null) return "";
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    partial void OnPageIndexChanged(int value)
    {
        if (value < 0 || value >= Pages.Count) { PageIndex = Math.Clamp(value, 0, Pages.Count - 1); return; }
        CurrentPage = Pages[value];
        OnPropertyChanged(nameof(IsCover));
        UpdateCounter();
        PreviousCommand.NotifyCanExecuteChanged();
        NextCommand.NotifyCanExecuteChanged();
    }

    private void UpdateCounter() => CounterText = $"{PageIndex + 1} / {Pages.Count}";

    public bool CanGoPrevious => PageIndex > 0;
    public bool CanGoNext => PageIndex < Pages.Count - 1;

    [RelayCommand(CanExecute = nameof(CanGoPrevious))] private void Previous() => PageIndex--;
    [RelayCommand(CanExecute = nameof(CanGoNext))] private void Next() => PageIndex++;
    [RelayCommand] private void First() => PageIndex = 0;
    [RelayCommand] private void Last() => PageIndex = Pages.Count - 1;
    [RelayCommand] private void GoTo(int index) => PageIndex = index;
}
