using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Quill.App.Services;

namespace Quill.App.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private readonly AppState _state;
    /// <summary>Kept for the running version only; self-update was removed 2026-11-15 (the user).</summary>
    private readonly AppUpdater _updater;

    public PrintViewModel Print { get; }
    public TemplateDesignerViewModel Designer { get; }
    public PrintQueueViewModel Queue { get; }
    public HistoryViewModel History { get; }
    public SettingsViewModel Settings { get; }
    /// <summary>The Help book, shown in place of a tab by the HELP button or F1.</summary>
    public HelpViewModel Help { get; }
    /// <summary>The status line along the bottom of the window; every tab reports here.</summary>
    public StatusBar Status { get; }

    /// <summary>"v0.2.0" beside the wordmark; the window title carries it too (the user, 2026-10-12).</summary>
    public string VersionText => $"v{_updater.Current.ToString(3)}";
    public string WindowTitle => $"Quill {_updater.Current.ToString(3)}";

    [ObservableProperty] private object currentViewModel;
    [ObservableProperty] private bool isHelpActive;
    [ObservableProperty] private bool isPrintActive = true;
    [ObservableProperty] private bool isDesignerActive;
    [ObservableProperty] private bool isQueueActive;
    [ObservableProperty] private bool isHistoryActive;
    [ObservableProperty] private bool isSettingsActive;
    /// <summary>The Quill folder's name with its parent ("Lab Apps\Quill") for the top bar.</summary>
    [ObservableProperty] private string storageRootDisplay = "";
    /// <summary>The full path, for the top bar's tooltip.</summary>
    [ObservableProperty] private string storageRootPath = "";
    [ObservableProperty] private string queueNavText = "PRINT QUEUE";

    public MainViewModel(AppState state, AppUpdater updater, PrintViewModel print, TemplateDesignerViewModel designer,
                         PrintQueueViewModel queue, HistoryViewModel history, SettingsViewModel settings,
                         StatusBar? status = null)
    {
        _state = state;
        _updater = updater;
        Print = print;
        Designer = designer;
        Queue = queue;
        History = history;
        Settings = settings;
        Status = status ?? new StatusBar();
        Help = new HelpViewModel(_updater.Current.ToString(3), HelpViewModel.LoadEmbedded());
        currentViewModel = print;

        Print.NavigateToDesigner = () => ShowDesignerCommand.Execute(null);
        History.EnqueueReprints = labels => Queue.Enqueue(labels);

        // The nav tab shows the live queue count so waiting slides are never invisible.
        Queue.Items.CollectionChanged += (_, _) =>
            QueueNavText = Queue.Items.Count > 0 ? $"PRINT QUEUE ({Queue.Items.Count})" : "PRINT QUEUE";

        // A failed save or a template that would not load: red in the status bar, the
        // storage message ("Could not save settings: <why>") shortened to its head.
        _state.Warning += message =>
        {
            int colon = message.IndexOf(':');
            var head = colon > 0 ? message[..colon] : message.TrimEnd('.');
            Status.ShowProblem("Error: " + char.ToLowerInvariant(head[0]) + head[1..], message);
        };
        _state.SettingsChanged += UpdateStorageDisplay;
        UpdateStorageDisplay();
    }

    /// <summary>
    /// Called once the window is up: a missing or offline SlideMate is said at launch, not
    /// discovered at the first print (the user, 2026-10-14).
    /// </summary>
    public void AnnouncePrinter()
    {
        if (WindowsPrintService.PrinterProblem(_state.Settings.PrinterName) is { } reason)
            Status.ShowProblem(WindowsPrintService.NoPrinter, reason);
    }

    /// <summary>
    /// Called once the window is up. A data folder Quill cannot write to, or a settings file
    /// it cannot read, matters more than the printer (nothing would be saved), so it wins
    /// the status bar; otherwise the printer check speaks.
    /// </summary>
    public void AnnounceStartup()
    {
        if (_state.StartupProblem is { } problem) Status.ShowProblem(problem.Short, problem.Detail);
        else AnnouncePrinter();
    }

    private void UpdateStorageDisplay()
    {
        StorageRootPath = _state.Storage.Root;
        StorageRootDisplay = ShortFolderName(StorageRootPath);
    }

    /// <summary>
    /// "Lab Apps\Quill" for a path ending in those two folders; a drive root or a
    /// single folder comes back as is. Trimming the full path with an ellipsis showed
    /// only "C:\Users\…", which said nothing (UI review 2026-10-11).
    /// </summary>
    internal static string ShortFolderName(string path)
    {
        var parts = path.TrimEnd('\\', '/').Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
        return parts.Length switch
        {
            0 => path,
            1 => parts[0],
            _ => parts[^2] + "\\" + parts[^1],
        };
    }

    private void Activate(object vm)
    {
        IsHelpActive = false;
        CurrentViewModel = vm;
        IsPrintActive = vm == (object)Print;
        IsDesignerActive = vm == (object)Designer;
        IsQueueActive = vm == (object)Queue;
        IsHistoryActive = vm == (object)History;
        IsSettingsActive = vm == (object)Settings;
    }

    [RelayCommand] private void ShowPrint() => Activate(Print);
    [RelayCommand] private void ShowDesigner() => Activate(Designer);
    [RelayCommand] private void ShowQueue() => Activate(Queue);
    [RelayCommand] private void ShowHistory() => Activate(History);
    [RelayCommand] private void ShowSettings() => Activate(Settings);

    // ---- Help: the book in place of the tab's content (2026-10-12, as MiniView / MiniNote) ----

    /// <summary>The tab to put back when the book closes.</summary>
    private object? _beforeHelp;

    /// <summary>F1 or the HELP button: opens the book, or closes it when it is up.</summary>
    [RelayCommand]
    private void ToggleHelp()
    {
        if (IsHelpActive) { CloseHelp(); return; }
        _beforeHelp = CurrentViewModel;
        CurrentViewModel = Help;
        IsPrintActive = IsDesignerActive = IsQueueActive = IsHistoryActive = IsSettingsActive = false;
        IsHelpActive = true;
    }

    /// <summary>Escape: back to the tab that was showing, exactly as it was.</summary>
    [RelayCommand(CanExecute = nameof(IsHelpActive))]
    private void CloseHelp() => Activate(_beforeHelp ?? Print);

    partial void OnIsHelpActiveChanged(bool value) => CloseHelpCommand.NotifyCanExecuteChanged();
}
