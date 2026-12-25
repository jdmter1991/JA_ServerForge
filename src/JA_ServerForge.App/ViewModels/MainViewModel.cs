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
    /// <summary>Every page.</summary>
    public ObservableCollection<NavItem> Nav { get; } = [];
    public ObservableCollection<ServerInstance> Servers { get; } = [];
    /// <summary>The one long page: the whole selected server.</summary>
    public SetupViewModel Setup { get; }
    /// <summary>Pages opened from the Tools menu over the main page.</summary>
    public ObservableCollection<NavItem> Tools { get; } = [];

    [ObservableProperty] private NavItem? _selectedNav;
    [ObservableProperty] private PageViewModel? _currentPage;
    [ObservableProperty] private ServerInstance? _currentServer;
    [ObservableProperty] private string _statusText = "";
    [ObservableProperty] private bool _showNoServer;
    [ObservableProperty] private string? _unavailableText;
    /// <summary>A tool page is open over the main page.</summary>
    [ObservableProperty] private bool _isToolOpen;

    /// <summary>Asks the window to scroll to a section of the main page (the section's id).</summary>
    public event Action<string>? JumpRequested;

    public MainViewModel() : this(new AppServices()) { }

    public MainViewModel(AppServices services)
    {
        Services = services;
        var sections = new PageViewModel[]
        {
            new GeneralSettingsViewModel(services),
            new NicJKConfigViewModel(services),
            new SaberViewModel(services),
            new RotsViewModel(services),
            new BlockViewModel(services),
            new BotManagerViewModel(services),
            new MapCyclesViewModel(services),
            new ForceViewModel(services),
            new SwtorViewModel(services),
            new WeaponsViewModel(services),
            new AdvancedViewModel(services),
        };
        var tools = new PageViewModel[]
        {
            new DashboardViewModel(services, this),
            new ConsoleViewModel(services),
            new ProfilesViewModel(services, this),
            new ServersViewModel(services, this),
            new InstallationsViewModel(services, this),
            new SettingsViewModel(services),
        };
        Setup = new SetupViewModel(services, this, sections);
        Nav.Add(new NavItem(Setup));
        foreach (var p in sections) Nav.Add(new NavItem(p));
        foreach (var p in tools) { var n = new NavItem(p); Nav.Add(n); Tools.Add(n); }
        Conv.PacksOf = services.MissingPacks;
        _currentServer = services.CurrentServer;
        ReloadServers();
        Setup.Refresh();
        services.ActivityAdded += l => StatusText = l;
        services.ServerStateChanged += (server, state) =>
        {
            if (server == CurrentServer) Setup.UpdateConsole();
        };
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
        foreach (var s in Services.State.Servers.Where(Services.IsOffered)) Servers.Add(s);
        if (keep != null && Servers.Contains(keep)) CurrentServer = keep;
        else CurrentServer = Servers.FirstOrDefault();
        UpdateNavVisibility();
    }

    partial void OnSelectedNavChanged(NavItem? value)
    {
        if (value == null) return;
        CurrentPage = value.Page;
        IsToolOpen = Tools.Contains(value);
        RefreshPage();
    }

    partial void OnCurrentServerChanged(ServerInstance? value)
    {
        Services.CurrentServer = value;
        Setup.UpdateConsole();
        UpdateNavVisibility();
        if (IsToolOpen) RefreshPage();
        Setup.Refresh();
    }

    private void RefreshPage()
    {
        if (CurrentPage == null) return;
        ShowNoServer = CurrentServer == null || Services.CurrentInstallation == null;
        UnavailableText = null;
        if (CurrentPage == Setup) return;   // the main page refreshes itself when the server changes
        try { CurrentPage.Refresh(); }
        catch (Exception ex) { Services.Log($"{CurrentPage.Title}: {ex.Message}"); }
    }

    public void UpdateNavVisibility()
    {
        foreach (var n in Nav) n.IsVisible = !n.Page.NeedsServer || CurrentServer == null || n.Page.IsAvailable;
        ShowNoServer = CurrentServer == null || Services.CurrentInstallation == null;
    }

    public void Navigate<T>() where T : PageViewModel => Navigate(typeof(T));

    /// <summary>Opens a tool page, or closes the tools and scrolls the main page to the section of an editor.</summary>
    public void Navigate(Type pageType)
    {
        var n = Nav.FirstOrDefault(x => x.Page.GetType() == pageType);
        if (n == null) return;
        if (Tools.Contains(n)) { SelectedNav = n; return; }
        SelectedNav = Nav[0];
        JumpRequested?.Invoke(SetupViewModel.SectionIdFor(pageType));
    }

    public void JumpTo(string section)
    {
        SelectedNav = Nav[0];
        JumpRequested?.Invoke(section);
    }

    public const string NicJKRepo = "https://github.com/jdmter1991/NicJK_Unlimited";
    public const string ToolRepo = "https://github.com/jdmter1991/JA_ServerForge";

    [RelayCommand]
    private void OpenLink(string url)
    {
        if (url != NicJKRepo && url != ToolRepo) return;   // only the two project pages
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception) { StatusText = "Couldn't open the browser: " + url; }
    }

    [RelayCommand] private void OpenTool(NavItem? tool) { if (tool != null) SelectedNav = tool; }
    [RelayCommand] private void CloseTool() { SelectedNav = Nav[0]; Setup.Refresh(); }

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
