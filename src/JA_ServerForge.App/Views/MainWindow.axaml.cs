using Avalonia.Controls;
using Avalonia.VisualTree;
using JA_ServerForge.App.ViewModels;

namespace JA_ServerForge.App.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is MainViewModel vm)
                vm.JumpRequested += section => this.FindDescendantOfType<SetupView>()?.JumpTo(section);
        };
    }
}
