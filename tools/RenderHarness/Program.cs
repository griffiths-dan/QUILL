using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Quill.App.Services;
using Quill.Core.Models;
using Quill.Core.Services;

// Usage:
//   RenderHarness <storageRoot> <out.png> [templateName]      — render one label (the print path)
//   RenderHarness calendar <out.png>                           — render a themed Calendar control
//   RenderHarness canvas <storageRoot> <out.png> [templateName] — render the designer canvas
//   RenderHarness help <storageRoot> <out.png> [page]          — the window with the Help book on page N (0 = cover)
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        bool selfContainedTest = args.Length == 1 && args[0] is "flowtest" or "designertest" or "canvastest" or "updatetest" or "reviewtest";
        if (args.Length < 2 && !selfContainedTest)
        {
            Console.Error.WriteLine("usage: RenderHarness <storageRoot>|calendar|canvas <out.png> [templateName]");
            return 2;
        }

        if (args[0] == "calibration")
        {
            var st = new Quill.Core.Models.AppSettings { StorageRoot = Path.GetDirectoryName(Path.GetFullPath(args[1]))! };
            var bmp = Quill.App.Services.CalibrationSlide.Render(st);
            var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
            enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
            using var cfs = File.Create(args[1]);
            enc.Save(cfs);
            Console.WriteLine("calibration rendered");
            return 0;
        }
        if (args[0] == "calendar") return RenderCalendar(args[1]);
        if (args[0] == "canvas") return RenderCanvas(args[1..]);
        if (args[0] == "designer") return RenderDesigner(args[1..]);
        if (args[0] == "settings") return RenderSettings(args[1..]);
        if (args[0] == "printview") return RenderPrintView(args[1..]);
        if (args[0] == "queuehistory") return RenderQueueAndHistory(args[1..]);
        if (args[0] == "help") return RenderHelp(args[1..]);
        if (args[0] == "flowtest") return FlowTest(args[1..]);
        if (args[0] == "designertest") return DesignerTest(args[1..]);
        if (args[0] == "canvastest") return CanvasTest(args[1..]);
        if (args[0] == "updatetest") return UpdateTest();
        if (args[0] == "reviewtest") return ReviewTest.Run();
        return RenderLabel(args);
    }

    // Self-update from the shared Quill folder, end to end against scratch copies: the
    // newer zip is found, its Quill.exe is pulled out, the version baked into it is
    // checked against the zip's name, the installed exe is swapped (old copy kept as
    // Quill.previous.exe), and a mis-named or exe-less zip leaves the install untouched.
    // The versioned exe is the Quill.exe apphost stub beside this harness (same version
    // resources as the real build); the "installed" copy is this harness's own exe.
    private static int UpdateTest()
    {
        int pass = 0, fail = 0;
        void Check(string name, bool ok) { Console.WriteLine((ok ? "PASS " : "FAIL ") + name); if (ok) pass++; else fail++; }
        static Version FileVer(string exe)
        {
            var i = System.Diagnostics.FileVersionInfo.GetVersionInfo(exe);
            return new Version(i.FileMajorPart, i.FileMinorPart, i.FileBuildPart);
        }

        var stub = Path.Combine(AppContext.BaseDirectory, "Quill.exe");
        var self = Environment.ProcessPath!;
        if (!File.Exists(stub)) { Console.WriteLine("FAIL Quill.exe apphost stub not found beside the harness"); return 1; }
        var stubVersion = FileVer(stub);
        Check($"stub carries a real version ({stubVersion})", stubVersion > new Version(0, 0, 0));

        var scratch = Path.Combine(Path.GetTempPath(), "quill-updatetest-" + Guid.NewGuid().ToString("N"));
        var root = Path.Combine(scratch, "Quill");
        var versions = Path.Combine(root, "App Versions");
        var install = Path.Combine(scratch, "Install");
        foreach (var d in new[] { Path.Combine(root, LocalFolderStorageProvider.SettingsFolderName),
                                  Path.Combine(root, LocalFolderStorageProvider.TemplatesFolderName), versions, install })
            Directory.CreateDirectory(d);
        Environment.SetEnvironmentVariable("QUILL_STORAGE_ROOT", root);

        void MakeZip(string name, bool withExe)
        {
            var path = Path.Combine(versions, name);
            using var zip = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Create);
            var readme = zip.CreateEntry("Quill/INSTALL.txt");
            using (var w = new StreamWriter(readme.Open())) w.Write("test payload");
            if (withExe) System.IO.Compression.ZipFileExtensions.CreateEntryFromFile(zip, stub, "Quill/Quill.exe");
        }
        var goodName = $"Quill_v{stubVersion}_2026-09-21.zip";
        MakeZip(goodName, withExe: true);
        MakeZip("Quill_v9.9.9_2026-09-21.zip", withExe: true);      // name lies about the version
        MakeZip("Quill_v9.9.8_2026-09-21.zip", withExe: false);     // no exe inside

        var installed = Path.Combine(install, "Quill.exe");
        File.Copy(self, installed);
        var previous = Path.Combine(install, "Quill.previous.exe");
        File.WriteAllText(previous, "older rollback copy");
        long installedSize = new FileInfo(installed).Length;

        try
        {
            var state = new AppState();
            state.Initialize();
            var updater = new AppUpdater(state, new Version(0, 0, 1));
            var messages = new List<string>();
            var progress = new Progress<string>(messages.Add);

            var check = updater.CheckAsync().GetAwaiter().GetResult();
            Check("folder reachable", check.FolderReachable);
            Check("newest build in folder is the lying v9.9.9 zip", check.NewestInFolder?.Version == new Version(9, 9, 9));
            Check("it is offered as newer than v0.0.1", check.Newer?.Version == new Version(9, 9, 9));

            // 1. Mis-named zip: the exe inside reports another version → refused, nothing changed.
            var lying = check.Newer!;
            var err = updater.ApplyAsync(lying, progress, installed, launch: false).GetAwaiter().GetResult();
            Check("mis-named zip refused", err is not null && err.Contains("reports v" + stubVersion));
            Check("installed exe untouched after refusal", new FileInfo(installed).Length == installedSize);
            Check("no Quill.new.exe left behind", !File.Exists(Path.Combine(install, "Quill.new.exe")));

            // 2. Zip without Quill.exe → refused.
            var exeless = UpdateScanner.ListBuilds(root).First(b => b.Version == new Version(9, 9, 8));
            err = updater.ApplyAsync(exeless, progress, installed, launch: false).GetAwaiter().GetResult();
            Check("exe-less zip refused", err is not null && err.Contains("does not contain Quill.exe"));
            Check("installed exe still untouched", new FileInfo(installed).Length == installedSize);

            // 3. The honest zip: swap happens, old copy becomes the rollback, staged copy cleaned up.
            var honest = UpdateScanner.ListBuilds(root).First(b => b.Version == stubVersion);
            messages.Clear();
            err = updater.ApplyAsync(honest, progress, installed, launch: false).GetAwaiter().GetResult();
            System.Threading.Thread.Sleep(50);   // Progress<T> posts through the sync context
            Check("honest zip installs (no error)", err is null);
            Check("installed Quill.exe is now the new build", File.Exists(installed) && FileVer(installed) == stubVersion
                                                              && new FileInfo(installed).Length == new FileInfo(stub).Length);
            Check("old exe kept as Quill.previous.exe", File.Exists(previous) && new FileInfo(previous).Length == installedSize);
            Check("no Quill.new.exe left behind", !File.Exists(Path.Combine(install, "Quill.new.exe")));
            Check("staged zip removed from temp", !File.Exists(Path.Combine(Path.GetTempPath(), "Quill", goodName)));
            Check("progress reported the fetch and install", messages.Any(m => m.StartsWith("Fetching")) && messages.Contains("Installing…"));
        }
        finally
        {
            try { Directory.Delete(scratch, recursive: true); } catch { }
        }

        Console.WriteLine($"{pass} passed, {fail} failed");
        return fail == 0 ? 0 : 1;
    }

    // Drives the designer canvas's real pointer path (PressAt / DragTo / Release, with
    // the real mouse capture) in an off-screen window: drags and resizes must COMMIT
    // (2026-09-17 regression: releasing the capture wiped the drag before the commit),
    // the panel values track live, and the alignment guides snap. PASS/FAIL lines.
    private static int CanvasTest(string[] args)
    {
        int pass = 0, fail = 0;
        void Check(string name, bool ok) { Console.WriteLine((ok ? "PASS " : "FAIL ") + name); if (ok) pass++; else fail++; }
        bool Near(double? a, double b, double eps = 0.011) => a is { } v && Math.Abs(v - b) <= eps;   // nullable: the panel's Edit* values

        var root = args.Length > 0 ? args[0]
            : Path.Combine(Path.GetTempPath(), "quill-canvastest-" + Guid.NewGuid().ToString("N"));
        bool ownsRoot = !Directory.Exists(root);   // only a folder this run creates is deleted afterwards — never a real storage root
        Directory.CreateDirectory(root);
        Environment.SetEnvironmentVariable("QUILL_STORAGE_ROOT", root);
        _ = new Application();

        TemplateField Fld(FieldRef r, double x, double y, int w, string text) => new()
        { Kind = RowItemKind.Field, Field = r, X = x, Y = y, WidthChars = w, DefaultText = text, FontFamily = "Segoe UI", FontSize = 8 };

        var provider = new LocalFolderStorageProvider(root);
        var solo = new LabelTemplate { Name = "Solo" };
        solo.Fields.Add(Fld(FieldRef.Initials, 0, 0, 3, "INT"));
        provider.SaveTemplate(solo);
        var trio = new LabelTemplate { Name = "Trio" };
        trio.Fields.Add(Fld(FieldRef.SlideLetter, 0, 0, 2, "A"));
        trio.Fields.Add(Fld(FieldRef.Initials, 12, 20, 3, "INT"));
        trio.Fields.Add(Fld(FieldRef.SlideNumber, 0, 40, 3, "001"));
        provider.SaveTemplate(trio);
        var pair = new LabelTemplate { Name = "Pair" };
        pair.Fields.Add(Fld(FieldRef.Initials, 0, 0, 3, "INT"));
        pair.Fields.Add(Fld(FieldRef.SlideNumber, 10.5, 30, 3, "001"));
        provider.SaveTemplate(pair);
        var legalTpl = new LabelTemplate { Name = "Legal" };
        legalTpl.Fields.Add(Fld(FieldRef.SlideLetter, 0, 0, 3, "A"));
        legalTpl.Fields.Add(Fld(FieldRef.Initials, 40, 0, 3, "INT"));
        legalTpl.Fields.Add(Fld(FieldRef.SlideNumber, 19, 30, 3, "001"));
        provider.SaveTemplate(legalTpl);

        var state = new Quill.App.Services.AppState();
        state.Initialize();
        var vm = new Quill.App.ViewModels.TemplateDesignerViewModel(state, new WpfLabelRenderer());
        vm.GridSizePt = 4;
        vm.SnapOn = true;

        var canvas = new Quill.App.Views.LabelCanvasControl { DataContext = vm };
        var window = new Window
        {
            Content = canvas, Width = 700, Height = 640, Left = -4000, Top = -4000,
            WindowStyle = WindowStyle.None, ShowActivated = false, ShowInTaskbar = false,
        };
        window.Show();
        Pump(250);

        Rect BoxPt(Quill.App.ViewModels.FieldViewModel f) => vm.BoxPt(f);
        Point Center(Quill.App.ViewModels.FieldViewModel f)
        {
            var r = BoxPt(f);
            return new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
        }
        // Press at a point (pt), drag by a delta (pt) in two steps; returns with the button still down.
        void PressDrag(Point fromPt, double dxPt, double dyPt, bool alt = false)
        {
            canvas.PressAt(canvas.ControlPointForPt(fromPt.X, fromPt.Y), false, false);
            canvas.DragTo(canvas.ControlPointForPt(fromPt.X + dxPt / 2, fromPt.Y + dyPt / 2), alt);
            canvas.DragTo(canvas.ControlPointForPt(fromPt.X + dxPt, fromPt.Y + dyPt), alt);
        }

        // ---- Solo: label center line
        vm.SelectedTemplate = state.Templates.First(t => t.Name == "Solo");
        Pump(100);
        var s = vm.Fields[0];
        vm.GuidesOn = true;
        double centerX = vm.UsableWPt / 2;
        PressDrag(Center(s), centerX - 1 - Center(s).X, 0);   // center ends 1 pt short of the label's center line
        // Windows refuses mouse capture when there is no foreground window (screen off,
        // idle session). The drag logic is still exercised; only the checks that need the
        // real capture are skipped — loudly, because they guard the 2026-09-17 regression.
        bool osCapture = canvas.IsMouseCaptured;
        int skipped = 0;
        void Skip(string name) { Console.WriteLine("SKIP " + name + " (Windows refused mouse capture - re-run with the desktop active)"); skipped++; }
        if (osCapture) Check("mouse capture held during a drag", true); else Skip("mouse capture held during a drag");
        var soloGuides = vm.MoveGuides(vm.BeginAlign(new[] { s }, s), (vm.EditX ?? s.X) - s.X, 0);
        Check("guide line shown on the label's vertical center", soloGuides.Any(g => g.Vertical && Near(g.Pt, centerX, 0.06)) || Log(string.Join(", ", soloGuides)));
        canvas.Release();
        Check("drag snaps a field's center onto the label's center line", Near(Center(s).X, centerX) || Log($"center {Center(s).X:0.###} vs {centerX:0.###}"));
        Check("capture released after the drop", !canvas.IsMouseCaptured);

        // ---- Trio
        vm.IsDirty = false;   // skip the discard dialog (no theme in the harness)
        vm.SelectedTemplate = state.Templates.First(t => t.Name == "Trio");
        Pump(100);
        var a = vm.Fields.First(f => f.DisplayName == "Slide Letter");
        var b2 = vm.Fields.First(f => f.DisplayName == "Initials");
        var c = vm.Fields.First(f => f.DisplayName == "Slide Number");

        // Plain drag, guides off: commits on the grid, panel values live
        vm.GuidesOn = false;
        PressDrag(Center(b2), 8, 4);
        Check("panel X/Y track the drag live", Near(vm.EditX, 20) && Near(vm.EditY, 24) && b2.X == 12 || Log($"EditX={vm.EditX} EditY={vm.EditY} X={b2.X}"));
        canvas.Release();
        Check("drag commits on release (grid-snapped)", Near(b2.X, 20) && Near(b2.Y, 24) || Log($"X={b2.X} Y={b2.Y}"));
        Check("panel shows the committed values", Near(vm.EditX, b2.X) && Near(vm.EditY, b2.Y));

        // A canvas drag is one undo step (review 2026-11-30, C19: only view-model moves were checked).
        // Undo and redo rebuild the field objects, so the three are fetched again afterwards.
        vm.CommitUndoPoint();
        vm.UndoCommand.Execute(null);
        var b2Undone = vm.Fields.First(f => f.DisplayName == "Initials");
        Check("a canvas drag can be undone", Near(b2Undone.X, 12) && Near(b2Undone.Y, 20) || Log($"X={b2Undone.X} Y={b2Undone.Y}"));
        vm.RedoCommand.Execute(null);
        a = vm.Fields.First(f => f.DisplayName == "Slide Letter");
        b2 = vm.Fields.First(f => f.DisplayName == "Initials");
        c = vm.Fields.First(f => f.DisplayName == "Slide Number");
        Check("and redone", Near(b2.X, 20) && Near(b2.Y, 24) || Log($"X={b2.X} Y={b2.Y}"));
        vm.SelectOnly(b2);
        Pump(100);

        // Arrow keys nudge the selection (one grid step; Shift = 1 pt) and leave it where it started
        canvas.NudgeKey(System.Windows.Input.Key.Right, shift: false);
        canvas.NudgeKey(System.Windows.Input.Key.Down, shift: true);
        Check("arrow keys nudge: Right = grid step, Shift+Down = 1 pt", Near(b2.X, 24) && Near(b2.Y, 25) || Log($"X={b2.X} Y={b2.Y}"));
        canvas.NudgeKey(System.Windows.Input.Key.Left, shift: false);
        canvas.NudgeKey(System.Windows.Input.Key.Up, shift: true);
        Check("arrow keys nudge back: Left and Shift+Up", Near(b2.X, 20) && Near(b2.Y, 24) || Log($"X={b2.X} Y={b2.Y}"));
        Check("other keys are not nudges", !canvas.NudgeKey(System.Windows.Input.Key.A, shift: false));

        // Right-edge resize commits, width live
        var rb = BoxPt(b2);
        double charPt = rb.Width / b2.WidthChars;
        canvas.PressAt(canvas.ControlPointForPt(rb.Right - 0.3, rb.Y + rb.Height / 2), false, false);
        canvas.DragTo(canvas.ControlPointForPt(rb.Right + charPt, rb.Y + rb.Height / 2));
        canvas.DragTo(canvas.ControlPointForPt(rb.Right + 2 * charPt, rb.Y + rb.Height / 2));
        Check("panel WIDTH tracks the resize live", vm.EditWidthChars == 5 && b2.WidthChars == 3 || Log($"Edit={vm.EditWidthChars} w={b2.WidthChars}"));
        canvas.Release();
        Check("right-edge resize commits", b2.WidthChars == 5 && Near(b2.X, 20) || Log($"w={b2.WidthChars} X={b2.X}"));

        // Left-edge resize keeps the right edge
        rb = BoxPt(b2);
        canvas.PressAt(canvas.ControlPointForPt(rb.Left + 0.3, rb.Y + rb.Height / 2), false, false);
        canvas.DragTo(canvas.ControlPointForPt(rb.Left + charPt, rb.Y + rb.Height / 2));
        canvas.DragTo(canvas.ControlPointForPt(rb.Left + 2 * charPt, rb.Y + rb.Height / 2));
        canvas.Release();
        Check("left-edge resize commits, right edge stays put", b2.WidthChars == 3 && Near(BoxPt(b2).Right, rb.Right, 0.05) || Log($"w={b2.WidthChars} right {BoxPt(b2).Right:0.##} vs {rb.Right:0.##}"));

        // Guides: another field's edge beats the grid
        vm.GuidesOn = true;
        b2.X = 30.5;   // typed: off the grid on purpose
        PressDrag(Center(c), 30, 0);
        canvas.Release();
        Check("guide snap: left edges align off-grid", Near(c.X, 30.5) && Near(c.Y, 40) || Log($"X={c.X} Y={c.Y}"));

        // Guides off: same drag lands on the grid
        vm.TryMove(c, 0, 40);
        vm.GuidesOn = false;
        PressDrag(Center(c), 30, 0);
        canvas.Release();
        Check("guides off: the grid decides", Near(c.X, 32) || Near(c.X, 28) || Log($"X={c.X}"));
        vm.TryMove(c, 0, 40);

        // Flush placement: A's right edge snaps onto B's left edge in the same row and is accepted
        vm.GuidesOn = true;
        double aW = BoxPt(a).Width;
        PressDrag(Center(a), 30.5 - aW - 0.6, 24);
        canvas.Release();
        Check("flush edge-to-edge drop is accepted", Near(BoxPt(a).Right, 30.5, 0.02) && Near(a.Y, 24) || Log($"right={BoxPt(a).Right:0.###} Y={a.Y} status={vm.Status.Text}"));
        Check("touching boxes are not a layout problem", !vm.HasLayoutProblems(out var prob) || Log(prob));

        // A drop onto another field is still refused, and the panel falls back
        double cx0 = c.X, cy0 = c.Y;
        vm.GuidesOn = false;
        PressDrag(Center(c), Center(b2).X - Center(c).X, Center(b2).Y - Center(c).Y);
        canvas.Release();
        Check("overlapping drop refused, field and panel unchanged", c.X == cx0 && c.Y == cy0 && Near(vm.EditX, cx0) && vm.Status.Text.Contains("overlap") && vm.Status.IsProblem || Log($"X={c.X} Y={c.Y} {vm.Status.Text}"));

        // Group drag commits
        vm.SelectOnly(a);
        vm.ClickSelect(b2, shift: false, ctrl: true);
        double ax = a.X, bx = b2.X;
        PressDrag(Center(b2), 0, -12);
        Check("group drag: panel tracks the primary", Near(vm.EditY, 12) || Log($"EditY={vm.EditY}"));
        canvas.Release();
        Check("group drag commits for every selected field", Near(a.Y, 12) && Near(b2.Y, 12) && Near(a.X - ax, b2.X - bx) && vm.SelectionCount == 2 /* X may shift together: the grabbed field was off-grid */ || Log($"a.Y={a.Y} b.Y={b2.Y} sel={vm.SelectionCount}"));

        // Lost capture abandons the press
        vm.SelectOnly(c);
        PressDrag(Center(c), 20, 0);
        canvas.ReleaseMouseCapture();   // what a dialog or Alt+Tab does
        if (!osCapture) { canvas.PressAt(new Point(-50, -50), false, false); Skip("lost capture abandons the drag"); }   // end the press some other way
        canvas.Release();
        if (osCapture) Check("lost capture abandons the drag", c.X == cx0 && Near(vm.EditX, cx0) || Log($"X={c.X}"));

        // Alt ignores the guides for this drag: the grid line inside a guide's pull is reachable
        vm.IsDirty = false;
        vm.SelectedTemplate = state.Templates.First(t => t.Name == "Pair");
        Pump(100);
        vm.GuidesOn = true;
        var p1 = vm.Fields.First(f => f.DisplayName == "Initials");
        PressDrag(Center(p1), 11, 0);
        canvas.Release();
        Check("guides pull a nearby drop onto the other field's edge", Near(p1.X, 10.5) || Log($"X={p1.X}"));
        vm.TryMove(p1, 0, 0);
        PressDrag(Center(p1), 11, 0, alt: true);
        canvas.Release();
        Check("Alt-drag ignores the guides and lands on the grid", Near(p1.X, 12) || Log($"X={p1.X}"));

        // A guide never pulls a box into a refused spot while a legal one is in reach
        vm.IsDirty = false;
        vm.SelectedTemplate = state.Templates.First(t => t.Name == "Legal");
        Pump(100);
        var la = vm.Fields.First(f => f.DisplayName == "Slide Letter");
        var lb = vm.Fields.First(f => f.DisplayName == "Initials");
        la.X = Math.Round(20 - vm.BoxPt(la).Width, 2);   // A's right edge at 20; C's left edge (other row) at 19
        PressDrag(Center(lb), 19.4 - lb.X, 0);
        canvas.Release();
        Check("alignment skips a target that would overlap and takes the flush one", Near(lb.X, 20, 0.02) || Log($"X={lb.X} status={vm.Status.Text}"));

        window.Close();
        if (ownsRoot) try { Directory.Delete(root, true); } catch { }
        Console.WriteLine($"\n{pass} passed, {fail} failed" + (skipped > 0 ? $", {skipped} skipped" : ""));
        return fail == 0 ? 0 : 1;
    }

    // Drives the real view models through the Layout -> Queue -> History pipeline,
    // exercising the same wiring App.xaml.cs builds. Prints PASS/FAIL lines.
    private static int FlowTest(string[] args)
    {
        int pass = 0, fail = 0;
        void Check(string name, bool ok) { Console.WriteLine((ok ? "PASS " : "FAIL ") + name); if (ok) pass++; else fail++; }

        var root = args.Length > 0 ? args[0]
            : Path.Combine(Path.GetTempPath(), "quill-flowtest-" + Guid.NewGuid().ToString("N"));
        bool ownsRoot = !Directory.Exists(root);   // never delete a folder this run did not create
        Directory.CreateDirectory(root);
        Environment.SetEnvironmentVariable("QUILL_STORAGE_ROOT", root);
        _ = new Application();

        var provider = new LocalFolderStorageProvider(root);
        var tpl = new LabelTemplate { Name = "Flow" };
        tpl.Fields.Add(new TemplateField { Kind = RowItemKind.Field, Field = FieldRef.AnimalId, X = 0, Y = 0, WidthChars = 6, DefaultText = "Animal ID", FontFamily = "Segoe UI", FontSize = 8 });
        tpl.Fields.Add(new TemplateField { Kind = RowItemKind.Field, Field = FieldRef.SlideNumber, X = 0, Y = 12, WidthChars = 3, DefaultText = "001", FontFamily = "Segoe UI", FontSize = 8 });
        tpl.Fields.Add(new TemplateField { Kind = RowItemKind.Field, Field = FieldRef.SlideLetter, X = 20, Y = 12, WidthChars = 1, DefaultText = "A", FontFamily = "Segoe UI", FontSize = 8 });
        provider.SaveTemplate(tpl);

        var state = new Quill.App.Services.AppState();
        state.Initialize();
        var renderer = new WpfLabelRenderer();
        var print = new PngPrintService(renderer, () => state.Settings);
        var history = new Quill.App.ViewModels.HistoryViewModel();
        var queue = new Quill.App.ViewModels.PrintQueueViewModel(state, renderer, print, history);
        var layout = new Quill.App.ViewModels.PrintViewModel(state, renderer, queue);
        history.EnqueueReprints = labels => queue.Enqueue(labels);

        Check("template loaded on Layout", layout.SelectedTemplate?.Name == "Flow");
        Check("inputs generated (AnimalId + Number + Letter)", layout.Inputs.Count == 3);

        foreach (var i in layout.Inputs)
        {
            if (i.Kind == Quill.App.ViewModels.PrintInputKind.Text) { i.Text = "M99"; i.Touched = true; }   // typed = clicked into first
            if (i.Kind == Quill.App.ViewModels.PrintInputKind.NumberCounter) { i.Start = 1; i.End = 2; }
            if (i.Kind == Quill.App.ViewModels.PrintInputKind.LetterCounter) { i.StartLetter = "A"; i.EndLetter = "H"; }
        }
        System.Threading.Thread.Sleep(400);
        PumpOnce();

        layout.SendToQueueCommand.Execute(null);
        Check("16 slides queued (2x8 set mode)", queue.Items.Count == 16);
        Check("first queued is 1A", queue.Items.Count > 0 && queue.Items[0].CounterText == "1A");
        Check("last queued is 2H", queue.Items.Count > 0 && queue.Items[^1].CounterText == "2H");

        // Next batch (the user, 2026-11-15): after Send the typed text stays and the slide
        // numbers move on to the next unused run of the same length; letters stay put.
        var numIn = layout.Inputs.First(i => i.Kind == Quill.App.ViewModels.PrintInputKind.NumberCounter);
        var letIn = layout.Inputs.First(i => i.Kind == Quill.App.ViewModels.PrintInputKind.LetterCounter);
        var txtIn = layout.Inputs.First(i => i.Kind == Quill.App.ViewModels.PrintInputKind.Text);
        Check("after Send the slide numbers move to the next set (3 to 4)", numIn.Start == 3 && numIn.End == 4 && numIn.Range == 2 || Log($"start={numIn.Start} end={numIn.End} count={numIn.Range}"));
        Check("after Send the letters and the typed text stay", letIn.StartLetter == "A" && letIn.EndLetter == "H" && txtIn.Text == "M99" && txtIn.Touched);

        var task = queue.PrintAllCommand.ExecuteAsync(null);
        while (!task.IsCompleted) PumpOnce();   // the print loop yields to the dispatcher between slides
        task.GetAwaiter().GetResult();
        Check("queue empty after Print All", queue.Items.Count == 0);
        Check("history has 16 entries", history.Entries.Count == 16);
        var mp = Path.Combine(root, "mock-print");
        int pngs = Directory.Exists(mp) ? Directory.GetDirectories(mp).Sum(b => Directory.GetFiles(b, "*.png").Length) : 0;
        Check("16 PNGs written to mock-print", pngs == 16);

        Check("history toolbar idle", history.SelectToggleText == "Select All" && history.ReprintText == "Reprint Selected (0)"
                                       && !history.ReprintCommand.CanExecute(null) && history.ClearHistoryCommand.CanExecute(null));
        history.UpdateSelection(history.Entries.Take(3));
        Check("history toolbar counts the selection", history.ReprintText == "Reprint Selected (3)" && !history.AllSelected);
        history.UpdateSelection(history.Entries);
        Check("history toggle flips once all are selected", history.AllSelected && history.SelectToggleText == "Unselect All");
        history.UpdateSelection(history.Entries.Take(3));
        history.ReprintCommand.Execute(null);
        Check("reprint added 3 back to queue", queue.Items.Count == 3);

        queue.TileClicked(queue.Items[2], false, false);
        queue.TileClicked(queue.Items[0], true, false);
        var selTask = queue.PrintSelectedCommand.ExecuteAsync(null);
        while (!selTask.IsCompleted) PumpOnce();
        selTask.GetAwaiter().GetResult();
        Check("print selected removed 2, left 1", queue.Items.Count == 1);

        // Settings (2026-11-15): each box saves on its own, so a refused value in one box never
        // keeps another from saving; the data folder is shown and cannot be changed.
        var settingsVm = new Quill.App.ViewModels.SettingsViewModel(state, print, new AppUpdater(state, new Version(0, 0, 1)));
        settingsVm.Dpi = "abc";
        Check("a wrong DPI is refused in the status bar and the old one stays",
              settingsVm.Status.IsProblem && settingsVm.Status.Text == "Error: DPI must be 72–1200" && state.Settings.Dpi == 300 || Log(settingsVm.Status.Text));
        settingsVm.PrinterName = "Flow Printer";
        Check("a printer picked while another box is wrong is still saved",
              state.Settings.PrinterName == "Flow Printer" && new LocalFolderStorageProvider(root).LoadSettings().PrinterName == "Flow Printer");
        settingsVm.LabelWidthMm = "21.5";
        Check("label width saves alone and keeps the printer",
              state.Settings.LabelWidthMm == 21.5 && state.Settings.PrinterName == "Flow Printer");
        // Changed 2026-12-01 (the user): the Settings tab no longer shows the folder at all, so
        // this now checks that Settings has no folder to show or change, and that the data is
        // still where Quill was started.
        Check("Settings offers no way to show or change the data folder",
              typeof(Quill.App.ViewModels.SettingsViewModel).GetProperty("StorageRoot") is null && state.Storage.Root == root);
        // Corrected 2026-12-01 (review C18, with the user's yes): this used to look at `root`,
        // where the template save at the top had already made the folders, so it could not
        // fail. It now starts Quill's state on a folder that holds nothing.
        var bare = Path.Combine(Path.GetTempPath(), "quill-flowtest-bare-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(bare);
        Environment.SetEnvironmentVariable("QUILL_STORAGE_ROOT", bare);
        int missingBefore = LocalFolderStorageProvider.MissingSubfolders(bare).Count;
        new Quill.App.Services.AppState().Initialize();
        Check("the data subfolders were made at launch",
              missingBefore == 2 && LocalFolderStorageProvider.MissingSubfolders(bare).Count == 0);
        Environment.SetEnvironmentVariable("QUILL_STORAGE_ROOT", root);
        try { Directory.Delete(bare, true); } catch { }

        // Review 2026-11-30 (C4): while one batch prints, a second print command must not take
        // the same slides again, and nothing may empty the queue under the running batch.
        int historyBefore = history.Entries.Count;
        history.UpdateSelection(history.Entries.Take(5));
        history.ReprintCommand.Execute(null);
        int queuedBefore = queue.Items.Count;
        queue.TileClicked(queue.Items[0], false, false);
        queue.TileClicked(queue.Items[1], true, false);
        var firstBatch = queue.PrintSelectedCommand.ExecuteAsync(null);
        Check("a batch is still printing after its first step", !firstBatch.IsCompleted);
        Check("while a batch prints, Print All, Remove Selected and Clear are off",
              !queue.PrintAllCommand.CanExecute(null) && !queue.RemoveSelectedCommand.CanExecute(null) && !queue.ClearQueueCommand.CanExecute(null));
        var secondBatch = queue.PrintAllCommand.ExecuteAsync(null);
        while (!firstBatch.IsCompleted || !secondBatch.IsCompleted) PumpOnce();
        Check("a second print command during a batch prints nothing twice",
              history.Entries.Count == historyBefore + 2 && queue.Items.Count == queuedBefore - 2
              || Log($"history +{history.Entries.Count - historyBefore}, queue {queuedBefore} -> {queue.Items.Count}"));
        Check("the print buttons come back when the batch ends", queue.PrintAllCommand.CanExecute(null) && queue.ClearQueueCommand.CanExecute(null));

        // Review 2026-11-30 (C3): a batch that does not fit the queue whole is refused whole.
        // Half a series in the queue with the slide numbers already moved on is a gap in the set.
        var filler = Enumerable.Range(1, 995 - queue.Items.Count)
            .Select(n => LabelComposer.Resolve(tpl, new SessionInfo(), new SlideCounter(n, null))).ToList();
        queue.Enqueue(filler);
        Pump(2000);   // the first Send's flash, and the preview debounce after the numbers moved on
        int startBefore = numIn.Start;
        Quill.App.Views.QuillDialog.ConfirmOverride = (_, _) => true;
        layout.SendToQueueCommand.Execute(null);   // 16 slides, room for 4
        Quill.App.Views.QuillDialog.ConfirmOverride = null;
        Check("a batch larger than the room left adds nothing", queue.Items.Count == 995 || Log($"queue {queue.Items.Count}"));
        Check("and says the queue is full", layout.Status.IsProblem && layout.Status.Text == "Error: Print Queue full" || Log(layout.Status.Text));
        Check("and leaves the slide numbers where they were", numIn.Start == startBefore || Log($"start {startBefore} -> {numIn.Start}"));
        Check("and does not flash Sending", !layout.SendText.StartsWith("Sending"));

        history.UpdateSelection(history.Entries.Take(8));
        history.ReprintCommand.Execute(null);      // 8 slides, room for 4: 4 fit, the queue says full
        Check("a reprint that only partly fits fills the queue and reports it full", queue.Items.Count == 999 && queue.Status.IsProblem && queue.Status.Text == "Error: Print Queue full");
        Check("and History does not report it as added", history.Status.Text != "4 slides added to Print Queue" || Log(history.Status.Text));

        if (ownsRoot) try { Directory.Delete(root, true); } catch { }
        Console.WriteLine($"\n{pass} passed, {fail} failed");
        return fail == 0 ? 0 : 1;
    }

    // Drives the Template Designer view model (selection rules, bounds, group moves,
    // font propagation, save/reload) and the Layout custom-field path. PASS/FAIL lines.
    private static int DesignerTest(string[] args)
    {
        int pass = 0, fail = 0;
        void Check(string name, bool ok) { Console.WriteLine((ok ? "PASS " : "FAIL ") + name); if (ok) pass++; else fail++; }

        var root = args.Length > 0 ? args[0]
            : Path.Combine(Path.GetTempPath(), "quill-designertest-" + Guid.NewGuid().ToString("N"));
        bool ownsRoot = !Directory.Exists(root);   // never delete a folder this run did not create
        Directory.CreateDirectory(root);
        Environment.SetEnvironmentVariable("QUILL_STORAGE_ROOT", root);
        _ = new Application();

        var provider = new LocalFolderStorageProvider(root);
        var tpl = new LabelTemplate { Name = "Dsg" };
        tpl.Fields.Add(new TemplateField { Kind = RowItemKind.Field, Field = FieldRef.Experiment, X = 0, Y = 0, WidthChars = 8, DefaultText = "Experiment", FontFamily = "Segoe UI", FontSize = 8 });
        tpl.Fields.Add(new TemplateField { Kind = RowItemKind.Literal, Literal = "Cortex", CustomName = "Region", X = 0, Y = 14, WidthChars = 6, DefaultText = "Cortex", FontFamily = "Segoe UI", FontSize = 8 });
        tpl.Fields.Add(new TemplateField { Kind = RowItemKind.Field, Field = FieldRef.Initials, X = 30, Y = 14, WidthChars = 3, DefaultText = "INT", FontFamily = "Segoe UI", FontSize = 8 });
        tpl.Fields.Add(new TemplateField { Kind = RowItemKind.Field, Field = FieldRef.SlideNumber, X = 0, Y = 28, WidthChars = 3, DefaultText = "001", FontFamily = "Segoe UI", FontSize = 8 });
        tpl.Fields.Add(new TemplateField { Kind = RowItemKind.Field, Field = FieldRef.SlideLetter, X = 60, Y = 28, WidthChars = 1, DefaultText = "A", FontFamily = "Segoe UI", FontSize = 8 }); // off the 22 mm label
        provider.SaveTemplate(tpl);

        var state = new Quill.App.Services.AppState();
        state.Initialize();
        var renderer = new WpfLabelRenderer();
        var vm = new Quill.App.ViewModels.TemplateDesignerViewModel(state, renderer);
        vm.SelectedTemplate = state.Templates.First(t => t.Name == "Dsg");
        System.Collections.ObjectModel.ObservableCollection<Quill.App.ViewModels.FieldViewModel> F = vm.Fields;
        Check("5 fields loaded in reading order", F.Count == 5 && F[0].DisplayName == "Experiment" && F[4].DisplayName == "Slide Letter");

        // Bounds on load
        var letter = F[4];
        var (maxX, _) = vm.ClampPosition(letter, double.MaxValue, double.MaxValue);
        Check("off-label field pulled inside on load", letter.X <= maxX + 1e-9 && letter.X < 60);
        // Wording changed 2026-12-01 (the user): red problems start with "Error:"; "pulled inside" is now the tooltip.
        Check("load with pulled field marks dirty + status", vm.IsDirty && vm.Status.Text == "Error: fields outside label" && vm.Status.Detail.Contains("pulled") && vm.Status.IsProblem);
        Check("custom field name loaded", F[1].CustomName == "Region" && F[1].DisplayName == "Region");

        // Batch 1 (review 2026-09-11): a pulled-in field that changes reading order must not crash the load
        var flip = new LabelTemplate { Name = "Flip" };
        flip.Fields.Add(new TemplateField { Kind = RowItemKind.Field, Field = FieldRef.SlideLetter, X = 22, Y = 0, WidthChars = 1, DefaultText = "A", FontFamily = "Segoe UI", FontSize = 8 });
        flip.Fields.Add(new TemplateField { Kind = RowItemKind.Field, Field = FieldRef.Experiment, X = 25, Y = 0, WidthChars = 8, DefaultText = "Experiment", FontFamily = "Segoe UI", FontSize = 8 });
        provider.SaveTemplate(flip);
        state.ReloadTemplates();
        bool flipOk = true;
        vm.IsDirty = false;   // the pull-in above left the editor dirty; skip the discard dialog (no theme in the harness)
        try { vm.SelectedTemplate = state.Templates.First(t => t.Name == "Flip"); } catch (Exception ex) { flipOk = Log(ex.GetType().Name + ": " + ex.Message); }
        Check("order-flipping pull-in loads without crashing", flipOk && vm.Fields.Count == 2 && vm.Fields.All(f => vm.BoxFor(f).Right <= vm.LabelPxW + 0.5));
        Check("fields re-sorted into reading order after pull-in", flipOk && vm.Fields[0].X <= vm.Fields[1].X);

        // Batch 1: left-edge shrink of a box flush against the right edge keeps its right edge
        var rf = vm.Fields.First(f => f.DisplayName == "Experiment");
        vm.SelectOnly(rf);
        vm.TryMove(vm.Fields.First(f => f.DisplayName == "Slide Letter"), 0, 20);   // move the letter out of the way
        var (rMax, _) = vm.ClampPosition(rf, double.MaxValue, double.MaxValue);
        vm.TryMove(rf, rMax, 0);
        double rightBefore = vm.BoxFor(rf).Right;
        bool resized = vm.TryResize(rf, rf.X + (vm.BoxFor(rf).Width - vm.BoxFor(rf, rf.X, rf.Y, 4).Width) / LabelMetrics.PtPx(vm.Dpi), 4);
        Check("left-edge shrink keeps the right edge put", resized && rf.WidthChars == 4 && Math.Abs(vm.BoxFor(rf).Right - rightBefore) < 1.0 || Log($"resized={resized} w={rf.WidthChars} right {vm.BoxFor(rf).Right:0.#} vs {rightBefore:0.#}"));

        vm.IsDirty = false;
        vm.SelectedTemplate = state.Templates.First(t => t.Name == "Dsg");
        F = vm.Fields;

        // Selection rules
        vm.ClickSelect(F[0], false, false);
        Check("plain click selects one", vm.SelectionCount == 1 && ReferenceEquals(vm.SelectedField, F[0]));
        vm.ClickSelect(F[2], false, true);
        Check("ctrl-click adds, primary = last clicked", vm.SelectionCount == 2 && ReferenceEquals(vm.SelectedField, F[2]) && vm.SelectionTitle == "2 FIELDS SELECTED");
        vm.ClickSelect(F[2], false, true);
        Check("ctrl-click on selected removes it, primary falls back", vm.SelectionCount == 1 && ReferenceEquals(vm.SelectedField, F[0]) && !F[2].IsSelected);
        vm.ClickSelect(F[3], true, false);
        Check("shift-click selects range 0..3, anchor stays primary", vm.SelectionCount == 4 && F[0].IsSelected && F[1].IsSelected && F[2].IsSelected && F[3].IsSelected && !F[4].IsSelected && ReferenceEquals(vm.SelectedField, F[0]));
        vm.ClickSelect(F[2], true, false);
        Check("shift-click on a selected field resets to it alone", vm.SelectionCount == 1 && ReferenceEquals(vm.SelectedField, F[2]));
        vm.ClearSelection();
        Check("clear selection", vm.SelectionCount == 0 && vm.SelectedField is null && vm.SelectionTitle == "NO FIELD SELECTED");

        // Group move: clamp and overlap refusal
        var expF = F.First(f => f.DisplayName == "Experiment");
        var regF = F.First(f => f.DisplayName == "Region");
        var iniF = F.First(f => f.DisplayName == "Initials");
        // Experiment (0,0) + Initials (30,14) move right together: Initials reaches the
        // edge first, so the shared delta is its remaining room; Region stays put.
        vm.ClickSelect(expF, false, false);
        vm.ClickSelect(iniF, false, true);
        double x0 = expF.X, x1 = iniF.X;
        bool moved = vm.TryMoveGroup(vm.Selected, 1000, 0);
        var (mIni, _) = vm.ClampPosition(iniF, double.MaxValue, double.MaxValue);
        Check("group move clamped to the label", moved && Math.Abs(iniF.X - mIni) < 1e-9 && Math.Abs((iniF.X - x1) - (expF.X - x0)) < 1e-9 && regF.X == 0);
        vm.TryMoveGroup(vm.Selected, -1000, 0);
        Check("group move back", expF.X == 0 && iniF.X == 30);
        vm.ClickSelect(expF, false, false);
        vm.ClickSelect(regF, false, true);
        // Move Experiment+Region group down onto Initials row -> Region would overlap Initials? Region is at x=0, Initials at x=30: no overlap. Move down 14 so Region lands on Slide Number's row at x=0 -> overlap.
        bool refused = !vm.TryMoveGroup(vm.Selected, 0, 14);
        Check("group move refused on overlap", refused && regF.Y == 14);

        // Font propagation and clamp (edits go through the PRIMARY, as the panel does)
        var primary = vm.SelectedField!;
        var other = ReferenceEquals(primary, expF) ? regF : expF;
        primary.FontSize = 12;
        Check("font size propagates to selection", other.FontSize == 12 && iniF.FontSize == 8);
        primary.FontSize = 40;
        Check("font size clamped to 24 on both", primary.FontSize == 24 && other.FontSize == 24);
        primary.FontSize = 8;
        primary.Justify = RowAlignment.Right;
        Check("justify propagates", other.Justify == RowAlignment.Right);
        primary.Justify = RowAlignment.Left;

        // Typed values clamp
        vm.ClickSelect(iniF, false, false);
        iniF.X = 500;
        var (mx2, _) = vm.ClampPosition(iniF, double.MaxValue, double.MaxValue);
        Check("typed X clamped inside", iniF.X <= mx2 + 1e-9 && iniF.X < 500);
        iniF.X = 30;
        iniF.WidthChars = 99;
        Check("typed width clamped to what fits, box stays put", iniF.WidthChars < 99 && vm.BoxFor(iniF).Right <= vm.LabelPxW - 0.5 && iniF.X == 30);
        Console.WriteLine($"  (after width 99: Initials x={iniF.X:0.#} w={iniF.WidthChars}ch)");
        iniF.WidthChars = 3;
        iniF.X = 30;
        Check("no layout problems before save", !vm.HasLayoutProblems(out var problem) || Log(problem));

        // Batch 2 (review 2026-09-11)
        var sw = System.Diagnostics.Stopwatch.StartNew();
        iniF.WidthChars = 80000000;
        sw.Stop();
        Check("huge typed width settles instantly", sw.ElapsedMilliseconds < 500 && iniF.WidthChars <= Quill.App.ViewModels.FieldViewModel.MaxWidthChars || Log($"{sw.ElapsedMilliseconds} ms, w={iniF.WidthChars}"));
        iniF.WidthChars = 3; iniF.X = 30;
        iniF.FontSize = double.NaN;
        Check("NaN font size falls back to the default", iniF.FontSize == Quill.App.ViewModels.TemplateDesignerViewModel.DefaultFontPt);
        iniF.X = double.PositiveInfinity;
        Check("infinite X falls back to 0", iniF.X == 0);
        iniF.X = 30;

        // Remove single via Delete path (no dialog for one)
        vm.ClickSelect(F.First(f => f.DisplayName == "Slide Letter"), false, false);
        vm.RemoveSelectedCommand.Execute(null);
        Check("remove selected (single) removed the field", vm.Fields.Count == 4 && vm.SelectionCount == 0);

        // Save + reload keeps CustomName and clamped positions
        vm.SaveCommand.Execute(null);
        Check("saved", (!vm.IsDirty && vm.Status.Text == "Saved “Dsg”" && !vm.Status.IsProblem) || Log(vm.Status.Text));
        var reloaded = new LocalFolderStorageProvider(root).LoadTemplates().Templates.First(t => t.Name == "Dsg");
        Check("reload: 4 fields, CustomName kept", reloaded.Fields.Count == 4 && reloaded.Fields.Any(f => f.CustomName == "Region" && f.Literal == "Cortex"));

        // A new layout saved under a name another template already has ASKS before replacing it
        // (2026-10-13: the old one-line refusal was missed and Layout showed the old template).
        vm.NewCommand.Execute(null);
        vm.Name = "Flip";
        Quill.App.Views.QuillDialog.ConfirmOverride = (_, _) => false;
        vm.SaveCommand.Execute(null);
        var flipOnDisk = new LocalFolderStorageProvider(root).LoadTemplates().Templates.First(t => t.Name == "Flip");
        Check("name clash: Cancel keeps the old template and says it was not saved",
              (flipOnDisk.Fields.Count == 2 && vm.Status.Text == "Error: name in use" && vm.Status.IsProblem && vm.Status.Detail.Contains("“Flip” is taken")) || Log(vm.Status.Text));
        Quill.App.Views.QuillDialog.ConfirmOverride = (_, _) => true;
        vm.SaveCommand.Execute(null);
        flipOnDisk = new LocalFolderStorageProvider(root).LoadTemplates().Templates.First(t => t.Name == "Flip");
        Check("name clash: Replace overwrites it", (flipOnDisk.Fields.Count == 0 && !vm.IsDirty && vm.Status.Text.StartsWith("Saved")) || Log(vm.Status.Text));
        Quill.App.Views.QuillDialog.ConfirmOverride = null;
        vm.SelectedTemplate = state.Templates.First(t => t.Name == "Dsg");
        Check("opening a template says so in the status bar", vm.Status.Text == "Opened “Dsg”" || Log(vm.Status.Text));

        // Undo / redo (the user, 2026-11-15): every edit can be stepped back and forward again;
        // a load or Cancel starts a fresh history. CommitUndoPoint is what the 400 ms pause after
        // an edit does in the app.
        Quill.App.ViewModels.FieldViewModel Ini() => vm.Fields.First(f => f.DisplayName == "Initials");
        Check("nothing to undo right after a load", !vm.CanUndo && !vm.CanRedo);
        double iniY = Ini().Y;
        bool undoMoved = vm.TryMove(Ini(), Ini().X, iniY + 14);
        vm.CommitUndoPoint();
        Check("a move can be undone", undoMoved && vm.CanUndo && !vm.CanRedo || Log($"moved={undoMoved} canUndo={vm.CanUndo}"));
        vm.UndoCommand.Execute(null);
        Check("undo puts the field back", Math.Abs(Ini().Y - iniY) < 1e-9 && vm.Fields.Count == 4 && vm.CanRedo && !vm.CanUndo || Log($"y={Ini().Y} n={vm.Fields.Count}"));
        vm.RedoCommand.Execute(null);
        Check("redo moves it again", Math.Abs(Ini().Y - (iniY + 14)) < 1e-9 && vm.CanUndo && !vm.CanRedo || Log($"y={Ini().Y}"));
        vm.RemoveFieldCommand.Execute(Ini());
        vm.CommitUndoPoint();
        Check("a removed field is gone", vm.Fields.Count == 3);
        vm.UndoCommand.Execute(null);
        Check("undo brings a removed field back where it was", vm.Fields.Count == 4 && Math.Abs(Ini().Y - (iniY + 14)) < 1e-9);
        vm.UndoCommand.Execute(null);
        Check("a second undo steps back the move too", Math.Abs(Ini().Y - iniY) < 1e-9 && vm.CanRedo);
        Ini().Justify = RowAlignment.Right;
        vm.CommitUndoPoint();
        Check("a new edit after undo drops the redo steps", !vm.CanRedo && vm.CanUndo);
        Ini().FontSize = 10;                 // not committed: Undo itself must pick up a pending edit
        vm.UndoCommand.Execute(null);
        Check("undo takes an edit made a moment ago", Ini().FontSize == 8 && Ini().Justify == RowAlignment.Right || Log($"size={Ini().FontSize} justify={Ini().Justify}"));
        Check("undo and redo leave the template marked unsaved", vm.IsDirty);
        Quill.App.Views.QuillDialog.ConfirmOverride = (_, _) => true;   // Cancel asks first since 2026-11-30; the ask itself is checked at the end
        vm.CancelCommand.Execute(null);
        Quill.App.Views.QuillDialog.ConfirmOverride = null;
        Check("Cancel reloads the saved template and clears the history", !vm.CanUndo && !vm.CanRedo && !vm.IsDirty && Ini().Justify == RowAlignment.Left);

        // Layout: prefill + custom typed text reaches the queue
        var print = new PngPrintService(renderer, () => state.Settings);
        var history = new Quill.App.ViewModels.HistoryViewModel();
        var queue = new Quill.App.ViewModels.PrintQueueViewModel(state, renderer, print, history);
        var layout = new Quill.App.ViewModels.PrintViewModel(state, renderer, queue);
        layout.SelectedTemplate = state.Templates.First(t => t.Name == "Dsg");
        var custom = layout.Inputs.FirstOrDefault(i => i.IsCustom);
        var exp = layout.Inputs.FirstOrDefault(i => !i.IsCustom && i.Field == FieldRef.Experiment);
        Check("layout prefills defaults", custom is not null && custom.Text == "Cortex" && custom.Label == "REGION" && exp is not null && exp.Text == "Experiment");

        // Field colours (the user, 2026-10-14): a prefilled box nobody visited is Default (orange),
        // a visited one Confirmed (green) whatever it says, an empty one Empty (red).
        Check("prefilled, unvisited fields are Default", custom!.State == Quill.App.ViewModels.InputState.Default && exp!.State == Quill.App.ViewModels.InputState.Default);
        custom.Touched = true;             // the click that precedes typing in the real app
        custom.Text = "Hippo";
        Check("a visited field is Confirmed", custom.State == Quill.App.ViewModels.InputState.Confirmed);
        exp!.Touched = true; exp.Text = "";
        Check("an emptied field is Empty even after a visit", exp.State == Quill.App.ViewModels.InputState.Empty);
        exp.Touched = false; exp.Text = "Experiment";
        System.Threading.Thread.Sleep(400);
        PumpOnce();

        // Send asks about Empty / Default fields before queuing; Cancel queues nothing
        string askedTitle = "";
        Quill.App.Views.QuillDialog.ConfirmOverride = (title, _) => { askedTitle = title; return false; };
        layout.SendToQueueCommand.Execute(null);
        Check("send asks about default text and Cancel queues nothing", askedTitle == "Check the fields" && queue.Items.Count == 0 || Log($"title={askedTitle} queued={queue.Items.Count}"));
        Quill.App.Views.QuillDialog.ConfirmOverride = (_, _) => true;
        layout.SendToQueueCommand.Execute(null);
        Quill.App.Views.QuillDialog.ConfirmOverride = null;
        Check("custom text typed on Layout reaches the queue", queue.Items.Count > 0 && queue.Items[0].FullText.Contains("Hippo") && !queue.Items[0].FullText.Contains("Cortex"));
        Check("send reports in the status bar", layout.Status.Text.EndsWith("added to Print Queue") && !layout.Status.IsProblem || Log(layout.Status.Text));
        // Corrected 2026-12-01 (review C18, with the user's yes): "Dsg" has no Date field, so
        // the old form (dateIn is null || ...) always passed and no counter was looked at.
        var counterIn = layout.Inputs.FirstOrDefault(i => i.IsNumber);
        var dateIn = new Quill.App.ViewModels.PrintInputViewModel { Field = FieldRef.Date, Kind = Quill.App.ViewModels.PrintInputKind.Date, Label = "DATE" };
        Check("date and counter inputs have no colour state",
              counterIn is not null && counterIn.State == Quill.App.ViewModels.InputState.None && dateIn.State == Quill.App.ViewModels.InputState.None);
        Check("template itself unchanged by Layout edit", state.Templates.First(t => t.Name == "Dsg").Fields.Any(f => f.Literal == "Cortex"));

        // Queue toggle + cap
        queue.ToggleSelectAllCommand.Execute(null);
        Check("toggle select all selects everything", queue.Items.All(i => i.IsSelected) && queue.SelectToggleText == "Unselect All");
        queue.ToggleSelectAllCommand.Execute(null);
        Check("toggle again clears", queue.Items.All(i => !i.IsSelected) && queue.SelectToggleText == "Select All");
        var big = Enumerable.Range(1, 1100).Select(n => LabelComposer.Resolve(reloaded, new SessionInfo(), new SlideCounter(n, null))).ToList();
        // Corrected 2026-12-01 (review C18, with the user's yes): the old form ended in
        // "|| queue.Items.Count == 999", so the number Enqueue returned was never looked at.
        int queuedBefore = queue.Items.Count;
        int added = queue.Enqueue(big);
        Check("queue capped at 999", queue.Items.Count == 999 && added == 999 - queuedBefore || Log($"count={queue.Items.Count} added={added} before={queuedBefore}"));
        // Sending to a full queue: refused up front, no "Sending…" flash
        Pump(2000);   // let the earlier send's 1.8 s flash finish first
        Quill.App.Views.QuillDialog.ConfirmOverride = (_, _) => true;
        layout.SendToQueueCommand.Execute(null);
        Quill.App.Views.QuillDialog.ConfirmOverride = null;
        Check("send to a full queue does not flash", !layout.SendText.StartsWith("Sending") && queue.Items.Count == 999);
        Check("a full queue is a short red status-bar message with the reason as tooltip", layout.Status.IsProblem && layout.Status.Text == "Error: Print Queue full" && layout.Status.Detail.Contains("999") || Log(layout.Status.Text));

        // Does a template save (which reloads the template list) keep Layout's typed values?
        var expIn = layout.Inputs.First(i2 => !i2.IsCustom && i2.Field == FieldRef.Experiment);
        expIn.Text = "XYZ";
        string before = layout.SelectedTemplate?.Name ?? "";
        state.ReloadTemplates();
        var expAfter = layout.Inputs.FirstOrDefault(i2 => !i2.IsCustom && i2.Field == FieldRef.Experiment);
        Check("template reload keeps Layout's selected template", layout.SelectedTemplate?.Name == before || Log("now: " + layout.SelectedTemplate?.Name));
        Check("template reload keeps Layout's typed values", expAfter?.Text == "XYZ" || Log("Experiment input now: " + expAfter?.Text));

        // Batch 3: a label size change re-clamps whatever is open in the designer
        var small = state.Settings.Clone(); small.LabelWidthMm = 12; state.SaveSettings(small);
        Check("settings size change pulls open fields inside", vm.Fields.Count > 0 && vm.Fields.All(f => vm.BoxFor(f).Right <= vm.LabelPxW + 0.5) && vm.Status.Detail.Contains("pulled") || Log(vm.Status.Text));
        small.LabelWidthMm = 22; state.SaveSettings(small);

        // ---- Review 2026-11-30: rename, name clashes, delete, cleared default text, Cancel ----
        var templatesDir = Path.Combine(root, LocalFolderStorageProvider.TemplatesFolderName);
        int FilesNamed(string stem) => Directory.GetFiles(templatesDir, "*.json")
            .Count(f => string.Equals(Path.GetFileNameWithoutExtension(f), stem, StringComparison.OrdinalIgnoreCase));
        LabelTemplate Two(string name)
        {
            var t = new LabelTemplate { Name = name };
            t.Fields.Add(new TemplateField { Kind = RowItemKind.Field, Field = FieldRef.AnimalId, X = 0, Y = 0, WidthChars = 6, DefaultText = "Animal ID", FontFamily = "Segoe UI", FontSize = 8 });
            t.Fields.Add(new TemplateField { Kind = RowItemKind.Field, Field = FieldRef.Initials, X = 0, Y = 28, WidthChars = 3, DefaultText = "INT", FontFamily = "Segoe UI", FontSize = 8 });
            return t;
        }
        void Open(string name)
        {
            Quill.App.Views.QuillDialog.ConfirmOverride = (_, _) => true;   // discard whatever is open
            vm.NewCommand.Execute(null);
            vm.SelectedTemplate = state.Templates.First(t => t.Name == name);
            Quill.App.Views.QuillDialog.ConfirmOverride = null;
        }
        provider.SaveTemplate(Two("brain"));
        provider.SaveTemplate(Two("Other"));
        provider.SaveTemplate(Two("Clr"));
        state.ReloadTemplates();

        // C1: a rename that only changes letter case is the same file on Windows.
        Open("brain");
        vm.Name = "Brain";
        vm.SaveCommand.Execute(null);
        Check("a case-only rename keeps the template on disk", FilesNamed("brain") == 1 || Log($"files named brain: {FilesNamed("brain")}"));
        Check("a case-only rename shows the new name", state.Templates.Any(t => t.Name == "Brain" && t.Fields.Count == 2) && !state.Templates.Any(t => t.Name == "brain")
              || Log(string.Join(", ", state.Templates.Select(t => t.Name))));

        // C7: renaming the default template takes the default with it.
        var withDefault = state.Settings.Clone(); withDefault.DefaultTemplateName = "Brain"; state.SaveSettings(withDefault);
        Open("Brain");
        vm.Name = "Brain v2";
        vm.SaveCommand.Execute(null);
        Check("a rename moves the file", FilesNamed("Brain v2") == 1 && FilesNamed("Brain") == 0);
        Check("a renamed default template stays the default", state.Settings.DefaultTemplateName == "Brain v2" || Log("default: " + state.Settings.DefaultTemplateName));

        // C2: a name that is the same FILE as another template asks before replacing it.
        string asked = "";
        vm.NewCommand.Execute(null);
        vm.Name = "other";
        Quill.App.Views.QuillDialog.ConfirmOverride = (title, _) => { asked = title; return false; };
        vm.SaveCommand.Execute(null);
        Check("Save over a same-file name asks first", asked == "Template name in use" || Log("asked: " + asked));
        Check("and Cancel leaves the other template as it was",
              new LocalFolderStorageProvider(root).LoadTemplates().Templates.First(t => t.Name == "Other").Fields.Count == 2);
        asked = "";
        vm.SaveAsCommand.Execute(null);
        Check("Save As over a same-file name asks first", asked == "Template name in use" || Log("asked: " + asked));
        Check("and Cancel again leaves it as it was",
              new LocalFolderStorageProvider(root).LoadTemplates().Templates.First(t => t.Name == "Other").Fields.Count == 2);
        Quill.App.Views.QuillDialog.ConfirmOverride = null;

        // C10: a delete Windows refuses is not reported as done.
        Open("Brain v2");
        using (new FileStream(Path.Combine(templatesDir, "Brain v2.json"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Quill.App.Views.QuillDialog.ConfirmOverride = (_, _) => true;
            vm.DeleteCommand.Execute(null);
            Quill.App.Views.QuillDialog.ConfirmOverride = null;
        }
        Check("a refused delete is not reported as Deleted", vm.Status.Text != "Deleted “Brain v2”" && FilesNamed("Brain v2") == 1 || Log(vm.Status.Text));
        Check("a refused delete keeps the default template", state.Settings.DefaultTemplateName == "Brain v2" || Log("default: " + state.Settings.DefaultTemplateName));

        // C5: default text cleared on purpose stays cleared (it used to come back as "AnimalId").
        Quill.App.ViewModels.FieldViewModel Animal() => vm.Fields.First(f => f.Field == FieldRef.AnimalId && !f.IsLiteral);
        Quill.App.ViewModels.FieldViewModel Init2() => vm.Fields.First(f => f.Field == FieldRef.Initials && !f.IsLiteral);
        Open("Clr");
        Animal().DefaultText = "";
        vm.CommitUndoPoint();
        vm.SaveCommand.Execute(null);
        Open("Clr");
        Check("cleared default text is still empty when the template is reopened", Animal().DefaultText == "" || Log("default text: " + Animal().DefaultText));
        bool clrMoved = vm.TryMove(Init2(), 0, 14);
        double movedY = Init2().Y;   // the grid decides exactly where it lands
        vm.CommitUndoPoint();
        vm.UndoCommand.Execute(null);
        Check("undo across a cleared default text keeps it empty and can be redone",
              clrMoved && Animal().DefaultText == "" && Math.Abs(Init2().Y - 28) < 1e-9 && vm.CanRedo || Log($"text={Animal().DefaultText} y={Init2().Y} redo={vm.CanRedo}"));
        vm.RedoCommand.Execute(null);
        Check("redo after it moves the field again", movedY < 28 && Math.Abs(Init2().Y - movedY) < 1e-9 || Log($"y={Init2().Y}"));

        // W1: Cancel asks before it throws unsaved edits away (Help has always said so).
        asked = "";
        Quill.App.Views.QuillDialog.ConfirmOverride = (title, _) => { asked = title; return false; };
        vm.CancelCommand.Execute(null);
        Check("Cancel asks before discarding", asked == "Unsaved changes" || Log("asked: " + asked));
        Check("Keep editing leaves the edits in place", vm.IsDirty && Math.Abs(Init2().Y - movedY) < 1e-9);
        Quill.App.Views.QuillDialog.ConfirmOverride = (_, _) => true;
        vm.CancelCommand.Execute(null);
        Quill.App.Views.QuillDialog.ConfirmOverride = null;
        Check("Discard reverts to the saved template", !vm.IsDirty && Math.Abs(Init2().Y - 28) < 1e-9);

        if (ownsRoot) try { Directory.Delete(root, true); } catch { }
        Console.WriteLine($"\n{pass} passed, {fail} failed");
        return fail == 0 ? 0 : 1;
    }

    private static bool Log(string msg) { Console.WriteLine("  -> " + msg); return false; }

    private static void PumpOnce()
    {
        var frame = new System.Windows.Threading.DispatcherFrame();
        System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(
            System.Windows.Threading.DispatcherPriority.Background,
            new Action(() => frame.Continue = false));
        System.Windows.Threading.Dispatcher.PushFrame(frame);
    }

    /// <summary>Pumps the dispatcher so DispatcherTimers (preview debounce) can fire.</summary>
    private static void Pump(int milliseconds)
    {
        var frame = new System.Windows.Threading.DispatcherFrame();
        var timer = new System.Windows.Threading.DispatcherTimer(
            TimeSpan.FromMilliseconds(milliseconds),
            System.Windows.Threading.DispatcherPriority.Normal,
            (_, _) => frame.Continue = false,
            System.Windows.Threading.Dispatcher.CurrentDispatcher);
        timer.Start();
        System.Windows.Threading.Dispatcher.PushFrame(frame);
        timer.Stop();
    }

    /// <summary>Renders the whole Print tab exactly as the app shows it.</summary>
    private static int RenderPrintView(string[] args)
    {
        Environment.SetEnvironmentVariable("QUILL_STORAGE_ROOT", args[0]);
        var app = new Application();
        var theme = new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/Quill;component/Theme.xaml"),
        };
        app.Resources.MergedDictionaries.Add(theme);

        var state = new Quill.App.Services.AppState();
        state.Initialize();
        var renderer = new WpfLabelRenderer();
        var print = new PngPrintService(renderer, () => state.Settings);
        var history = new Quill.App.ViewModels.HistoryViewModel();
        var queue = new Quill.App.ViewModels.PrintQueueViewModel(state, renderer, print, history);
        var vm = new Quill.App.ViewModels.PrintViewModel(state, renderer, queue);
        if (args.Length > 2)
            vm.SelectedTemplate = state.Templates.FirstOrDefault(t => t.Name == args[2]) ?? vm.SelectedTemplate;

        // Optional args[3]/args[4]: host width/height (default 1500x780) to mimic a real screen.
        int w = args.Length > 3 && int.TryParse(args[3], out var pw) ? pw : 1500;
        int h = args.Length > 4 && int.TryParse(args[4], out var ph) ? ph : 780;
        var view = new Quill.App.Views.PrintView { DataContext = vm };
        var host = new Border
        {
            Child = view,
            Background = (Brush)Application.Current.FindResource("GroundBrush"),
            Width = w, Height = h, Padding = new Thickness(16),
        };
        host.Measure(new Size(w, h));
        host.Arrange(new Rect(0, 0, w, h));
        host.UpdateLayout();
        Pump(600); // let the 250 ms preview debounce fire
        host.UpdateLayout();

        var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(host);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(args[1]);
        enc.Save(fs);
        Console.WriteLine($"printview rendered; template='{vm.SelectedTemplate?.Name}', tiles={vm.PreviewTiles.Count}");
        return 0;
    }

    /// <summary>
    /// Renders the Print Queue tab (with slides sent from Layout, two selected) above the
    /// History tab (three entries, one row selected) — the toolbar/button checks.
    /// </summary>
    private static int RenderQueueAndHistory(string[] args)
    {
        Environment.SetEnvironmentVariable("QUILL_STORAGE_ROOT", args[0]);
        var app = new Application();
        var theme = new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/Quill;component/Theme.xaml"),
        };
        app.Resources.MergedDictionaries.Add(theme);

        var state = new Quill.App.Services.AppState();
        state.Initialize();
        var renderer = new WpfLabelRenderer();
        var print = new PngPrintService(renderer, () => state.Settings);
        var history = new Quill.App.ViewModels.HistoryViewModel();
        var queue = new Quill.App.ViewModels.PrintQueueViewModel(state, renderer, print, history);
        var printVm = new Quill.App.ViewModels.PrintViewModel(state, renderer, queue);
        if (args.Length > 2)
            printVm.SelectedTemplate = state.Templates.FirstOrDefault(t => t.Name == args[2]) ?? printVm.SelectedTemplate;
        Pump(600);
        Quill.App.Views.QuillDialog.ConfirmOverride = (_, _) => true;   // default-text confirm: sample data is all defaults
        printVm.SendToQueueCommand.Execute(null);
        Quill.App.Views.QuillDialog.ConfirmOverride = null;
        if (queue.Items.Count > 1) queue.TileClicked(queue.Items[0], ctrl: false, shift: false);
        if (queue.Items.Count > 2) queue.TileClicked(queue.Items[2], ctrl: false, shift: false);
        foreach (var item in queue.Items.Take(3))
            history.Add(item.Label, new SlidePrintResult(true, "mock"), item.Image);

        var queueView = new Quill.App.Views.PrintQueueView { DataContext = queue, Height = 520 };
        var historyView = new Quill.App.Views.HistoryView { DataContext = history, Height = 300, Margin = new Thickness(0, 24, 0, 0) };
        var host = new Border
        {
            Child = new StackPanel { Children = { queueView, historyView } },
            Background = (Brush)Application.Current.FindResource("GroundBrush"),
            Width = 1500, Height = 900, Padding = new Thickness(16),
        };
        host.Measure(new Size(1500, 900));
        host.Arrange(new Rect(0, 0, 1500, 900));
        host.UpdateLayout();
        if (history.Entries.Count > 0) history.TileClicked(history.Entries[0], ctrl: false, shift: false);
        Pump(300);
        host.UpdateLayout();

        var bmp = new RenderTargetBitmap(1500, 900, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(host);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(args[1]);
        enc.Save(fs);
        Console.WriteLine($"queue={queue.Items.Count} perRow={queue.PreviewPerRow} history={history.Entries.Count} hasSel={history.HasSelection}");
        return 0;
    }

    /// <summary>
    /// Renders the main window's content with the Help book up: the top bar (version,
    /// lit HELP tab) and the book on page N (args[2], 0 = the cover). The window is
    /// never shown, so this works with the screen off, unlike a screenshot.
    /// </summary>
    private static int RenderHelp(string[] args)
    {
        Environment.SetEnvironmentVariable("QUILL_STORAGE_ROOT", args[0]);
        var app = new Application();
        var theme = new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/Quill;component/Theme.xaml"),
        };
        app.Resources.MergedDictionaries.Add(theme);

        var state = new Quill.App.Services.AppState();
        state.Initialize();
        var renderer = new WpfLabelRenderer();
        var print = new PngPrintService(renderer, () => state.Settings);
        var history = new Quill.App.ViewModels.HistoryViewModel();
        var queue = new Quill.App.ViewModels.PrintQueueViewModel(state, renderer, print, history);
        var printVm = new Quill.App.ViewModels.PrintViewModel(state, renderer, queue);
        var designer = new Quill.App.ViewModels.TemplateDesignerViewModel(state, renderer);
        var updater = new AppUpdater(state, new Version(0, 2, 0));
        var settings = new Quill.App.ViewModels.SettingsViewModel(state, print, updater);
        var main = new Quill.App.ViewModels.MainViewModel(state, updater, printVm, designer, queue, history, settings);
        main.ToggleHelpCommand.Execute(null);
        int page = args.Length > 2 && int.TryParse(args[2], out var p) ? p : 0;
        main.Help.GoToCommand.Execute(page);

        // The window's content, re-homed under a navy host so the window itself never has to open;
        // its resources (the view DataTemplates) come along.
        var window = new Quill.App.MainWindow { DataContext = main };
        var root = (FrameworkElement)window.Content;
        window.Content = null;
        var host = new Border
        {
            Background = (Brush)Application.Current.FindResource("GroundBrush"),
            Width = 1500, Height = 900, DataContext = main,
        };
        host.Resources.MergedDictionaries.Add(window.Resources);
        host.Child = root;
        host.Measure(new Size(1500, 900));
        host.Arrange(new Rect(0, 0, 1500, 900));
        host.UpdateLayout();
        Pump(300);
        host.UpdateLayout();

        var bmp = new RenderTargetBitmap(1500, 900, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(host);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(args[1]);
        enc.Save(fs);
        Console.WriteLine($"help page {main.Help.PageIndex + 1}/{main.Help.Pages.Count}: {main.Help.CurrentPage.Title}; helpActive={main.IsHelpActive}");
        return 0;
    }

    /// <summary>Renders the whole Template Designer tab with the first Custom field selected.</summary>
    /// <summary>Renders the Settings tab as the app shows it: RenderHarness settings &lt;root&gt; &lt;out.png&gt;.</summary>
    private static int RenderSettings(string[] args)
    {
        Environment.SetEnvironmentVariable("QUILL_STORAGE_ROOT", args[0]);
        var app = new Application();
        app.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/Quill;component/Theme.xaml"),
        });

        var state = new Quill.App.Services.AppState();
        state.Initialize();
        var renderer = new WpfLabelRenderer();
        var vm = new Quill.App.ViewModels.SettingsViewModel(state, new PngPrintService(renderer, () => state.Settings),
                                                             new AppUpdater(state, new Version(0, 0, 1)));
        var view = new Quill.App.Views.SettingsView { DataContext = vm };
        var host = new Border
        {
            Child = view,
            Background = (Brush)Application.Current.FindResource("GroundBrush"),
            Width = 900, Height = 780, Padding = new Thickness(16),
        };
        host.Measure(new Size(900, 780));
        host.Arrange(new Rect(0, 0, 900, 780));
        host.UpdateLayout();
        Pump(200);
        host.UpdateLayout();

        var bmp = new RenderTargetBitmap(900, 780, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(host);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(args[1]);
        enc.Save(fs);
        Console.WriteLine($"settings rendered; templates listed={vm.TemplateChoices.Count}");
        return 0;
    }

    private static int RenderDesigner(string[] args)
    {
        Environment.SetEnvironmentVariable("QUILL_STORAGE_ROOT", args[0]);
        var app = new Application();
        var theme = new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/Quill;component/Theme.xaml"),
        };
        app.Resources.MergedDictionaries.Add(theme);

        var state = new Quill.App.Services.AppState();
        state.Initialize();
        var vm = new Quill.App.ViewModels.TemplateDesignerViewModel(state, new WpfLabelRenderer());
        var template = args.Length > 2
            ? state.Templates.FirstOrDefault(t => t.Name == args[2])
            : state.Templates.FirstOrDefault(t => t.IsUsable);   // a damaged one is listed but cannot be opened
        if (template is null)
        {
            Console.Error.WriteLine("no template found in " + args[0]);
            return 1;
        }
        vm.SelectedTemplate = template;
        vm.SelectedField = vm.Fields.FirstOrDefault(f => f.IsLiteral) ?? vm.Fields.FirstOrDefault();
        // args[3] == "multi": Ctrl+click the next two fields as well, to show a multi-selection.
        if (args.Length > 3 && args[3] == "multi")
            foreach (var extra in vm.Fields.Where(f => !f.IsSelected).Take(2).ToList())
                vm.ClickSelect(extra, shift: false, ctrl: true);

        var view = new Quill.App.Views.TemplateDesignerView { DataContext = vm };
        var host = new Border
        {
            Child = view,
            Background = (Brush)Application.Current.FindResource("GroundBrush"),
            Width = 1500, Height = 780, Padding = new Thickness(16),
        };
        host.Measure(new Size(1500, 780));
        host.Arrange(new Rect(0, 0, 1500, 780));
        host.UpdateLayout();
        Pump(300);
        host.UpdateLayout();

        var bmp = new RenderTargetBitmap(1500, 780, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(host);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(args[1]);
        enc.Save(fs);
        Console.WriteLine($"designer rendered for '{template.Name}', selected='{vm.SelectedField?.DisplayName}'");
        return 0;
    }

    /// <summary>Renders the Template Designer canvas for a template, as the app draws it.</summary>
    private static int RenderCanvas(string[] args)
    {
        Environment.SetEnvironmentVariable("QUILL_STORAGE_ROOT", args[0]);
        var app = new Application();
        var theme = new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/Quill;component/Theme.xaml"),
        };
        app.Resources.MergedDictionaries.Add(theme);

        var state = new Quill.App.Services.AppState();
        state.Initialize();
        var vm = new Quill.App.ViewModels.TemplateDesignerViewModel(state, new WpfLabelRenderer());
        var template = args.Length > 2
            ? state.Templates.FirstOrDefault(t => t.Name == args[2])
            : state.Templates.FirstOrDefault();
        if (template is null)
        {
            Console.Error.WriteLine("no template found in " + args[0]);
            return 1;
        }
        vm.SelectedTemplate = template;

        var canvas = new Quill.App.Views.LabelCanvasControl { DataContext = vm };
        var host = new Border { Child = canvas, Background = Brushes.Black, Width = 700, Height = 600 };
        host.Measure(new Size(700, 600));
        host.Arrange(new Rect(0, 0, 700, 600));
        host.UpdateLayout();

        var bmp = new RenderTargetBitmap(700, 600, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(host);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(args[1]);
        enc.Save(fs);
        Console.WriteLine($"canvas rendered for '{template.Name}'");
        return 0;
    }

    private static int RenderCalendar(string outPath)
    {
        var app = new Application(); // needed for pack:// resource resolution
        var theme = new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/Quill;component/Theme.xaml"),
        };
        // Template-generated elements (CalendarItem, popup content) resolve implicit
        // styles from APPLICATION resources — merge there to match the real app.
        app.Resources.MergedDictionaries.Add(theme);
        var cal = new Calendar
        {
            SelectedDate = DateTime.Today.AddDays(3),
            DisplayDate = DateTime.Today,
            // Assign the keyed style directly, exactly as DatePicker.CalendarStyle does —
            // this is the path the popup actually takes.
            Style = (Style)theme["DarkCalendar"],
        };
        var host = new Border { Child = cal, Background = Brushes.Black, Padding = new Thickness(8) };
        host.Resources.MergedDictionaries.Add(theme);

        host.Measure(new Size(400, 400));
        host.Arrange(new Rect(host.DesiredSize));
        host.UpdateLayout();

        var bmp = new RenderTargetBitmap(
            Math.Max(1, (int)Math.Ceiling(host.ActualWidth)),
            Math.Max(1, (int)Math.Ceiling(host.ActualHeight)), 96, 96, PixelFormats.Pbgra32);
        bmp.Render(host);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(outPath);
        enc.Save(fs);
        Console.WriteLine("calendar rendered");
        return 0;
    }

    private static int RenderLabel(string[] args)
    {
        var provider = new LocalFolderStorageProvider(args[0]);
        var load = provider.LoadTemplates();
        foreach (var w in load.Warnings) Console.Error.WriteLine("warning: " + w);
        var template = args.Length > 2
            ? load.Templates.FirstOrDefault(t => t.Name == args[2])
            : load.Templates.FirstOrDefault();
        if (template is null)
        {
            Console.Error.WriteLine("no template found in " + args[0]);
            return 1;
        }

        var session = new SessionInfo
        {
            Lab = "Example Lab",
            Experiment = "Mini WD",
            Initials = "DRG",   // wide letters — regression case for box-fit shrinking
            AnimalId = "M123",
            Date = DateTime.Today,
        };
        var label = LabelComposer.Resolve(template, session, new SlideCounter(2, 'B'));
        var settings = provider.LoadSettings();
        var result = new WpfLabelRenderer().Render(label, settings.LabelWidthMm, settings.LabelHeightMm, settings.Dpi);
        File.WriteAllBytes(args[1], result.PngBytes);
        Console.WriteLine($"template='{template.Name}' overflow={result.Overflowed} text='{label.FullText}'");
        return 0;
    }
}
