using System.Windows;

namespace Quill.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        // Open at the 1920x1080 design size only when it fits; otherwise fill the
        // available work area. Never larger than the screen, title bar always visible.
        var wa = SystemParameters.WorkArea;
        Width = Math.Min(1600, wa.Width);
        Height = Math.Min(900, wa.Height);
        Left = wa.Left + Math.Max(0, (wa.Width - Width) / 2);
        Top = wa.Top + Math.Max(0, (wa.Height - Height) / 2);
    }

    // ---- Our own title bar (WindowChrome, 2026-10-13) ----

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Maximize_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    /// <summary>
    /// A maximized WindowChrome window keeps its invisible resize borders, so the content
    /// is pushed a few pixels past every screen edge unless it is inset by that much. The
    /// maximize glyph flips to "restore" at the same time.
    /// </summary>
    private void Window_StateChanged(object sender, EventArgs e) => ApplyWindowState();

    // A window opened maximized never raises StateChanged, so the inset is applied once it is up too.
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ApplyWindowState();
    }

    private void ApplyWindowState()
    {
        bool max = WindowState == WindowState.Maximized;
        var border = SystemParameters.WindowResizeBorderThickness;
        var frame = SystemParameters.WindowNonClientFrameThickness;
        Root.Margin = max
            ? new Thickness(border.Left + frame.Left - 1, border.Top + frame.Left - 1, border.Right + frame.Right - 1, border.Bottom + frame.Bottom - 1)
            : new Thickness(0);
        MaximizeButton.Content = max ? "" : "";
        MaximizeButton.ToolTip = max ? "Restore" : "Maximize";
    }

    /// <summary>
    /// A shortcut that swaps the view (Ctrl+T/H, Ctrl+1…5) or prints (Ctrl+P) first commits
    /// whatever is typed in a focus-loss text box, so the value is not discarded
    /// with the view (review 2026-09-11).
    /// </summary>
    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (System.Windows.Input.Keyboard.Modifiers != System.Windows.Input.ModifierKeys.Control) return;
        if (e.Key is not (System.Windows.Input.Key.T or System.Windows.Input.Key.H or System.Windows.Input.Key.P
                          or System.Windows.Input.Key.D1 or System.Windows.Input.Key.D2 or System.Windows.Input.Key.D3
                          or System.Windows.Input.Key.D4 or System.Windows.Input.Key.D5)) return;
        if (System.Windows.Input.Keyboard.FocusedElement is System.Windows.Controls.TextBox box)
            box.GetBindingExpression(System.Windows.Controls.TextBox.TextProperty)?.UpdateSource();
    }
}
