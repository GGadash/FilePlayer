using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace MFSP.App;

public partial class MainWindow
{
    private readonly Dictionary<string, AudienceWindow> outputs = new();
    private bool changingDisplays;
    private bool capturingWeb;
    private double lastCapture;
    private void RefreshDisplays()
    {
        var selected = DisplayChoices.Children.OfType<CheckBox>().Where(x => x.IsChecked == true).Select(x => (string)x.Tag).ToHashSet();
        var hadChoices = DisplayChoices.Children.Count > 0;
        changingDisplays = true;
        DisplayChoices.Children.Clear();
        var screens = System.Windows.Forms.Screen.AllScreens;
        var primary = Array.FindIndex(screens, s => s.Primary);
        PrimaryDisplayInfo.Text = $"Windows primary: Display {primary + 1}. {screens.Length} display(s) detected. Change the primary in Windows Settings → System → Display.";
        for (var i = 0; i < screens.Length; i++)
        {
            var screen = screens[i];
            var box = new CheckBox { Tag = screen.DeviceName, Content = $"Display {i + 1}{(screen.Primary ? " · Primary" : "")} · {screen.Bounds.Width}×{screen.Bounds.Height}", IsChecked = selected.Contains(screen.DeviceName), ToolTip = screen.DeviceName };
            box.Click += (_, _) => { if (!changingDisplays) DisplayPreset.SelectedIndex = 3; };
            DisplayChoices.Children.Add(box);
        }
        changingDisplays = false;
        if (!hadChoices || DisplayPreset.SelectedIndex != 3) ApplyDisplayPreset();
        UpdateOutputStatus();
    }
    private void DisplayPresetChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!changingDisplays && DisplayChoices != null) ApplyDisplayPreset();
    }
    private void ApplyDisplayPreset()
    {
        if (DisplayPreset.SelectedIndex == 3) return;
        var screens = System.Windows.Forms.Screen.AllScreens;
        var selected = MFSP.Core.DisplaySelection.ForPreset(screens.Length, Array.FindIndex(screens, s => s.Primary), DisplayPreset.SelectedIndex).ToHashSet();
        changingDisplays = true;
        foreach (var box in DisplayChoices.Children.OfType<CheckBox>())
        {
            var index = Array.FindIndex(screens, s => s.DeviceName == (string)box.Tag);
            box.IsChecked = selected.Contains(index);
        }
        changingDisplays = false;
    }
    private void RefreshDisplaysClick(object sender, RoutedEventArgs e) => RefreshDisplays();
    private void DisplaysChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() =>
    {
        var showing = outputs.Count > 0;
        RefreshDisplays();
        if (showing) { player.Pause(); ShowAudience(); Report("Display configuration changed. Playback paused; review outputs and Resume when ready."); }
    });
    private void ShowAudience()
    {
        var selected = DisplayChoices.Children.OfType<CheckBox>().Where(x => x.IsChecked == true).Select(x => (string)x.Tag).ToHashSet();
        var screens = System.Windows.Forms.Screen.AllScreens;
        selected.IntersectWith(screens.Select(s => s.DeviceName));
        if (selected.Count == 0) { player.Pause(); CloseOutputs(); Report("Select at least one audience display, then Apply / show audience."); return; }
        changingDisplays = true;
        foreach (var key in outputs.Keys.Where(key => !selected.Contains(key)).ToArray()) { outputs[key].SetFrame(null); outputs[key].Close(); outputs.Remove(key); }
        foreach (var key in selected)
        {
            if (outputs.ContainsKey(key)) continue;
            var window = new AudienceWindow { PresenterHandle = Handle(this) };
            outputs.Add(key, window);
            window.PreviewKeyDown += PresentationKey;
            window.ControlsRequested += () => ShowPlaybackMenu(window);
            window.ToggleControlsRequested += TogglePlaybackControls;
            window.InteractionRequested += enabled => WebInteraction.IsChecked = enabled;
            window.ControlRequested += command => _ = Guard(() => HandleAudienceControlAsync(command));
            window.SeekRequested += seconds => _ = Guard(() => HandleAudienceSeekAsync(seconds));
            window.ModeChanged += mode =>
            {
                if (syncingOutputMode) return;
                syncingOutputMode = true;
                var primary = IsPrimaryOutput(key);
                (primary ? OutputMode : ExtendedOutputMode).SelectedIndex = (int)mode;
                foreach (var other in outputs.Where(p => p.Value != window && IsPrimaryOutput(p.Key) == primary)) other.Value.SetMode(mode);
                syncingOutputMode = false;
                SaveDisplayModes();
            };
            window.Closed += (_, _) =>
            {
                OutputClosed(key, window);
            };
        }
        // Detach the single live browser before assigning its new owner.
        foreach (var window in outputs.Values) window.SetFrame(null);
        audience = PreferredAudience();
        syncingOutputMode = true;
        foreach (var pair in outputs)
        {
            pair.Value.ShowOnDisplay(Array.FindIndex(screens, s => s.DeviceName == pair.Key), ModeForOutput(pair.Key));
            pair.Value.SetFitWidth(FitWidth.IsChecked == true);
        }
        syncingOutputMode = false;
        SetOutputFrame(currentFrame);
        changingDisplays = false;
        var presenter = System.Windows.Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(this).Handle);
        if (KeepPresenterFocus.IsChecked == true && !selected.Contains(presenter.DeviceName)) { Tabs.SelectedIndex = 2; Activate(); Focus(); }
    }
    private void SetOutputFrame(object? frame)
    {
        if (frame is INativeDocumentSession ppt && audience != null)
        {
            var key = outputs.First(p => p.Value == audience).Key;
            var mode = ModeForOutput(key);
            ppt.Position(audience.WindowBounds, mode);
            // Present the live PowerPoint window through DWM in every selected output.
            // The selected audience window stays above the native show so its common
            // overlay remains available for file and slide navigation.
            foreach (var window in outputs.Values)
            {
                if (!window.IsVisible) window.Show();
                window.SetFrame(ppt);
            }
            ConfigureAudienceControls();
            ApplyWebInteraction();
            var presenterScreen = System.Windows.Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(this).Handle);
            if (KeepPresenterFocus.IsChecked == true && !outputs.ContainsKey(presenterScreen.DeviceName)) Activate();
            UpdateOutputStatus();
            return;
        }
        ApplyPresentationZoom(frame);
        foreach (var window in outputs.Values)
        {
            if (frame != null && !window.IsVisible) window.Show();
            window.SetFrame(frame is WebFrame web && window != audience ? web.Preview : frame);
        }
        ApplyWebInteraction();
        ApplyPresentationZoom(frame);
        ConfigureAudienceControls();
        UpdateOutputStatus();
    }
    private async Task MirrorWebAsync()
    {
        if (capturingWeb || outputs.Count < 2 || currentFrame is not WebFrame web || clock.Elapsed.TotalSeconds - lastCapture < 0.5) return;
        capturingWeb = true; lastCapture = clock.Elapsed.TotalSeconds;
        try
        {
            using var stream = new MemoryStream();
            await web.Browser.CoreWebView2.CapturePreviewAsync(Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat.Png, stream);
            if (!ReferenceEquals(currentFrame, web)) return;
            stream.Position = 0;
            var image = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad); image.Freeze();
            foreach (var window in outputs.Values.Where(w => w != audience)) window.SetFrame(image);
        }
        catch (Exception) { /* Keep the last frame if the browser is navigating or closing. */ }
        finally { capturingWeb = false; }
    }
    private void CloseOutputs()
    {
        changingDisplays = true;
        foreach (var window in outputs.Values.ToArray()) window.Close();
        outputs.Clear(); audience = null;
        changingDisplays = false;
    }
    private void ShowAudienceClick(object sender, RoutedEventArgs e) => ShowAudience();
}

