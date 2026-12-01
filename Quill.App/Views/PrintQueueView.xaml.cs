using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Quill.App.ViewModels;

namespace Quill.App.Views;

public partial class PrintQueueView : UserControl
{
    public PrintQueueView()
    {
        InitializeComponent();
    }

    private void Tile_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is PrintQueueViewModel vm && sender is FrameworkElement { DataContext: QueueItem item })
        {
            vm.TileClicked(item,
                ctrl: Keyboard.Modifiers.HasFlag(ModifierKeys.Control),
                shift: Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
            e.Handled = true;
        }
    }
}
