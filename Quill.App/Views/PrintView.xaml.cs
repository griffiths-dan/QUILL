using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Quill.App.ViewModels;

namespace Quill.App.Views;

public partial class PrintView : UserControl
{
    public PrintView()
    {
        InitializeComponent();
    }

    /// <summary>Enter in any entry field jumps focus to Print All, per the bench workflow.</summary>
    private void Input_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            SendButton.Focus();
            e.Handled = true;
        }
    }

    /// <summary>
    /// Clicking or tabbing into a text field confirms its value: the box turns green from
    /// here on, even if the default text is kept (the user, 2026-10-14).
    /// </summary>
    private void Input_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: PrintInputViewModel input }) input.Touched = true;
    }

    /// <summary>Clicking a tile body flips its include/exclude state, like the badge.</summary>
    private void Tile_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is PrintViewModel vm && sender is FrameworkElement { DataContext: PreviewTile tile })
        {
            vm.ToggleRemoveTileCommand.Execute(tile);
            e.Handled = true;
        }
    }
}
