using Avalonia.Controls;
using Avalonia.Input;
using JA_ServerForge.App.ViewModels;

namespace JA_ServerForge.App.Views;

public partial class ConsoleView : UserControl
{
    private ConsoleViewModel? _vm;

    public ConsoleView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (_vm != null) _vm.Appended -= ScrollToEnd;
            _vm = DataContext as ConsoleViewModel;
            if (_vm != null) _vm.Appended += ScrollToEnd;
            Avalonia.Threading.Dispatcher.UIThread.Post(ScrollToEnd);
        };
    }

    private void ScrollToEnd()
    {
        if (_vm is { Lines.Count: > 0 } vm) LinesList.ScrollIntoView(vm.Lines.Count - 1);
    }

    private void OnCommandKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _vm != null) { _vm.SendCommand.Execute(null); e.Handled = true; }
    }
}
