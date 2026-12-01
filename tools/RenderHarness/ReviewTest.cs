using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Quill.App.Services;
using Quill.App.ViewModels;
using Quill.Core.Models;
using Quill.Core.Services;

/// <summary>
/// The decisions of 2026-12-01 (docs\review\2026-11-30.md, second round), one check each:
/// damaged templates, the launch write check, two logins saving, the 999-slide limit, the
/// date that follows today, the warning sign, messages in the status bar, the History limit,
/// a printer that refuses, and the undo paths nothing checked before.
/// </summary>
internal static class ReviewTest
{
    /// <summary>A printer stand-in that can refuse one slide or fail to start.</summary>
    private sealed class FakePrint : IPrintService
    {
        public int FailIndex;            // 1-based slide to refuse; 0 = none
        public bool ThrowOnStart;
        public int Printed;
        public string StartBatch() => ThrowOnStart ? throw new InvalidOperationException("The printer is offline.") : "Fake printer";
        public Task<SlidePrintResult> PrintSlideAsync(ResolvedLabel label, int slideIndex)
        {
            if (slideIndex == FailIndex) return Task.FromResult(new SlidePrintResult(false, "Windows refused the job."));
            Printed++;
            return Task.FromResult(new SlidePrintResult(true, ""));
        }
    }

    private static T? Child<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var c = VisualTreeHelper.GetChild(parent, i);
            if (c is T hit) return hit;
            if (Child<T>(c) is { } deeper) return deeper;
        }
        return null;
    }

    private static void PumpOnce()
    {
        var frame = new System.Windows.Threading.DispatcherFrame();
        System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(
            System.Windows.Threading.DispatcherPriority.Background, new Action(() => frame.Continue = false));
        System.Windows.Threading.Dispatcher.PushFrame(frame);
    }

    private static void Pump(int milliseconds)
    {
        var frame = new System.Windows.Threading.DispatcherFrame();
        var timer = new System.Windows.Threading.DispatcherTimer(
            TimeSpan.FromMilliseconds(milliseconds), System.Windows.Threading.DispatcherPriority.Normal,
            (_, _) => frame.Continue = false, System.Windows.Threading.Dispatcher.CurrentDispatcher);
        timer.Start();
        System.Windows.Threading.Dispatcher.PushFrame(frame);
        timer.Stop();
    }

    public static int Run()
    {
        int pass = 0, fail = 0;
        void Check(string name, bool ok) { Console.WriteLine((ok ? "PASS " : "FAIL ") + name); if (ok) pass++; else fail++; }
        bool Log(string msg) { Console.WriteLine("  -> " + msg); return false; }

        var root = Path.Combine(Path.GetTempPath(), "quill-reviewtest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        Environment.SetEnvironmentVariable("QUILL_STORAGE_ROOT", root);
        var app = new Application();
        app.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/Quill;component/Theme.xaml"),
        });

        TemplateField Fld(FieldRef r, double x, double y, int w, string text) => new()
        { Kind = RowItemKind.Field, Field = r, X = x, Y = y, WidthChars = w, DefaultText = text, FontFamily = "Segoe UI", FontSize = 8 };

        var provider = new LocalFolderStorageProvider(root);
        var dated = new LabelTemplate { Name = "Dated" };
        dated.Fields.Add(Fld(FieldRef.Date, 0, 0, 8, "MM/DD/YY"));
        dated.Fields.Add(Fld(FieldRef.SlideNumber, 0, 14, 3, "001"));
        dated.Fields.Add(Fld(FieldRef.SlideLetter, 20, 14, 1, "A"));
        provider.SaveTemplate(dated);
        provider.SaveTemplate(new LabelTemplate { Name = "Empty" });
        var templatesDir = Path.Combine(root, LocalFolderStorageProvider.TemplatesFolderName);
        File.WriteAllText(Path.Combine(templatesDir, "Broken one.json"), "{ not json !");

        try
        {
            // ---- 4. A damaged template stays in the lists: red, the reason as tooltip, not selectable ----
            var state = new AppState();
            state.Initialize();
            var broken = state.Templates.FirstOrDefault(t => t.Name == "Broken one");
            Check("a damaged template file is listed under its file name", broken is not null && broken.IsDamaged && !broken.IsUsable);
            Check("its error names the file", broken?.LoadError?.Contains("Broken one.json") == true || Log(broken?.LoadError ?? "(none)"));
            Check("a good template is not marked damaged", state.Templates.First(t => t.Name == "Dated").IsUsable);

            var withBrokenDefault = state.Settings.Clone();
            withBrokenDefault.DefaultTemplateName = "Broken one";
            state.SaveSettings(withBrokenDefault);
            Check("a damaged template is never the one Layout opens on", state.DefaultTemplate is { IsUsable: true });

            var itemTemplate = app.TryFindResource("TemplateItem") as DataTemplate;
            var danger = (app.TryFindResource("DangerTextBrush") as SolidColorBrush)?.Color;
            Color? ShownColour(LabelTemplate t)
            {
                if (itemTemplate is null) return null;
                var cp = new ContentPresenter { Content = t, ContentTemplate = itemTemplate };
                cp.Measure(new Size(400, 100));
                cp.Arrange(new Rect(0, 0, 400, 100));
                cp.UpdateLayout();
                return (Child<TextBlock>(cp)?.Foreground as SolidColorBrush)?.Color;
            }
            Check("the lists draw a damaged template's name in red", broken is not null && danger is not null && ShownColour(broken) == danger);
            Check("and a good template's name in the normal colour", danger is not null && ShownColour(state.Templates.First(t => t.Name == "Dated")) is { } c && c != danger);
            var rowStyle = app.TryFindResource("TemplateComboItem") as Style;
            Check("the lists have a row style that turns a damaged template's row off", rowStyle is not null && rowStyle.TargetType == typeof(ComboBoxItem));

            var bar = new StatusBar();
            var renderer = new WpfLabelRenderer();
            var print = new FakePrint();
            var history = new HistoryViewModel(null, bar);
            var queue = new PrintQueueViewModel(state, renderer, print, history, bar);
            PrintInputViewModel.Today = () => new DateTime(2026, 12, 1);
            var layout = new PrintViewModel(state, renderer, queue, bar);
            history.EnqueueReprints = labels => queue.Enqueue(labels);
            var designer = new TemplateDesignerViewModel(state, renderer, bar);

            layout.SelectedTemplate = state.Templates.First(t => t.Name == "Dated");
            layout.SelectedTemplate = broken;
            Check("Layout does not take a damaged template", layout.SelectedTemplate?.Name == "Dated" || Log("selected: " + layout.SelectedTemplate?.Name));
            designer.SelectedTemplate = state.Templates.First(t => t.Name == "Dated");
            designer.SelectedTemplate = broken;
            Check("the Template Designer does not open a damaged template", designer.SelectedTemplate?.Name == "Dated" && designer.Fields.Count == 3 || Log("selected: " + designer.SelectedTemplate?.Name));

            // ---- 3. The launch write check ----
            Check("a folder this login can write to raises nothing at launch", state.StartupProblem is null || Log(state.StartupProblem?.Short ?? ""));
            var dirInfo = new DirectoryInfo(templatesDir);
            var deny = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.CreateFiles | FileSystemRights.WriteData, AccessControlType.Deny);
            var acl = dirInfo.GetAccessControl();
            acl.AddAccessRule(deny);
            dirInfo.SetAccessControl(acl);
            try
            {
                var locked = new AppState();
                locked.Initialize();
                Check("a folder this login cannot write to is reported at launch",
                      locked.StartupProblem?.Short == "Error: Quill folder not writable" || Log(locked.StartupProblem?.Short ?? "(nothing)"));
            }
            finally
            {
                acl.RemoveAccessRule(deny);
                dirInfo.SetAccessControl(acl);
            }

            // ---- 1. Two logins: a save writes only what changed ----
            var other = new AppState();
            other.Initialize();
            var theirs = other.Settings.Clone();
            theirs.PrinterName = "Other login's printer";
            other.SaveSettings(theirs);
            var mine = state.Settings.Clone();
            mine.QueuePreviewPerRow = 5;
            state.SaveSettings(mine);
            var onDisk = new LocalFolderStorageProvider(root).LoadSettings();
            Check("a save here keeps the printer another login picked meanwhile",
                  onDisk.PrinterName == "Other login's printer" && onDisk.QueuePreviewPerRow == 5 || Log($"printer={onDisk.PrinterName} perRow={onDisk.QueuePreviewPerRow}"));
            Check("and this Quill now shows that printer too", state.Settings.PrinterName == "Other login's printer");

            // ---- 6. Layout never holds more than 999 slides ----
            var num = layout.Inputs.First(i => i.IsNumber);
            var let = layout.Inputs.First(i => i.IsLetter);
            var date = layout.Inputs.First(i => i.IsDate);
            int Total() => num.CountValue * let.CountValue;
            let.StartLetter = "A"; let.EndLetter = "H";
            num.Start = 1;
            num.Range = 999;
            bool limitedCount = Total() <= 999;
            int countAfter = num.Range;
            num.Range = 8;                                    // back, before any preview is drawn
            Check("a typed count is cut to what keeps the batch at 999 slides or fewer", limitedCount && countAfter == 124 || Log($"count={countAfter}"));
            num.End = 999;
            bool limitedEnd = Total() <= 999;
            int endAfter = num.End;
            num.End = 8;
            Check("a typed end number is cut the same way", limitedEnd && endAfter == 124 || Log($"end={endAfter}"));
            num.Range = 100;
            let.EndLetter = "Z";
            bool limitedLetters = Total() <= 999;
            string letterAfter = let.EndLetter;
            let.EndLetter = "H"; num.Range = 8;
            Check("letters are cut too when the numbers leave no room", limitedLetters && letterAfter == "I" || Log($"end letter={letterAfter}"));
            Check("the status bar says a batch holds 999 slides at most", bar.IsProblem && bar.Text == "Error: 999 slides at most" || Log(bar.Text));

            // ---- 16 of the review's C19: the slide-number bump near the top ----
            num.Start = 990; num.End = 997;
            num.AdvanceToNextRun();
            Check("the next-batch bump near 999 stops at 999", num.Start == 998 && num.End == 999 || Log($"{num.Start}-{num.End}"));

            // Typed values survive a template reload (every Designer save reloads the list while
            // Layout is open). The first cut of the 999 limit overflowed here and crashed.
            let.EndLetter = "C";                 // 3 letters: up to 333 numbers
            num.Start = 1; num.End = 300;
            state.ReloadTemplates();
            var numBack = layout.Inputs.First(i => i.IsNumber);
            var letBack = layout.Inputs.First(i => i.IsLetter);
            Check("a template reload keeps a large batch as it was typed", numBack.End == 300 && letBack.EndLetter == "C" || Log($"end={numBack.End} letter={letBack.EndLetter}"));
            num = numBack; let = letBack; date = layout.Inputs.First(i => i.IsDate);
            num.End = 8; let.EndLetter = "H";    // numbers down first: 300 numbers leave room for 3 letters only
            num.Start = 998; num.End = 999;
            num.AdvanceToNextRun();
            Check("and at 999 there is no next number", num.Start == 998 && num.End == 999);
            num.Start = 1; num.End = 8;

            // ---- 7. The date follows today until one is picked ----
            Check("the Date field starts on today", date.Date == new DateTime(2026, 12, 1) && !date.DatePicked);
            PrintInputViewModel.Today = () => new DateTime(2026, 12, 2);
            layout.FollowToday();
            Check("left open overnight, the Date field moves to the new day", date.Date == new DateTime(2026, 12, 2) && !date.DatePicked || Log(date.Date.ToString("d")));
            date.Date = new DateTime(2026, 11, 20);           // the user picks a date
            PrintInputViewModel.Today = () => new DateTime(2026, 12, 3);
            layout.FollowToday();
            Check("a date the user picked stays", date.Date == new DateTime(2026, 11, 20) && date.DatePicked);
            PrintInputViewModel.Today = () => DateTime.Today;

            // ---- 8. The warning sign covers the top and bottom edges ----
            ResolvedLabel One(double y) => new()
            {
                Fields = new[] { new ResolvedField("AB", RowAlignment.Left, 0, y, 4, "Segoe UI", 8, "Regular") },
                Counter = new SlideCounter(1, null),
            };
            Check("text inside the label is not flagged", !renderer.Render(One(10), 22, 22, 300).Overflowed);
            Check("text cut off at the bottom edge is flagged", renderer.Render(One(52), 22, 22, 300).Overflowed);

            // ---- 9. What stops a batch is said in the status bar ----
            Pump(400);
            bar.Clear();
            layout.SelectedTemplate = state.Templates.First(t => t.Name == "Empty");
            Pump(400);
            Check("a template with no fields is reported in the status bar",
                  bar.IsProblem && bar.Text == "Error: template has no fields" || Log(bar.Text));
            layout.SelectedTemplate = state.Templates.First(t => t.Name == "Dated");
            Pump(400);

            // ---- C19: a printer that refuses a slide, and one that cannot be reached ----
            var three = Enumerable.Range(1, 3).Select(n => LabelComposer.Resolve(dated, new SessionInfo(), new SlideCounter(n, null))).ToList();
            queue.Enqueue(three);
            print.FailIndex = 2;
            var batch = queue.PrintAllCommand.ExecuteAsync(null);
            while (!batch.IsCompleted) PumpOnce();
            Check("a refused slide still leaves the queue with the others", queue.Items.Count == 0 && history.Entries.Count == 3);
            Check("it is marked failed on History", history.Entries.Count(e => e.Failed) == 1 && history.Entries[1].Failed);
            Check("the status bar counts the failure", bar.IsProblem && bar.Text == "Error: 1 of 3 slides failed" || Log(bar.Text));
            print.FailIndex = 0;
            print.ThrowOnStart = true;
            queue.Enqueue(three);
            batch = queue.PrintAllCommand.ExecuteAsync(null);
            while (!batch.IsCompleted) PumpOnce();
            Check("a printer that cannot be reached leaves the queue as it was", queue.Items.Count == 3 && history.Entries.Count == 3);
            Check("and says no printer is connected", bar.IsProblem && bar.Text == WindowsPrintService.NoPrinter || Log(bar.Text));
            Check("the print buttons work again afterwards", queue.PrintAllCommand.CanExecute(null));
            print.ThrowOnStart = false;

            // ---- 16. History holds the newest 999 slides ----
            var big = new HistoryViewModel(null, new StatusBar());
            for (int n = 1; n <= 1005; n++)
                big.Add(LabelComposer.Resolve(dated, new SessionInfo(), new SlideCounter(n % 999 + 1, null)), new SlidePrintResult(true, ""), null);
            Check("History keeps 999 entries at most", big.Entries.Count == 999 || Log("entries: " + big.Entries.Count));
            Check("and the ones dropped are the oldest", big.Entries.Count > 0 && big.Entries[^1].Label.Counter.Number == 1005 % 999 + 1);

            // ---- 22. Refresh reads the printer list without a status line ----
            var settingsVm = new SettingsViewModel(state, print, new AppUpdater(state, new Version(0, 0, 1)), bar);
            bar.Clear();
            settingsVm.RefreshPrintersCommand.Execute(null);
            Check("Refresh leaves the status bar alone", bar.Text == "" || Log(bar.Text));
            Check("Settings lists the templates, damaged ones included", settingsVm.TemplateChoices.Any(t => t.IsDamaged) && settingsVm.TemplateChoices.Any(t => t.Name == "Dated"));

            // ---- The three screens that list templates load with their new row style ----
            // (a missing style or template resource only fails when the screen is first shown)
            bool Loads(FrameworkElement view)
            {
                try
                {
                    view.Measure(new Size(1200, 780));
                    view.Arrange(new Rect(0, 0, 1200, 780));
                    view.UpdateLayout();
                    return true;
                }
                catch (Exception ex) { return Log(ex.GetType().Name + ": " + ex.Message); }
            }
            var settingsView = new Quill.App.Views.SettingsView { DataContext = settingsVm };
            Check("the Settings screen loads", Loads(settingsView));
            // Its column got its width from the folder panel's text and shrank to half when that
            // panel was removed; the printer list must keep room for a printer's name.
            var printerList = Child<ComboBox>(settingsView);
            Check("the Settings column keeps its width", printerList is not null && printerList.ActualWidth >= 500 || Log($"printer list is {printerList?.ActualWidth:0} wide"));
            Check("the Layout screen loads", Loads(new Quill.App.Views.PrintView { DataContext = layout }));
            Check("the Template Designer screen loads", Loads(new Quill.App.Views.TemplateDesignerView { DataContext = designer }));

            // ---- C19: undo after an add, a resize and a group move ----
            designer.SelectedTemplate = state.Templates.First(t => t.Name == "Dated");
            int n0 = designer.Fields.Count;
            designer.AddCommand.Execute(null);
            designer.CommitUndoPoint();
            bool added = designer.Fields.Count == n0 + 1;
            designer.UndoCommand.Execute(null);
            Check("an added field can be undone", added && designer.Fields.Count == n0);
            designer.RedoCommand.Execute(null);
            Check("and redone", designer.Fields.Count == n0 + 1);
            designer.UndoCommand.Execute(null);

            FieldViewModel NumF() => designer.Fields.First(f => f.Field == FieldRef.SlideNumber);
            FieldViewModel LetF() => designer.Fields.First(f => f.Field == FieldRef.SlideLetter);
            int w0 = NumF().WidthChars;
            bool resized = designer.TryResize(NumF(), NumF().X, w0 + 1);   // one more still clears the letter beside it
            designer.CommitUndoPoint();
            designer.UndoCommand.Execute(null);
            Check("a resize can be undone", resized && NumF().WidthChars == w0 || Log($"resized={resized} w={NumF().WidthChars}"));

            double ny = NumF().Y, ly = LetF().Y;
            bool moved = designer.TryMoveGroup(new[] { NumF(), LetF() }, 0, 16);
            designer.CommitUndoPoint();
            bool wasMoved = NumF().Y > ny && LetF().Y > ly;
            designer.UndoCommand.Execute(null);
            Check("a group move can be undone as one step", moved && wasMoved && NumF().Y == ny && LetF().Y == ly || Log($"moved={moved} y={NumF().Y},{LetF().Y}"));

            // ---- 14. One redo shortcut ----
            Check("Ctrl+Z undoes and Ctrl+Y redoes",
                  ReferenceEquals(Quill.App.Views.TemplateDesignerView.ShortcutCommand(designer, System.Windows.Input.Key.Z, false), designer.UndoCommand)
                  && ReferenceEquals(Quill.App.Views.TemplateDesignerView.ShortcutCommand(designer, System.Windows.Input.Key.Y, false), designer.RedoCommand));
            Check("Ctrl+Shift+Z does nothing", Quill.App.Views.TemplateDesignerView.ShortcutCommand(designer, System.Windows.Input.Key.Z, true) is null);

            // ---- 11. The message for fields pulled inside the label ----
            var wide = new LabelTemplate { Name = "Wide" };
            wide.Fields.Add(Fld(FieldRef.Initials, 0, 0, 3, "INT"));
            wide.Fields.Add(Fld(FieldRef.SlideLetter, 70, 0, 1, "A"));    // off a 22 mm label
            provider.SaveTemplate(wide);
            state.ReloadTemplates();
            Quill.App.Views.QuillDialog.ConfirmOverride = (_, _) => true;
            designer.SelectedTemplate = state.Templates.First(t => t.Name == "Wide");
            Check("fields pulled inside the label are a red Error: message", bar.IsProblem && bar.Text == "Error: fields outside label" || Log(bar.Text));
            Check("its tooltip says how many were pulled inside", bar.Detail.Contains("1 field") && bar.Detail.Contains("pulled inside") || Log(bar.Detail));

            // ---- 13. Deleting the default template leaves the default empty ----
            var asDefault = state.Settings.Clone();
            asDefault.DefaultTemplateName = "Wide";
            state.SaveSettings(asDefault);
            designer.DeleteCommand.Execute(null);
            Quill.App.Views.QuillDialog.ConfirmOverride = null;
            Check("deleting the default template leaves the default empty",
                  !state.Templates.Any(t => t.Name == "Wide") && state.Settings.DefaultTemplateName == "" || Log("default: " + state.Settings.DefaultTemplateName));
            Check("Layout still has a template to open on", state.DefaultTemplate is { IsUsable: true });
        }
        finally
        {
            PrintInputViewModel.Today = () => DateTime.Today;
            Quill.App.Views.QuillDialog.ConfirmOverride = null;
            try { Directory.Delete(root, true); } catch { }
        }

        Console.WriteLine($"\n{pass} passed, {fail} failed");
        return fail == 0 ? 0 : 1;
    }
}
