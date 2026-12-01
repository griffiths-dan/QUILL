using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Quill.App.ViewModels;

namespace Quill.App.Views;

public partial class TemplateDesignerView : UserControl
{
    public TemplateDesignerView()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Field-list clicks go through the view model's ClickSelect so the list and
    /// the canvas share the same plain / Ctrl / Shift rules. The row's ✕ button is
    /// left alone.
    /// </summary>
    private void Fields_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is not TemplateDesignerViewModel vm) return;
        var d = e.OriginalSource as DependencyObject;
        ListBoxItem? item = null;
        while (d is not null && d is not ListBox)
        {
            if (d is Button) return;
            if (d is ListBoxItem lbi) { item = lbi; break; }
            d = d is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(d)
                : LogicalTreeHelper.GetParent(d);
        }
        if (item?.DataContext is not FieldViewModel f) return;
        item.Focus();
        vm.ClickSelect(f, Keyboard.Modifiers.HasFlag(ModifierKeys.Shift), Keyboard.Modifiers.HasFlag(ModifierKeys.Control));
        e.Handled = true;
    }

    /// <summary>
    /// Ctrl+Z undoes and Ctrl+Y redoes the last field edit from anywhere on the tab. One redo
    /// key, the Windows one (the user, 2026-12-01; Ctrl+Shift+Z was dropped). A text box keeps
    /// the keys for its own typing undo while the caret is in it.
    /// </summary>
    private void View_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (DataContext is not TemplateDesignerViewModel vm) return;
        if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Control) || Keyboard.FocusedElement is TextBox) return;
        var command = ShortcutCommand(vm, e.Key, Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
        if (command is null) return;
        if (command.CanExecute(null)) command.Execute(null);
        e.Handled = true;
    }

    /// <summary>Which command a key pressed with Ctrl runs on this tab, or null. Apart so the harness can check it.</summary>
    public static System.Windows.Input.ICommand? ShortcutCommand(TemplateDesignerViewModel vm, Key key, bool shift) => key switch
    {
        Key.Z when !shift => vm.UndoCommand,
        Key.Y when !shift => vm.RedoCommand,
        _ => null,
    };

    /// <summary>Right-click must not toggle the selection (the ListBox would, in Multiple mode).</summary>
    private void Fields_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e) => e.Handled = true;

    private void Fields_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete && DataContext is TemplateDesignerViewModel vm)
        {
            vm.RemoveSelectedCommand.Execute(null);
            e.Handled = true;
        }
    }
}
