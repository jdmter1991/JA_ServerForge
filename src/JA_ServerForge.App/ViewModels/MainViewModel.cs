using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JA_ServerForge.App.Services;
using JA_ServerForge.ServerManager;

namespace JA_ServerForge.App.ViewModels;

/// <summary>A page of the main window.</summary>
public abstract partial class PageViewModel(AppServices services) : ViewModelBase
{
    protected AppServices Services { get; } = services;
    public Dialogs Dialogs { get; set; } = null!;
    public abstract string Title { get; }
    public abstract string Glyph { get; }
    public virtual string Subtitle => "";
    /// <summary>Whether the page applies to the selected server's game (mod-specific pages hide otherwise).</summary>
    public virtual bool IsAvailable => true;
    public virtual string? UnavailableReason => null;
    /// <summary>Pages that edit a server need one selected.</summary>
    public virtual bool NeedsServer => false;
    /// <summary>Called when the page is shown or the selected server changes.</summary>
    public virtual void Refresh() { }

    [ObservableProperty] private string? _status;
}

public partial class NavItem(PageViewModel page) : ViewModelBase
{
    public PageViewModel Page { get; } = page;
    public string Title => Page.Title;
    public string Glyph => Page.Glyph;
    [ObservableProperty] private bool _isVisible = true;
}

public partial class MainViewModel : ViewModelBase
{
    public AppServices Services { get; }
    public ObservableCollection<NavItem> Nav { get; } = [];
    public ObservableCollection<ServerInstance> Servers { get; } = [];

    [ObservableProperty] private NavItem? _selectedNav;
    [ObservableProperty] private PageViewModel? _currentPage;
    [ObservableProperty] private ServerInstance? _currentServer;
    [ObservableProperty] private string _statusText = "";
    [ObservableProperty] private bool _showNoServer;
    [ObservableProperty] private string? _unavailableText;

    public MainViewModel() : this(new AppServices()) { }

    public MainViewModel(AppServices services)
    {
        Services = services;
        var pages = new PageViewModel[]
        {
            new DashboardViewModel(services, this),
            new ServersViewModel(services, this),
            new InstallationsViewModel(services, this),
            new GeneralSettingsViewModel(services),
            new NicJKConfigViewModel(services),
            new SaberViewModel(services),
            new BlockViewModel(services),
            new BotManagerViewModel(services),
            new MapCyclesViewModel(services),
            new ForceViewModel(services),
            new WeaponsViewModel(services),
            new AdvancedViewModel(services),
            new ConsoleViewModel(services),
            new ProfilesViewModel(services, this),
            new SettingsViewModel(services),
        };
        foreach (var p in pages) Nav.Add(new NavItem(p));
        ReloadServers();
        _currentServer = services.CurrentServer;
        services.ActivityAdded += l => StatusText = l;
        SelectedNav = Nav[0];
    }

    public void SetDialogs(Dialogs d)
    {
        foreach (var n in Nav) n.Page.Dialogs = d;
    }

    public void ReloadServers()
    {
        var keep = CurrentServer;
        Servers.Clear();
        foreach (var s in Services.State.Servers) Servers.Add(s);
        if (keep != null && Servers.Contains(keep)) CurrentServer = keep;
        else CurrentServer = Servers.FirstOrDefault();
        UpdateNavVisibility();
    }

    partial void OnSelectedNavChanged(NavItem? value)
    {
        if (value == null) return;
        CurrentPage = value.Page;
        RefreshPage();
    }

    partial void OnCurrentServerChanged(ServerInstance? value)
    {
        Services.CurrentServer = value;
        UpdateNavVisibility();
        RefreshPage();
    }

    private void RefreshPage()
    {
        if (CurrentPage == null) return;
        ShowNoServer = CurrentPage.NeedsServer && (CurrentServer == null || Services.CurrentInstallation == null);
        UnavailableText = !ShowNoServer && !CurrentPage.IsAvailable ? CurrentPage.UnavailableReason : null;
        try { CurrentPage.Refresh(); }
        catch (Exception ex) { Services.Log($"{CurrentPage.Title}: {ex.Message}"); }
    }

    public void UpdateNavVisibility()
    {
        foreach (var n in Nav) n.IsVisible = !n.Page.NeedsServer || CurrentServer == null || n.Page.IsAvailable;
    }

    public void Navigate<T>() where T : PageViewModel
    {
        var n = Nav.FirstOrDefault(x => x.Page is T);
        if (n != null) SelectedNav = n;
    }

    [RelayCommand]
    private void ToggleTheme()
    {
        var app = Avalonia.Application.Current!;
        bool dark = app.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark;
        app.RequestedThemeVariant = dark ? Avalonia.Styling.ThemeVariant.Light : Avalonia.Styling.ThemeVariant.Dark;
        Services.Settings.Theme = dark ? "Light" : "Dark";
        Services.Storage.SaveSettings(Services.Settings);
    }
}
