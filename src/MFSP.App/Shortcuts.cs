using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using MFSP.Core;

namespace MFSP.App;

public sealed class ShortcutRow
{
    public string Action { get; set; } = "";
    public string KeyName { get; set; } = "";
    public Key DefaultKey { get; init; }
    public string DefaultGesture { get; init; } = "";
    public FixedCommand? Command { get; init; }
}

public partial class MainWindow
{
    private readonly ObservableCollection<ShortcutRow> shortcutRows = new();
    private Dictionary<Key, Key> shortcuts = new();
    private Dictionary<(Key, ModifierKeys), FixedCommand> commandShortcuts = new();
    private static readonly (string Name, string Gesture, FixedCommand Command)[] commandDefaults =
    [ ("Next file", "Ctrl+Shift+F", FixedCommand.NextFile), ("Next file (arrow)", "Ctrl+Shift+Right", FixedCommand.NextFile),
      ("Next file (page key)", "Ctrl+Alt+PageDown", FixedCommand.NextFile),
      ("Previous file", "Ctrl+Shift+B", FixedCommand.PreviousFile), ("Previous file (arrow)", "Ctrl+Shift+Left", FixedCommand.PreviousFile),
      ("Previous file (page key)", "Ctrl+Alt+PageUp", FixedCommand.PreviousFile),
      ("Toggle content interaction", "Ctrl+Shift+Alt+I", FixedCommand.ToggleWebInteraction), ("Playback menu", "Ctrl+Shift+Alt+M", FixedCommand.PlaybackMenu),
      ("Playback menu (Menu key)", "Ctrl+Alt+Menu", FixedCommand.PlaybackMenu),
      ("Show / hide playback bar", "Ctrl+Alt+Shift+Menu", FixedCommand.TogglePlaybackControls),
      ("Playback bar (letter key)", "Ctrl+Alt+Shift+C", FixedCommand.TogglePlaybackControls),
      ("Cycle web zoom", "Ctrl+Alt+Shift+0", FixedCommand.WebZoomCycle), ("Web: fit to window", "Ctrl+Alt+Shift+1", FixedCommand.WebFitWindow),
      ("Web: fit width", "Ctrl+Alt+Shift+2", FixedCommand.WebFitWidth), ("Web: fit height", "Ctrl+Alt+Shift+3", FixedCommand.WebFitHeight),
      ("Web: 100%", "Ctrl+Alt+Shift+4", FixedCommand.WebActualSize) ];
    private static readonly (string Name, Key Key)[] shortcutDefaults =
    [ ("Play", Key.P), ("Stop", Key.S), ("Pause / resume", Key.Space), ("Auto", Key.A), ("Manual", Key.M),
      ("Next page / item", Key.PageDown), ("Previous page / item", Key.PageUp), ("Toggle fullscreen", Key.F11), ("Leave fullscreen", Key.Escape) ];
    private static string KeyLabel(Key key) => key == Key.PageDown ? "PageDown" : key == Key.PageUp ? "PageUp" : key.ToString();
    private void InitializeShortcuts()
    {
        foreach (var entry in shortcutDefaults) shortcutRows.Add(new ShortcutRow { Action = entry.Name, KeyName = KeyLabel(entry.Key), DefaultKey = entry.Key });
        foreach (var entry in commandDefaults) shortcutRows.Add(new ShortcutRow { Action = entry.Name, KeyName = entry.Gesture, DefaultGesture = entry.Gesture, Command = entry.Command });
        shortcuts = ValidateShortcuts();
        try
        {
            var path = Path.Combine(dataFolder, "shortcuts.json");
            if (File.Exists(path))
            {
                var saved = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path));
                if (saved != null && !saved.ContainsKey("Toggle content interaction") && saved.TryGetValue("Toggle web interaction", out var oldInteraction)) saved["Toggle content interaction"] = oldInteraction;
                foreach (var row in shortcutRows) if (saved?.TryGetValue(row.Action, out var key) == true) row.KeyName = key;
                shortcuts = ValidateShortcuts();
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or InvalidDataException)
        {
            foreach (var row in shortcutRows) row.KeyName = row.Command != null ? row.DefaultGesture : KeyLabel(row.DefaultKey);
            shortcuts = ValidateShortcuts();
            Report("Using default shortcuts: " + ex.Message);
        }
        ShortcutEditor.ItemsSource = shortcutRows;
    }
    private Dictionary<Key, Key> ValidateShortcuts()
    {
        var result = new Dictionary<Key, Key>();
        var commands = new Dictionary<(Key, ModifierKeys), FixedCommand>();
        foreach (var row in shortcutRows)
        {
            if (row.Command is { } command)
            {
                var gesture = ParseCommandGesture(row.KeyName);
                if (!commands.TryAdd(gesture, command)) throw new InvalidDataException($"{row.KeyName} is assigned more than once.");
                continue;
            }
            if (!Enum.TryParse<Key>(row.KeyName.Trim(), true, out var key) || !Enum.IsDefined(key) ||
                !(key >= Key.A && key <= Key.Z || key >= Key.F1 && key <= Key.F24 || key is Key.Space or Key.PageDown or Key.PageUp or Key.Escape or Key.Home or Key.End or Key.Insert or Key.Delete || key >= Key.D0 && key <= Key.D9))
                throw new InvalidDataException($"{row.Action}: use a letter, number (D0–D9), function key (F1–F24), Space, PageUp/PageDown, Home/End, Insert/Delete or Escape. Left/Right are reserved.");
            if (!result.TryAdd(key, row.DefaultKey)) throw new InvalidDataException($"{key} is assigned more than once.");
        }
        commandShortcuts = commands;
        return result;
    }
    private static (Key, ModifierKeys) ParseCommandGesture(string text)
    {
        var parts = text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        ModifierKeys modifiers = ModifierKeys.None;
        foreach (var part in parts.SkipLast(1))
            modifiers |= part.ToLowerInvariant() switch { "ctrl" or "control" => ModifierKeys.Control, "alt" => ModifierKeys.Alt, "shift" => ModifierKeys.Shift, _ => throw new InvalidDataException("Use Ctrl, Alt or Shift modifiers.") };
        var name = parts.LastOrDefault() ?? "";
        if (name.Equals("Menu", StringComparison.OrdinalIgnoreCase)) name = "Apps";
        if (name.Length == 1 && char.IsDigit(name[0])) name = "D" + name;
        if (!Enum.TryParse<Key>(name, true, out var key) || !Enum.IsDefined(key) ||
            !(key >= Key.A && key <= Key.Z || key >= Key.D0 && key <= Key.D9 || key >= Key.F1 && key <= Key.F24 || key is Key.Left or Key.Right or Key.Up or Key.Down or Key.PageUp or Key.PageDown or Key.Home or Key.End or Key.Apps))
            throw new InvalidDataException("Use a letter, digit, arrow, page key or function key with Ctrl+Shift or Ctrl+Alt.");
        if (!modifiers.HasFlag(ModifierKeys.Control) || (modifiers & (ModifierKeys.Shift | ModifierKeys.Alt)) == 0)
            throw new InvalidDataException("Web-safe shortcuts need Ctrl+Shift or Ctrl+Alt (optionally both).");
        if (modifiers == (ModifierKeys.Control | ModifierKeys.Alt) && key == Key.Delete)
            throw new InvalidDataException("That combination is reserved by Windows.");
        return (key, modifiers);
    }
    private FixedCommand? ResolveCommand(int virtualKey, bool control, bool shift, bool alt)
    {
        var key = KeyInterop.KeyFromVirtualKey(virtualKey);
        if (key >= Key.NumPad0 && key <= Key.NumPad9) key = Key.D0 + (key - Key.NumPad0);
        var modifiers = (control ? ModifierKeys.Control : ModifierKeys.None) | (shift ? ModifierKeys.Shift : ModifierKeys.None) | (alt ? ModifierKeys.Alt : ModifierKeys.None);
        return commandShortcuts.TryGetValue((key, modifiers), out var command) ? command : null;
    }
    private string CommandLabel(FixedCommand command) => shortcutRows.First(r => r.Command == command).KeyName;
    private void SaveShortcutsClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var validated = ValidateShortcuts();
            Directory.CreateDirectory(dataFolder);
            File.WriteAllText(Path.Combine(dataFolder, "shortcuts.json"), JsonSerializer.Serialize(shortcutRows.ToDictionary(x => x.Action, x => x.KeyName), new JsonSerializerOptions { WriteIndented = true }));
            shortcuts = validated;
            RefreshKeyRoutes();
            Report("Shortcuts saved. Combination rows work in FilePlayer with web interaction on or off. Interactive websites retain ordinary keys.");
        }
        catch (Exception ex) { Report(ex.Message); }
    }
    private void ResetShortcutsClick(object sender, RoutedEventArgs e)
    {
        foreach (var row in shortcutRows) row.KeyName = row.Command != null ? row.DefaultGesture : KeyLabel(row.DefaultKey);
        ShortcutEditor.Items.Refresh();
        SaveShortcutsClick(sender, e);
    }
    private bool IsPresentationKey(Key key) => key is Key.Left or Key.Right || shortcuts.ContainsKey(key);
    private Key CanonicalKey(Key key) => key is Key.Left or Key.Right ? key : shortcuts.GetValueOrDefault(key, Key.None);
}
