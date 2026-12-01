using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Quill.App.ViewModels;

namespace Quill.App.Views;

public partial class HelpView : UserControl
{
    private HelpViewModel? _vm;

    public HelpView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (_vm is not null) _vm.PropertyChanged -= OnVmChanged;
            _vm = e.NewValue as HelpViewModel;
            if (_vm is not null) _vm.PropertyChanged += OnVmChanged;
            Render();
        };
    }

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(HelpViewModel.CurrentPage)) Render();
    }

    private void Render()
    {
        if (_vm is null) return;
        Viewer.Document = HelpDocumentBuilder.Build(_vm);
    }

    // The book takes the keyboard when it appears, so the page keys work at once.
    private void View_Loaded(object sender, RoutedEventArgs e) => Focus();

    /// <summary>Left / Right / Page Up / Page Down / Space / Home / End turn the pages, unless the contents list is open.</summary>
    private void View_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_vm is null || Contents.IsDropDownOpen) return;
        switch (e.Key)
        {
            case Key.Left or Key.PageUp: _vm.PreviousCommand.Execute(null); break;
            case Key.Right or Key.PageDown or Key.Space: _vm.NextCommand.Execute(null); break;
            case Key.Home: _vm.FirstCommand.Execute(null); break;
            case Key.End: _vm.LastCommand.Execute(null); break;
            default: return;
        }
        e.Handled = true;
    }
}
