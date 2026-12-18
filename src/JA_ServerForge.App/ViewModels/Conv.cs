using Avalonia.Data.Converters;

namespace JA_ServerForge.App.ViewModels;

/// <summary>Small converters for the wizard steps.</summary>
public static class Conv
{
    public static readonly IValueConverter IsZero = new FuncValueConverter<int, bool>(v => v == 0);
    public static readonly IValueConverter IsOne = new FuncValueConverter<int, bool>(v => v == 1);
    public static readonly IValueConverter IsTwo = new FuncValueConverter<int, bool>(v => v == 2);
    public static readonly IValueConverter IsThree = new FuncValueConverter<int, bool>(v => v == 3);
    public static readonly IValueConverter IsNotThree = new FuncValueConverter<int, bool>(v => v != 3);
    public static readonly IValueConverter ModeLabel = new FuncValueConverter<JA_ServerForge.ServerManager.HostingMode, string>(m =>
        m == JA_ServerForge.ServerManager.HostingMode.Internet ? "Internet (dedicated 2: listed on master servers)" : "LAN (dedicated 1: no master servers)");
    public static readonly IValueConverter PlusOne = new FuncValueConverter<int, int>(v => v + 1);
}
