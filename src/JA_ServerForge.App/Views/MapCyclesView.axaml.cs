using Avalonia.Controls;
using Avalonia.Input;
using JA_ServerForge.App.Controls;
using JA_ServerForge.App.ViewModels;

namespace JA_ServerForge.App.Views;

public partial class MapCyclesView : UserControl
{
    public MapCyclesView()
    {
        InitializeComponent();
        ListReorder.Attach<CycleEntryViewModel>(EntryList, (item, to) => (DataContext as MapCyclesViewModel)?.MoveTo(item, to),
            () => (DataContext as MapCyclesViewModel)?.Entries ?? (IList<CycleEntryViewModel>)[]);
    }

    private void OnLibraryDoubleTapped(object? sender, TappedEventArgs e) => (DataContext as MapCyclesViewModel)?.AddCommand.Execute(null);
}
