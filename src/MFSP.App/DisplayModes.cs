using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using MFSP.Core;

namespace MFSP.App;

public sealed record DisplayModePreferences(AudienceMode Primary = AudienceMode.ActualSize, AudienceMode Extended = AudienceMode.Borderless);

public partial class MainWindow
{
    private bool displayModesReady;
    private void InitializeDisplayModes()
    {
        try
        {
            var path = Path.Combine(dataFolder, "display-modes.json");
            if (File.Exists(path))
            {
                var saved = JsonSerializer.Deserialize<DisplayModePreferences>(File.ReadAllText(path));
                if (saved != null && Enum.IsDefined(saved.Primary) && Enum.IsDefined(saved.Extended))
                { OutputMode.SelectedIndex = (int)saved.Primary; ExtendedOutputMode.SelectedIndex = (int)saved.Extended; }
            }
        }
        catch (Exception ex) { Report("Using default display modes: " + ex.Message); }
        displayModesReady = true;
    }
    private void SaveDisplayModes()
    {
        try
        {
            Directory.CreateDirectory(dataFolder);
            var path = Path.Combine(dataFolder, "display-modes.json");
            File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(new DisplayModePreferences((AudienceMode)OutputMode.SelectedIndex, (AudienceMode)ExtendedOutputMode.SelectedIndex)));
            File.Move(path + ".tmp", path, true);
        }
        catch (Exception ex) { Report("Display modes could not be saved: " + ex.Message); }
    }
    private bool IsPrimaryOutput(string device) => System.Windows.Forms.Screen.AllScreens.Any(s => s.DeviceName == device && s.Primary);
    private AudienceMode ModeForOutput(string device) => (AudienceMode)(IsPrimaryOutput(device) ? OutputMode.SelectedIndex : ExtendedOutputMode.SelectedIndex);
    private AudienceWindow? PreferredAudience() => outputs.OrderBy(p => IsPrimaryOutput(p.Key)).Select(p => p.Value).FirstOrDefault();
    private void ApplyOutputModes()
    {
        syncingOutputMode = true;
        try { foreach (var pair in outputs) pair.Value.SetMode(ModeForOutput(pair.Key)); }
        finally { syncingOutputMode = false; }
        if (currentFrame != null) SetOutputFrame(currentFrame);
    }
    private void OutputClosed(string device, AudienceWindow window)
    {
        // Detach live WebView before transferring it to a surviving window.
        window.SetFrame(null);
        if (changingDisplays) return;
        outputs.Remove(device);
        if (window == audience) audience = PreferredAudience();
        if (outputs.Count == 0)
        {
            player.Stop();
            Report("All audience windows closed. Display selection retained; press Play to reopen.");
        }
        else
        {
            SetOutputFrame(currentFrame);
            Report("Content window closed; remaining audience displays continue playing. Apply / show audience reopens selected windows.");
        }
        UpdateOutputStatus();
        RefreshKeyRoutes();
    }
    private void ConfirmPresentationExit(object? sender, CancelEventArgs e)
    {
        e.Cancel = !CanExitPresentation(() => MessageBox.Show(this, "A presentation is running. Close FilePlayer and stop playback on all displays?", "Stop presentation and exit?", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes);
    }
    private bool CanExitPresentation(Func<bool> confirm) => player.State is not (PlaybackState.Playing or PlaybackState.Paused or PlaybackState.Loading) || confirm();
}
