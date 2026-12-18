using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using JA_ServerForge.App.Services;
using JA_ServerForge.App.ViewModels;
using JA_ServerForge.App.Views;

namespace JA_ServerForge.App;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var services = new AppServices();
            services.EnsureFirstRun();
            RequestedThemeVariant = services.Settings.Theme == "Light" ? ThemeVariant.Light : ThemeVariant.Dark;
            var vm = new MainViewModel(services);
            var window = new MainWindow { DataContext = vm };
            vm.SetDialogs(new Dialogs(window));
            desktop.MainWindow = window;
            desktop.ShutdownRequested += (_, _) =>
            {
                services.Save();
                foreach (var p in services.Processes.Values) p.Dispose();
            };
        }
        base.OnFrameworkInitializationCompleted();
    }
}
