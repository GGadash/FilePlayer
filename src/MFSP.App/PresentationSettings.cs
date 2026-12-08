using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MFSP.Core;

namespace MFSP.App;

public sealed record ZoomSetting(WebZoomMode Mode = WebZoomMode.FitWindow, double Percent = 100);
public sealed record PresentationPreferences(
    double UiScale = 1,
    Dictionary<string, ZoomSetting>? ZoomDefaults = null,
    bool ShowPreview = true,
    bool ShowFailureNotice = false,
    OverlayOptions? Overlay = null,
    bool ContentInteraction = false, int ControlsRevision = 0);

public partial class MainWindow
{
    private bool interactionSettingsReady;
    private double uiScale = 1;
    private Dictionary<string, ZoomSetting> zoomDefaults = new();
    private bool syncingWebZoom;
    private Guid? zoomItemId;
    private ZoomSetting? liveZoomOverride;
    private bool showPreview = true;
    private bool showFailureNotice;
    private OverlayOptions overlayOptions = new();
    private (string, ComboBox, TextBox)[] ZoomEditors() => [("Image", ImageZoomDefault, ImageZoomPercent), ("Text", TextZoomDefault, TextZoomPercent), ("Markdown", MarkdownZoomDefault, MarkdownZoomPercent), ("PDF", PdfZoomDefault, PdfZoomPercent), ("HTML", HtmlZoomDefault, HtmlZoomPercent), ("Website", WebsiteZoomDefault, WebsiteZoomPercent), ("Video", VideoZoomDefault, VideoZoomPercent)];
    private static string ZoomType(PlaylistItem item) => item.Kind == "Web" ? (MediaFiles.IsUrl(item.Path) || Path.GetExtension(item.Path).Equals(".url", StringComparison.OrdinalIgnoreCase) ? "Website" : "HTML") : item.Kind;
    private void InitializePresentationSettings()
    {
        try
        {
            var file = Path.Combine(dataFolder, "presentation-settings.json");
            if (File.Exists(file) && new FileInfo(file).Length < 100000)
            {
                var saved = JsonSerializer.Deserialize<PresentationPreferences>(File.ReadAllText(file));
                if (saved != null)
                {
                    uiScale = double.IsFinite(saved.UiScale) ? Math.Clamp(saved.UiScale, .75, 1.35) : 1;
                    zoomDefaults = (saved.ZoomDefaults ?? new()).Where(p => p.Value != null && Enum.IsDefined(p.Value.Mode) && double.IsFinite(p.Value.Percent) && p.Value.Percent is >= 25 and <= 500).ToDictionary(p => p.Key, p => p.Value);
                    showPreview = saved.ShowPreview;
                    showFailureNotice = saved.ShowFailureNotice;
                    overlayOptions = ValidateOverlay(saved.Overlay ?? new());
                    if (saved.ControlsRevision == 0) overlayOptions = overlayOptions with { HideSeconds = 3 };
                    WebInteraction.IsChecked = saved.ContentInteraction;
                }
            }
        }
        catch (Exception ex) { Report("Presentation settings reset: " + ex.Message); }
        foreach (var (type, choice, percent) in ZoomEditors()) { var setting = zoomDefaults.GetValueOrDefault(type) ?? new(); choice.SelectedIndex = (int)setting.Mode; percent.Text = setting.Percent.ToString(); }
        ShowPreviewSetting.IsChecked = showPreview;
        FailedMediaNotice.IsChecked = showFailureNotice;
        OverlayEnabled.IsChecked = overlayOptions.Enabled;
        OverlayCornerChoice.SelectedIndex = (int)overlayOptions.Corner;
        OverlaySizeChoice.SelectedIndex = overlayOptions.Size;
        OverlayHideChoice.SelectedIndex = HideChoiceIndex(overlayOptions.HideSeconds);
        OverlayOpacity.Value = overlayOptions.Opacity * 100;
        OverlayOnMirrors.IsChecked = overlayOptions.ShowOnMirrors;
        interactionSettingsReady = true;
        ApplyUiScale();
        ApplyPreviewVisibility();
        SourceInitialized += (_, _) =>
        {
            var screen = System.Windows.Forms.Screen.FromHandle(Handle(this));
            var dpi = VisualTreeHelper.GetDpi(this);
            MinWidth = Math.Min(MinWidth, screen.WorkingArea.Width / dpi.DpiScaleX);
            MinHeight = Math.Min(MinHeight, screen.WorkingArea.Height / dpi.DpiScaleY);
            Width = Math.Min(Width, screen.WorkingArea.Width / dpi.DpiScaleX);
            Height = Math.Min(Height, screen.WorkingArea.Height / dpi.DpiScaleY);
        };
    }
    private void ApplyUiScale() { AppLayout.LayoutTransform = new ScaleTransform(uiScale, uiScale); UiScaleLabel.Text = $"{uiScale:P0}"; }
    private void SavePresentationSettings()
    {
        try { Directory.CreateDirectory(dataFolder); var file = Path.Combine(dataFolder, "presentation-settings.json"); File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(new PresentationPreferences(uiScale, zoomDefaults, showPreview, showFailureNotice, overlayOptions, WebInteraction.IsChecked == true, 1))); File.Move(file + ".tmp", file, true); }
        catch (Exception ex) { Report("Settings could not be saved: " + ex.Message); }
    }
    private void ChangeUiScale(double change) { uiScale = Math.Clamp(Math.Round(uiScale + change, 2), .75, 1.35); ApplyUiScale(); SavePresentationSettings(); }
    private void UiSmallerClick(object sender, RoutedEventArgs e) => ChangeUiScale(-.1);
    private void UiLargerClick(object sender, RoutedEventArgs e) => ChangeUiScale(.1);
    private void UiResetClick(object sender, RoutedEventArgs e) { uiScale = 1; ApplyUiScale(); SavePresentationSettings(); }
    private static OverlayOptions ValidateOverlay(OverlayOptions value) => value with
    {
        Corner = Enum.IsDefined(value.Corner) ? value.Corner : OverlayCorner.BottomLeft,
        Size = Math.Clamp(value.Size, 0, 2),
        HideSeconds = value.HideSeconds is 0 or 3 or 5 or 8 or 12 ? value.HideSeconds : 5,
        Opacity = double.IsFinite(value.Opacity) ? Math.Clamp(value.Opacity, .45, 1) : .88
    };
    private static int HideChoiceIndex(int seconds) => seconds switch { 0 => 0, 3 => 1, 5 => 2, 8 => 3, 12 => 4, _ => 2 };
    private static int HideSeconds(int index) => index switch { 0 => 0, 1 => 3, 2 => 5, 3 => 8, 4 => 12, _ => 5 };
    private void PlaybackPresentationSettingChanged(object sender, RoutedEventArgs e)
    {
        // Range controls can raise their initial events while XAML is still
        // constructing the later overlay controls.
        if (ShowPreviewSetting == null || FailedMediaNotice == null || OverlayEnabled == null || OverlayCornerChoice == null || OverlaySizeChoice == null || OverlayHideChoice == null || OverlayOpacity == null || OverlayOnMirrors == null) return;
        showPreview = ShowPreviewSetting.IsChecked != false;
        showFailureNotice = FailedMediaNotice.IsChecked == true;
        overlayOptions = ValidateOverlay(new OverlayOptions(OverlayEnabled.IsChecked != false, (OverlayCorner)Math.Max(0, OverlayCornerChoice.SelectedIndex), Math.Max(0, OverlaySizeChoice.SelectedIndex), HideSeconds(OverlayHideChoice.SelectedIndex), OverlayOpacity.Value / 100, OverlayOnMirrors.IsChecked == true));
        ApplyPreviewVisibility();
        ConfigureAudienceControls();
        SavePresentationSettings();
    }
    private void ApplyPreviewVisibility()
    {
        if (PreviewHost == null) return;
        PreviewHost.Visibility = showPreview ? Visibility.Visible : Visibility.Collapsed;
        var grid = (Grid)PreviewHost.Parent;
        grid.RowDefinitions[1].Height = showPreview ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        if (!showPreview) Preview.Source = null;
        else Preview.Source = currentFrame is WebFrame web ? web.Preview : currentFrame as ImageSource;
    }
    private async Task ShowFailureNoticeAsync(PlaylistItem item, string error, CancellationToken token)
    {
        if (!showFailureNotice) return;
        var name = MediaFiles.IsUrl(item.Path) ? new Uri(item.Path).Host : Path.GetFileName(item.Path);
        if (string.IsNullOrWhiteSpace(name)) name = "this item";
        var message = $"Cannot play {name}. This PC may need compatible support for this file.";
        foreach (var output in outputs.Values) output.ShowFailureNotice(message);
        try { await Task.Delay(TimeSpan.FromSeconds(4), token); }
        finally { foreach (var output in outputs.Values) output.HideFailureNotice(); }
    }
    private static double ReadZoomPercent(string text) => double.TryParse(text.Trim().TrimEnd('%'), out var value) && double.IsFinite(value) && value is >= 25 and <= 500 ? value : throw new InvalidDataException("Choose a custom zoom from 25 to 500%.");
    private void SaveZoomDefaultsClick(object sender, RoutedEventArgs e)
    {
        try { var updated = ZoomEditors().ToDictionary(x => x.Item1, x => new ZoomSetting((WebZoomMode)Math.Max(0, x.Item2.SelectedIndex), ReadZoomPercent(x.Item3.Text))); zoomDefaults = updated; SavePresentationSettings(); liveZoomOverride = null; ApplyPresentationZoom(currentFrame); Report("Zoom defaults saved. Type default rows now use these settings."); }
        catch (Exception ex) { Report(ex.Message); }
    }
    private void EntryZoomChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is not ComboBox box || box.DataContext is not PlaylistItem item || box.SelectedIndex < 0 || box.SelectedIndex == item.ZoomChoice) return;
        var index = entries.IndexOf(item); if (index < 0) return;
        entries[index] = item with { Zoom = box.SelectedIndex == 0 ? null : (WebZoomMode)(box.SelectedIndex - 1) };
        liveZoomOverride = null; ApplyPresentationZoom(currentFrame);
    }
    private void EntryZoomPercentChanged(object sender, RoutedEventArgs e)
    {
        if (sender is not TextBox box || box.DataContext is not PlaylistItem item) return;
        try { var percent = ReadZoomPercent(box.Text); var index = entries.IndexOf(item); if (index >= 0) entries[index] = item with { ZoomPercent = percent }; liveZoomOverride = null; ApplyPresentationZoom(currentFrame); }
        catch (Exception ex) { box.Text = item.ZoomPercent.ToString(); Report(ex.Message); }
    }
    private void ApplyPresentationZoom(object? frame)
    {
        if (player?.Current is not { } current || frame == null) return;
        if (zoomItemId != current.Id) { zoomItemId = current.Id; liveZoomOverride = null; }
        var item = entries.FirstOrDefault(i => i.Id == current.Id) ?? current;
        var setting = liveZoomOverride ?? (item.Zoom is { } mode ? new ZoomSetting(mode, item.ZoomPercent) : zoomDefaults.GetValueOrDefault(ZoomType(item)) ?? new());
        foreach (var output in outputs.Values) output.SetZoom(setting.Mode, setting.Percent);
        if (frame is WebFrame web)
        {
            syncingWebZoom = true; WebZoomChoice.SelectedIndex = (int)setting.Mode; syncingWebZoom = false;
            web.Zoom.SetMode(setting.Mode, setting.Percent);
        }
    }
    private void UpdateOutputStatus()
    {
        if (OutputStatus == null) return;
        var screens = System.Windows.Forms.Screen.AllScreens;
        var active = outputs.Where(p => player != null && player.State is (PlaybackState.Playing or PlaybackState.Paused or PlaybackState.Loading) && (p.Value.IsVisible || currentFrame is INativeDocumentSession)).Select(p => Array.FindIndex(screens, s => s.DeviceName == p.Key) + 1).Where(i => i > 0).ToArray();
        OutputStatus.Text = $"{screens.Length} display(s) detected · " + (active.Length == 0 ? "audience output stopped" : "Presenting on Display " + string.Join(", ", active)) + (active.Any(i => !screens[i - 1].Primary) ? " · external display output active" : "");
    }
}
