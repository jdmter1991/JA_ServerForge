using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace JA_ServerForge.App.Views;

public partial class SetupView : UserControl
{
    public SetupView() => InitializeComponent();

    /// <summary>Opens a section and scrolls it to the top of the page.</summary>
    public void JumpTo(string section)
    {
        var name = section == "server" ? "sec_server" : "sec_" + section;
        if (this.FindControl<Expander>(name) is not { } ex) return;
        ex.IsExpanded = true;
        Dispatcher.UIThread.Post(() =>
        {
            // bring the section's bottom into view first, then its top, so it ends up at the top of the page
            ex.BringIntoView(new Avalonia.Rect(0, 0, ex.Bounds.Width, Math.Max(ex.Bounds.Height, 1)));
            ex.BringIntoView(new Avalonia.Rect(0, 0, ex.Bounds.Width, 1));
        }, DispatcherPriority.Background);
    }
}
