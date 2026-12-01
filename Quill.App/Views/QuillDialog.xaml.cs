using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Quill.App.Views;

/// <summary>
/// The app's themed modal dialog (replaces MessageBox 2026-09-03): navy ground,
/// maize border, app-styled buttons. For confirms the safe choice (Cancel/No) is
/// the default — Enter declines, Esc closes, only a deliberate click proceeds.
/// </summary>
public partial class QuillDialog : Window
{
    private QuillDialog(string title, object content, string okText, string? cancelText)
    {
        InitializeComponent();
        Owner = Application.Current?.MainWindow;
        TitleText.Text = title;
        Body.Content = content is string s
            ? new TextBlock { Text = s, TextWrapping = TextWrapping.Wrap, FontSize = 13 }
            : content;
        OkButton.Content = okText;
        if (cancelText is null)
        {
            CancelButton.Visibility = Visibility.Collapsed;
            OkButton.IsDefault = true;
            OkButton.IsCancel = true;
        }
        else
        {
            CancelButton.Content = cancelText;
        }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => DragMove();
    private void Ok_Click(object sender, RoutedEventArgs e) { DialogResult = true; }
    private void Cancel_Click(object sender, RoutedEventArgs e) { DialogResult = false; }

    /// <summary>
    /// Test hook: the harness answers confirms here instead of showing a modal window
    /// (title, message → the answer). Null in the app.
    /// </summary>
    public static Func<string, string, bool>? ConfirmOverride { get; set; }

    /// <summary>Yes/No style confirm; returns true only on the affirmative button.</summary>
    public static bool Confirm(string title, string message, string okText = "Yes", string cancelText = "No") =>
        ConfirmOverride is { } answer ? answer(title, message)
            : new QuillDialog(title, message, okText, cancelText).ShowDialog() == true;

    /// <summary>Informational dialog with a single OK button.</summary>
    public static void Info(string title, string message, string okText = "OK") =>
        new QuillDialog(title, message, okText, null).ShowDialog();

    /// <summary>Informational dialog hosting arbitrary content (used by Help).</summary>
    public static void Show(string title, FrameworkElement content, string okText = "Close") =>
        new QuillDialog(title, content, okText, null).ShowDialog();
}
