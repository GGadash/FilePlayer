using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MFSP.Core;

namespace MFSP.App;
public partial class MainWindow
{
    private long nextAddedOrder;
    private void MoveSelected(int direction)
    {
        var selected = PlaylistGrid.SelectedItems.OfType<PlaylistItem>().Select(i => i.Id).ToHashSet();
        ReplaceOrder(PlaylistOrder.Move(entries, selected, direction));
        foreach (var item in entries.Where(i => selected.Contains(i.Id))) PlaylistGrid.SelectedItems.Add(item);
        Report("Selected rows moved together. Changes apply on next Play.");
    }
    private async Task RemoveSelectedAsync()
    {
        var selected = PlaylistGrid.SelectedItems.OfType<PlaylistItem>().ToArray();
        foreach (var item in selected) entries.Remove(item);
        await player.UpdateEnabledAsync(entries);
        Report($"Removed {selected.Length} selected entries from the list; files on disk are unchanged.");
    }
    private void ClearListClick(object sender, RoutedEventArgs e)
    {
        player.Stop(); entries.Clear(); CloseOutputs(); UpdateOutputStatus();
        Report("Playlist cleared; files on disk are unchanged.");
    }
    private async void AddFolderRecursiveClick(object sender, RoutedEventArgs e)
    {
        Recursive.IsChecked = true; await Guard(async () => { await PickFolderAsync(); });
    }
    private async void PlaylistKeys(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Delete || Keyboard.FocusedElement is TextBox) return;
        e.Handled = true; await Guard(RemoveSelectedAsync);
    }
}
