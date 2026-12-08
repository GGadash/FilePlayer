using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MFSP.Core;

namespace MFSP.App;

public partial class MainWindow
{
    private Point dragOrigin;
    private PlaylistItem? dragItem;
    private void PlaylistDragStart(object sender, MouseButtonEventArgs e)
    {
        dragItem = e.OriginalSource is TextBlock { Tag: "DragHandle", DataContext: PlaylistItem item } ? item : null;
        dragOrigin = e.GetPosition(PlaylistGrid);
        if (dragItem != null && PlaylistGrid.SelectedItems.Contains(dragItem)) e.Handled = true;
    }
    private void PlaylistDragMove(object sender, MouseEventArgs e)
    {
        if (dragItem == null || e.LeftButton != MouseButtonState.Pressed) return;
        var point = e.GetPosition(PlaylistGrid);
        if (Math.Abs(point.X - dragOrigin.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(point.Y - dragOrigin.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        var item = dragItem; dragItem = null;
        DragDrop.DoDragDrop(PlaylistGrid, new DataObject("MFSP.PlaylistItem", PlaylistGrid.SelectedItems.Contains(item) ? PlaylistGrid.SelectedItems.OfType<PlaylistItem>().Select(i => i.Id).ToArray() : new[] { item.Id }), DragDropEffects.Move);
    }
    private void PlaylistDragOver(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent("MFSP.PlaylistItem")) return;
        e.Effects = DragDropEffects.Move; e.Handled = true;
        var point = e.GetPosition(PlaylistGrid);
        var scroll = FindScroll(PlaylistGrid);
        if (point.Y < 35) scroll?.LineUp(); else if (point.Y > PlaylistGrid.ActualHeight - 35) scroll?.LineDown();
    }
    private static ScrollViewer? FindScroll(DependencyObject parent)
    {
        if (parent is ScrollViewer scroll) return scroll;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            if (FindScroll(VisualTreeHelper.GetChild(parent, i)) is { } child) return child;
        return null;
    }
    private void PlaylistReorderDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData("MFSP.PlaylistItem") is not Guid[] ids) return;
        e.Handled = true;
        var selected = ids.ToHashSet();
        var row = ItemsControl.ContainerFromElement(PlaylistGrid, e.OriginalSource as DependencyObject) as DataGridRow;
        ReplaceOrder(PlaylistOrder.Drop(entries, selected, (row?.Item as PlaylistItem)?.Id));
        foreach (var item in entries.Where(i => selected.Contains(i.Id))) PlaylistGrid.SelectedItems.Add(item);
        Report("Playlist reordered. Changes apply on next Play; save the playlist to retain the order.");
    }
}
