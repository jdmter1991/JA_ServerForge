using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;

namespace JA_ServerForge.App.Services;

/// <summary>File pickers and simple message boxes, owned by the main window.</summary>
public sealed class Dialogs(Window owner)
{
    public async Task<string?> PickFolderAsync(string title)
    {
        var r = await owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title, AllowMultiple = false });
        return r.Count > 0 ? r[0].TryGetLocalPath() : null;
    }

    public async Task<string?> PickFileAsync(string title, string? startFolder = null, params (string name, string[] patterns)[] filters)
    {
        var opts = new FilePickerOpenOptions { Title = title, AllowMultiple = false };
        if (filters.Length > 0) opts.FileTypeFilter = filters.Select(f => new FilePickerFileType(f.name) { Patterns = f.patterns }).ToList();
        if (startFolder != null && Directory.Exists(startFolder)) opts.SuggestedStartLocation = await owner.StorageProvider.TryGetFolderFromPathAsync(startFolder);
        var r = await owner.StorageProvider.OpenFilePickerAsync(opts);
        return r.Count > 0 ? r[0].TryGetLocalPath() : null;
    }

    public async Task<string?> SaveFileAsync(string title, string suggestedName, string? startFolder = null, params (string name, string[] patterns)[] filters)
    {
        var opts = new FilePickerSaveOptions { Title = title, SuggestedFileName = suggestedName, ShowOverwritePrompt = true };
        if (filters.Length > 0) opts.FileTypeChoices = filters.Select(f => new FilePickerFileType(f.name) { Patterns = f.patterns }).ToList();
        if (startFolder != null && Directory.Exists(startFolder)) opts.SuggestedStartLocation = await owner.StorageProvider.TryGetFolderFromPathAsync(startFolder);
        var r = await owner.StorageProvider.SaveFilePickerAsync(opts);
        return r?.TryGetLocalPath();
    }

    public Task MessageAsync(string title, string text) => ShowAsync(title, text, ["OK"]);

    public async Task<bool> ConfirmAsync(string title, string text, string yes = "Yes", string no = "Cancel") =>
        await ShowAsync(title, text, [yes, no]) == yes;

    public async Task<string?> PromptAsync(string title, string label, string initial = "")
    {
        var box = new TextBox { Text = initial, MinWidth = 360 };
        string? result = null;
        var ok = new Button { Content = "OK", IsDefault = true, MinWidth = 90 };
        var cancel = new Button { Content = "Cancel", IsCancel = true, MinWidth = 90 };
        var w = new Window
        {
            Title = title, SizeToContent = SizeToContent.WidthAndHeight, WindowStartupLocation = WindowStartupLocation.CenterOwner, CanResize = false,
            Content = new StackPanel
            {
                Margin = new Avalonia.Thickness(20), Spacing = 12,
                Children = { new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, MaxWidth = 480 }, box,
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { ok, cancel } } },
            },
        };
        ok.Click += (_, _) => { result = box.Text; w.Close(); };
        cancel.Click += (_, _) => w.Close();
        await w.ShowDialog(owner);
        return result;
    }

    public async Task<string?> ShowAsync(string title, string text, string[] buttons)
    {
        string? result = null;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        var w = new Window
        {
            Title = title, SizeToContent = SizeToContent.WidthAndHeight, WindowStartupLocation = WindowStartupLocation.CenterOwner, CanResize = false,
            Content = new StackPanel
            {
                Margin = new Avalonia.Thickness(20), Spacing = 16,
                Children =
                {
                    new ScrollViewer { MaxHeight = 480, Content = new SelectableTextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 560 } },
                    row,
                },
            },
        };
        for (int i = 0; i < buttons.Length; i++)
        {
            string label = buttons[i];
            var b = new Button { Content = label, MinWidth = 90, IsDefault = i == 0, IsCancel = i == buttons.Length - 1 };
            b.Click += (_, _) => { result = label; w.Close(); };
            row.Children.Add(b);
        }
        await w.ShowDialog(owner);
        return result;
    }

    public Window Owner => owner;
}
