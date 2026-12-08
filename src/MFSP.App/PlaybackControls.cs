using System;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using MFSP.Core;

namespace MFSP.App;

public partial class MainWindow
{
    private FocusedKeyboardHook? focusedKeys;
    private System.Windows.Forms.ContextMenuStrip? playbackMenu;
    private volatile Dictionary<(IntPtr, int, bool, bool, bool), Action> keyRoutes = new();
    private void RefreshKeyRoutes()
    {
        var routes = new Dictionary<(IntPtr, int, bool, bool, bool), Action>();
        var handles = outputs.Values.Where(w => w.IsVisible).Select(Handle).Append(Handle(this)).ToList();
        handles.AddRange(outputs.Values.Where(w => w.ControlsVisible).Select(w => w.ControlsHandle));
        if (currentFrame is INativeDocumentSession ppt) handles.Add(ppt.WindowHandle);
        if (playbackMenu != null) handles.Add(playbackMenu.Handle);
        foreach (var handle in handles.Where(h => h != IntPtr.Zero))
        for (int key = 8; key <= 255; key++)
        for (int modifiers = 0; modifiers < 8; modifiers++)
        {
            var ctrl = (modifiers & 1) != 0; var shift = (modifiers & 2) != 0; var alt = (modifiers & 4) != 0;
            if (ResolveFocusedKey(handle, key, ctrl, shift, alt) is { } action) routes[(handle, key, ctrl, shift, alt)] = action;
        }
        keyRoutes = routes;
    }
    private static IntPtr Handle(Window window) => new WindowInteropHelper(window).Handle;
    private void InitializeFocusedKeys()
    {
        try { focusedKeys ??= new FocusedKeyboardHook(Dispatcher, (window, key, ctrl, shift, alt) => keyRoutes.GetValueOrDefault((window, key, ctrl, shift, alt))); }
        catch (Exception ex) { Report(ex.Message + " Use the Controls button while shortcuts are unavailable."); }
    }
    private Action? ResolveFocusedKey(IntPtr foreground, int virtualKey, bool control, bool shift, bool alt)
    {
        var main = foreground == Handle(this);
        var output = outputs.Values.Any(w => w.IsVisible && (foreground == Handle(w) || foreground == w.ControlsHandle));
        var native = currentFrame is INativeDocumentSession ppt && foreground == ppt.WindowHandle;
        var menu = playbackMenu != null && foreground == playbackMenu.Handle;
        if (!main && !output && !native && !menu) return null;
        var command = ResolveCommand(virtualKey, control, shift, alt);
        if (playbackMenu?.Visible == true) return command == FixedCommand.PlaybackMenu ? () => playbackMenu?.Close() : command == FixedCommand.TogglePlaybackControls ? () => { playbackMenu?.Close(); TogglePlaybackControls(); } : null;
        if (main && IsEditingInput(Keyboard.FocusedElement as DependencyObject)) return null;
        if (command is { } fixedCommand) return async () => await Guard(() => RunFixedCommandAsync(fixedCommand));
        if ((output && currentFrame is WebFrame || native) && WebInteraction.IsChecked == true) return null;
        var key = KeyInterop.KeyFromVirtualKey(virtualKey);
        if (control && !shift && !alt && key is Key.Left or Key.Right)
            return async () => await Guard(() => HandleInputAsync(key, true));
        if (!control && !shift && !alt && IsPresentationKey(key))
            return async () => await Guard(() => HandleKeyAsync(key));
        return null;
    }
    private Task RunFixedCommandAsync(FixedCommand command)
    {
        switch (command)
        {
            case FixedCommand.NextFile: return player.AdvanceAsync(1);
            case FixedCommand.PreviousFile: return player.AdvanceAsync(-1);
            case FixedCommand.ToggleWebInteraction: WebInteraction.IsChecked = WebInteraction.IsChecked != true; break;
            case FixedCommand.TogglePlaybackControls: TogglePlaybackControls(); break;
            case FixedCommand.PlaybackMenu: ShowPlaybackMenu(); break;
            case FixedCommand.WebZoomCycle: WebZoomChoice.SelectedIndex = (WebZoomChoice.SelectedIndex + 1) % 4; break;
            case FixedCommand.WebFitWindow: WebZoomChoice.SelectedIndex = 0; break;
            case FixedCommand.WebFitWidth: WebZoomChoice.SelectedIndex = 1; break;
            case FixedCommand.WebFitHeight: WebZoomChoice.SelectedIndex = 2; break;
            case FixedCommand.WebActualSize: WebZoomChoice.SelectedIndex = 3; break;
        }
        return Task.CompletedTask;
    }
    private void WebInteractionChanged(object sender, RoutedEventArgs e)
    {
        ApplyWebInteraction();
        if (interactionSettingsReady) { RefreshKeyRoutes(); SavePresentationSettings(); }
    }
    private void ApplyWebInteraction()
    {
        if (WebInteraction == null) return;
        var enabled = WebInteraction.IsChecked == true;
        foreach (var output in outputs.Values) output.SetContentInteraction(enabled);
        if (currentFrame is WebFrame web)
        {
            web.Browser.IsEnabled = enabled;
            if (!enabled && audience != null && FocusedKeyboardHook.Foreground == Handle(audience)) audience.Focus();
        }
        if (currentFrame is INativeDocumentSession native && audience != null)
        {
            // Native Office interaction belongs to its real window, not the DWM mirror.
            audience.Topmost = !enabled;
            if (enabled) SetForegroundWindow(native.WindowHandle);
            else { audience.Show(); audience.Activate(); }
        }
    }
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    private void TogglePlaybackControls()
    {
        if (audience?.ControlsVisible == true) { foreach(var output in outputs.Values) output.DismissControls(); }
        else { OverlayEnabled.IsChecked = true; foreach(var output in outputs.Values) output.RevealControls(); }
    }
    private void PlaybackMenuClick(object sender, RoutedEventArgs e) => ShowPlaybackMenu();
    private void ShowPlaybackMenu(AudienceWindow? source = null)
    {
        if (playbackMenu?.Visible == true) { playbackMenu.Close(); return; }
        var foreground = FocusedKeyboardHook.Foreground;
        source ??= outputs.Values.FirstOrDefault(w => w.IsVisible && (Handle(w) == foreground || w.ControlsHandle == foreground));
        System.Drawing.Point anchor;
        if (source != null)
        {
            var corner = source.PlaybackMenuAnchor();
            anchor = new System.Drawing.Point((int)corner.X, (int)corner.Y);
        }
        else if (currentFrame is INativeDocumentSession ppt && foreground == ppt.WindowHandle)
        {
            GetMenuWindowRect(foreground, out var bounds);
            anchor = new System.Drawing.Point(bounds.Right - 12, bounds.Top + 24);
        }
        else
        {
            var corner = PointToScreen(new Point(Math.Min(ActualWidth - 12, 300), 150));
            anchor = new System.Drawing.Point((int)corner.X, (int)corner.Y);
        }
        var menu = new System.Windows.Forms.ContextMenuStrip { ShowImageMargin = false, Renderer = new System.Windows.Forms.ToolStripProfessionalRenderer(new PlaybackMenuColors()), BackColor = PlaybackMenuColors.Resource("PanelBackground"), ForeColor = PlaybackMenuColors.Resource("Ink"), Font = new System.Drawing.Font("Segoe UI", 9) };
        playbackMenu = menu;
        void Add(string title, Func<Task> action, string shortcut = "")
        {
            var item = new System.Windows.Forms.ToolStripMenuItem(title) { ShortcutKeyDisplayString = shortcut };
            item.Click += async (_, _) => { menu.Close(); await Guard(action); };
            menu.Items.Add(item);
        }
        Add("Play", PlayAsync);
        Add(player.State == PlaybackState.Paused ? "Resume" : "Pause", () => { if (player.State == PlaybackState.Paused) player.Resume(); else player.Pause(); return Task.CompletedTask; });
        Add("Stop", () => { StopClick(this, new RoutedEventArgs()); return Task.CompletedTask; });
        menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        Add("Next slide / page", () => player.StepAsync(1));
        Add("Previous slide / page", () => player.StepAsync(-1));
        Add("Next file", () => player.AdvanceAsync(1), CommandLabel(FixedCommand.NextFile));
        Add("Previous file", () => player.AdvanceAsync(-1), CommandLabel(FixedCommand.PreviousFile));
        menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        Add("Auto", () => { player.SetAutomatic(true); return Task.CompletedTask; });
        Add("Manual", () => { player.SetAutomatic(false); return Task.CompletedTask; });
        Add(WebInteraction.IsChecked == true ? "Lock content interaction" : "Unlock content interaction", () => RunFixedCommandAsync(FixedCommand.ToggleWebInteraction), CommandLabel(FixedCommand.ToggleWebInteraction));
        Add(RepeatList.IsChecked == true ? "Turn loop off" : "Turn loop on", () => { RepeatList.IsChecked = RepeatList.IsChecked != true; return Task.CompletedTask; });
        Add(showPreview ? "Hide presenter preview" : "Show presenter preview", () => { ShowPreviewSetting.IsChecked = !showPreview; return Task.CompletedTask; });
        Add(audience?.ControlsVisible == true ? "Hide playback controls" : "Show playback controls", () => { TogglePlaybackControls(); return Task.CompletedTask; });
        Add("Settings…", () => { Tabs.SelectedItem = Tabs.Items.OfType<TabItem>().First(t => (string)t.Header == "Settings"); Show(); Activate(); return Task.CompletedTask; });
        Add("Cycle web zoom", () => RunFixedCommandAsync(FixedCommand.WebZoomCycle));
        Add("Toggle fullscreen", () => { audience?.ToggleFullScreen(); SetOutputFrame(currentFrame); return Task.CompletedTask; });
        menu.Closed += (_, _) => { if (ReferenceEquals(playbackMenu, menu)) playbackMenu = null; Dispatcher.BeginInvoke(() => menu.Dispose()); };
        menu.Show(anchor, source?.MenuAbove == true ? System.Windows.Forms.ToolStripDropDownDirection.AboveRight : System.Windows.Forms.ToolStripDropDownDirection.BelowRight);
        RefreshKeyRoutes();
    }
    [StructLayout(LayoutKind.Sequential)] private struct MenuRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll", EntryPoint = "GetWindowRect")] private static extern bool GetMenuWindowRect(IntPtr window, out MenuRect bounds);
    private void WebZoomModeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (syncingWebZoom || WebZoomChoice.SelectedIndex < 0) return;
        if (currentFrame is WebFrame) { liveZoomOverride = new ZoomSetting((WebZoomMode)WebZoomChoice.SelectedIndex, liveZoomOverride?.Percent ?? 100); ApplyPresentationZoom(currentFrame); }
    }
}
