using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using MFSP.Core;

namespace MFSP.App;

public partial class MainWindow
{
    private void InitializeTextSettings()
    {
        var options = TextFiles.Candidates;
        TextFiles.Configure(new[] { ".txt", ".text" });
        try
        {
            var path = Path.Combine(dataFolder, "text-extensions.json");
            if (File.Exists(path) && new FileInfo(path).Length < 32000)
            {
                var saved = JsonSerializer.Deserialize<TextExtensionPreferences>(File.ReadAllText(path));
                if (saved != null)
                {
                    var validated = saved.Options.Select(TextFiles.Normalize).ToArray();
                    TextFiles.Configure(saved.Enabled);
                    options = options.Concat(validated).Concat(TextFiles.Enabled).Distinct().ToArray();
                }
            }
        }
        catch (Exception ex) { Report("Text extension settings reset: " + ex.Message); }
        foreach (var extension in options) AddTextOption(extension, TextFiles.Enabled.Contains(extension));
    }
    private void AddTextOption(string extension, bool selected)
    {
        TextExtensionOptions.Children.Add(new CheckBox { Content = extension, IsChecked = selected, MinWidth = 75 });
    }
    private void AddTextExtensionClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var extension = TextFiles.Normalize(CustomTextExtension.Text);
            if (TextExtensionOptions.Children.OfType<CheckBox>().Any(b => (string)b.Content == extension)) throw new InvalidDataException("That extension is already listed.");
            AddTextOption(extension, false); CustomTextExtension.Clear();
        }
        catch (Exception ex) { Report(ex.Message); }
    }
    private void RemoveCustomTextExtensionsClick(object sender, RoutedEventArgs e)
    {
        foreach (var box in TextExtensionOptions.Children.OfType<CheckBox>().Where(b => b.IsChecked != true && !TextFiles.Candidates.Contains((string)b.Content)).ToArray())
            TextExtensionOptions.Children.Remove(box);
        Report("Unchecked custom extensions removed. Save text extensions to retain this change.");
    }
    private void SaveTextExtensionsClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var boxes = TextExtensionOptions.Children.OfType<CheckBox>().ToArray();
            var enabled = boxes.Where(b => b.IsChecked == true).Select(b => TextFiles.Normalize((string)b.Content)).ToArray();
            var settings = new TextExtensionPreferences(boxes.Select(b => (string)b.Content).ToArray(), enabled);
            Directory.CreateDirectory(dataFolder);
            var path = Path.Combine(dataFolder, "text-extensions.json");
            File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(settings));
            File.Move(path + ".tmp", path, true);
            TextFiles.Configure(enabled);
            PlaylistGrid.Items.Refresh();
            Report("Text extensions saved. Applies to new imports and the next file load. Existing playlist rows are retained.");
        }
        catch (Exception ex) { Report("Could not save text extensions: " + ex.Message); }
    }
    private sealed record TextExtensionPreferences(string[] Options, string[] Enabled);
}
