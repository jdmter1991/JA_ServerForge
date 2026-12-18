using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace JA_ServerForge.App.Controls;

/// <summary>Drag-and-drop reordering inside one ListBox. Dragging starts from anywhere on a row except its
/// input controls; dropping on another row moves the dragged item to that row's position.</summary>
public static class ListReorder
{
    public static void Attach<T>(ListBox list, Action<T, int> moveTo, Func<IList<T>> items) where T : class
    {
        var format = DataFormat.CreateInProcessFormat<T>("jasf-reorder-" + typeof(T).Name);
        DragDrop.SetAllowDrop(list, true);
        list.AddHandler(InputElement.PointerPressedEvent, async (_, e) =>
        {
            if (!e.GetCurrentPoint(list).Properties.IsLeftButtonPressed) return;
            if (e.Source is Control src && (src.FindAncestorOfType<TextBox>(true) != null || src.FindAncestorOfType<ComboBox>(true) != null || src.FindAncestorOfType<CheckBox>(true) != null || src.FindAncestorOfType<Avalonia.Controls.Primitives.Popup>(true) != null)) return;
            var row = (e.Source as Control)?.FindAncestorOfType<ListBoxItem>(true);
            if (row?.DataContext is not T item) return;
            list.SelectedItem = item;
            var data = new DataTransfer();
            data.Add(DataTransferItem.Create(format, item));
            await DragDrop.DoDragDropAsync(e, data, DragDropEffects.Move);
        }, RoutingStrategies.Tunnel);
        list.AddHandler(DragDrop.DragOverEvent, (_, e) =>
        {
            e.DragEffects = e.DataTransfer.Contains(format) ? DragDropEffects.Move : DragDropEffects.None;
        });
        list.AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            if (e.DataTransfer.TryGetValue(format) is not T dragged) return;
            var target = (e.Source as Control)?.FindAncestorOfType<ListBoxItem>(true)?.DataContext as T;
            var all = items();
            int to = target != null ? all.IndexOf(target) : all.Count - 1;
            if (to >= 0) moveTo(dragged, to);
        });
    }
}
