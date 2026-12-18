using Avalonia.Controls;
using Avalonia.Input;
using JA_ServerForge.App.Controls;
using JA_ServerForge.App.ViewModels;

namespace JA_ServerForge.App.Views;

public partial class BotManagerView : UserControl
{
    public BotManagerView()
    {
        InitializeComponent();
        ListReorder.Attach<BotEntryViewModel>(EntryList, (item, to) => (DataContext as BotManagerViewModel)?.MoveTo(item, to),
            () => (DataContext as BotManagerViewModel)?.Entries ?? (IList<BotEntryViewModel>)[]);
    }

    private void OnAvailableDoubleTapped(object? sender, TappedEventArgs e) => (DataContext as BotManagerViewModel)?.AddCommand.Execute(null);
}
