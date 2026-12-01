using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Quill.App.ViewModels;

namespace Quill.App.Views;

public partial class HistoryView : UserControl
{
    public HistoryView()
    {
        InitializeComponent();
    }

    // Same tile selection as the Print Queue: click toggles, Shift+click ranges.
    private void Tile_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is HistoryViewModel vm && sender is FrameworkElement { DataContext: HistoryEntry entry })
        {
            vm.TileClicked(entry,
                ctrl: Keyboard.Modifiers.HasFlag(ModifierKeys.Control),
                shift: Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
            e.Handled = true;
        }
    }
}
