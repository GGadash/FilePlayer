using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Runtime.InteropServices;

namespace MFSP.App;

public enum AudienceMode { ActualSize, Maximized, Borderless }

public sealed class AudienceWindow : Window
{
    private readonly Image image = new() { Stretch = Stretch.Uniform };
    private readonly ContentControl host = new();
    private readonly ScrollViewer scrolling = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled };
    private readonly Grid layout = new();
    private readonly Border overlay = new() { Visibility = Visibility.Collapsed, CornerRadius = new CornerRadius(10), Padding = new Thickness(7), BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Color.FromRgb(80,105,135)), Background = new SolidColorBrush(Color.FromArgb(245, 20, 28, 42)) };
    private readonly Popup controlsPopup = new() { AllowsTransparency = true, StaysOpen = true, Placement = PlacementMode.Relative };
    private Point? lastPointer;
    private DateTime lastPointerTime;
    public IntPtr PresenterHandle { get; set; }
    public IntPtr ControlsHandle => (PresentationSource.FromVisual(overlay) as HwndSource)?.Handle ?? IntPtr.Zero;
    public bool ControlsVisible => controlsPopup.IsOpen;
    public event Action? ToggleControlsRequested;
    private readonly StackPanel overlayButtons = new() { Orientation = Orientation.Horizontal };
    private Slider? seekSlider;
    private CheckBox? interactionToggle;
    private Button? menuButton;
    private bool contentInteraction;
    private string interactionShortcut = "Ctrl+Shift+Alt+I", menuShortcut = "Ctrl+Shift+Alt+M";
    public event Action<bool>? InteractionRequested;
    private readonly Border failureNotice = new() { Visibility = Visibility.Collapsed, CornerRadius = new CornerRadius(6), Padding = new Thickness(14), Background = new SolidColorBrush(Color.FromArgb(238, 28, 35, 52)), MaxWidth = 640, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly System.Windows.Threading.DispatcherTimer overlayTimer = new() { Interval = TimeSpan.FromMilliseconds(75) };
    private DateTime overlayHideAt = DateTime.MinValue;
    private DateTime lastTimelineRefresh = DateTime.MinValue;
    private OverlayOptions overlayOptions = new();
    private AudienceControlCapabilities capabilities = new(false, false, false, false, false, false, false, false, false);
    private string? controlLayoutSignature;
    private MFSP.Core.WebZoomMode zoomMode;
    private double zoomPercent = 100;
    private int displayIndex;
    private IntPtr thumbnail;
    private IntPtr thumbnailSource;
    public AudienceMode Mode { get; private set; }
    public event Action<AudienceMode>? ModeChanged;
    public event Action? ControlsRequested;
    public event Action<AudienceControlCommand>? ControlRequested;
    public event Action<double>? SeekRequested;
    public AudienceWindow()
    {
        Title = "FilePlayer — Audience"; Width = 960; Height = 600; Background = Brushes.Black;
        layout.Children.Add(host);
        overlay.Child = overlayButtons; controlsPopup.Child = overlay; controlsPopup.PlacementTarget = layout;
        failureNotice.Child = new TextBlock();
        layout.Children.Add(failureNotice);
        Content = layout; scrolling.Content = image; host.Content = scrolling;
        scrolling.PreviewMouseRightButtonUp += (_, e) => { e.Handled = true; ControlsRequested?.Invoke(); };
        PreviewMouseRightButtonUp += (_, e) => { if (!contentInteraction) { e.Handled = true; ControlsRequested?.Invoke(); } };
        overlay.MouseEnter += (_, _) => { if (overlayOptions.HideSeconds > 0) overlayHideAt = DateTime.UtcNow.AddSeconds(overlayOptions.HideSeconds); };
        overlay.MouseLeave += (_, _) => ScheduleOverlayHide();
        overlayTimer.Tick += (_, _) => { PollOverlayPointer(); if (overlayOptions.HideSeconds > 0 && DateTime.UtcNow >= overlayHideAt) HideControls(); };
        SizeChanged += (_, _) => { ApplyFit(); UpdateThumbnail(); PositionControls(); };
        LocationChanged += (_, _) => PositionControls();
        IsVisibleChanged += (_, _) => { if (!IsVisible) HideControls(); };
        Closed += (_, _) => ClearThumbnail();
        Loaded += (_, _) => overlayTimer.Start();
        Closed += (_, _) => { overlayTimer.Stop(); HideControls(); };
    }
    public void SetContentInteraction(bool enabled)
    {
        contentInteraction = enabled; scrolling.IsHitTestVisible = enabled;
        if (interactionToggle != null) interactionToggle.IsChecked = enabled;
    }
    public void SetControlShortcuts(string interaction, string menu)
    {
        interactionShortcut = interaction; menuShortcut = menu;
        if (interactionToggle != null) interactionToggle.ToolTip = $"Unlock content interaction (checked) / lock (unchecked) · {interaction}";
        if (menuButton != null) menuButton.ToolTip = $"Playback menu · {menu}";
    }
    public Point PlaybackMenuAnchor()
    {
        if (menuButton is { IsVisible: true }) return menuButton.PointToScreen(new Point(0, menuButton.ActualHeight));
        var left = overlayOptions.Corner is OverlayCorner.BottomLeft or OverlayCorner.TopLeft;
        var top = overlayOptions.Corner is OverlayCorner.TopLeft or OverlayCorner.TopRight;
        return PointToScreen(new Point(left ? 12 : ActualWidth - 12, top ? 12 : ActualHeight - 12));
    }
    public bool MenuAbove => overlayOptions.Corner is OverlayCorner.BottomLeft or OverlayCorner.BottomRight;

    public void SetFrame(object? source)
    {
        ClearThumbnail();
        if (source is INativeDocumentSession ppt)
        {
            // Keep the native slideshow running behind this DWM mirror so the common
            // MFSP audience controls can remain available for PowerPoint too.
            Topmost = false;
            Topmost = true;
            host.Content = scrolling; image.Source = null;
            thumbnailSource = ppt.WindowHandle;
            if (DwmRegisterThumbnail(new WindowInteropHelper(this).Handle, ppt.WindowHandle, out thumbnail) == 0) UpdateThumbnail();
            Activate();
            return;
        }
        Topmost = false;
        if (source is WebFrame web) { host.Content = web.Browser; web.ToggleControls = () => ToggleControlsRequested?.Invoke(); }
        else { host.Content = scrolling; image.Source = source as ImageSource; scrolling.ScrollToTop(); UpdateLayout(); ApplyFit(); if (IsVisible && Mode == AudienceMode.ActualSize) SizeToContentFrame(); }
    }
    public void ConfigureControls(OverlayOptions options, AudienceControlCapabilities next)
    {
        overlayOptions = options;
        var playbackStarted = !capabilities.PlayPause && next.PlayPause;
        capabilities = next;
        overlay.Opacity = options.Opacity;
        var signature = $"{options.Enabled}|{options.Corner}|{options.Size}|{options.Opacity}|{next.PreviousFile}|{next.PreviousPage}|{next.PlayPause}|{next.NextPage}|{next.NextFile}|{next.Seek}|{next.Volume}|{next.Muted}|{next.IsPlaying}|{next.Zoom}";
        if (signature == controlLayoutSignature)
        {
            UpdateTimeline();
            return;
        }
        controlLayoutSignature = signature;
        var size = options.Size switch { 1 => 52d, 2 => 62d, _ => 44d };
        overlay.Padding = new Thickness(Math.Max(3, size / 8));
        overlay.HorizontalAlignment = options.Corner is OverlayCorner.BottomLeft or OverlayCorner.TopLeft ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        overlay.VerticalAlignment = options.Corner is OverlayCorner.BottomLeft or OverlayCorner.BottomRight ? VerticalAlignment.Bottom : VerticalAlignment.Top;
        overlay.Margin = new Thickness(8);
        overlayButtons.Children.Clear();
        seekSlider = null; interactionToggle = null; menuButton = null;
        if (!options.Enabled) { HideControls(); return; }
        AddControl("‹F", "Previous file", AudienceControlCommand.PreviousFile, capabilities.PreviousFile, size);
        AddControl("‹", "Previous page or slide", AudienceControlCommand.PreviousPage, capabilities.PreviousPage, size);
        AddControl(capabilities.IsPlaying ? "Ⅱ" : "▶", capabilities.IsPlaying ? "Pause slideshow" : "Resume slideshow", AudienceControlCommand.PlayPause, capabilities.PlayPause, size);
        AddControl("›", "Next page or slide", AudienceControlCommand.NextPage, capabilities.NextPage, size);
        AddControl("F›", "Next file", AudienceControlCommand.NextFile, capabilities.NextFile, size);
        if (capabilities.Zoom)
        {
            AddControl("−", "Zoom out / smaller text", AudienceControlCommand.ZoomOut, true, size);
            AddControl("+", "Zoom in / larger text", AudienceControlCommand.ZoomIn, true, size);
        }
        if (capabilities.Seek)
        {
            AddControl("−10", "Rewind 10 seconds", AudienceControlCommand.SeekBack, true, size);
            AddTimeline(size);
            AddControl("+10", "Forward 10 seconds", AudienceControlCommand.SeekForward, true, size);
        }
        if (capabilities.Volume)
        {
            AddControl("V−", "Volume down", AudienceControlCommand.VolumeDown, true, size);
            AddControl("V+", "Volume up", AudienceControlCommand.VolumeUp, true, size);
            AddControl(capabilities.Muted ? "🔇" : "🔊", capabilities.Muted ? "Unmute" : "Mute", AudienceControlCommand.ToggleMute, true, size);
        }
        interactionToggle = new CheckBox { IsChecked = contentInteraction, Width = 28, Height = 28, Margin = new Thickness(5, 1, 3, 1), Padding = new Thickness(0), VerticalAlignment = VerticalAlignment.Top };
        System.Windows.Automation.AutomationProperties.SetName(interactionToggle, "Unlock content interaction");
        interactionToggle.Click += (_, _) => { InteractionRequested?.Invoke(interactionToggle.IsChecked == true); ScheduleOverlayHide(); };
        overlayButtons.Children.Add(interactionToggle);
        menuButton = new Button { Content = "☰", Width = Math.Max(28, size), Height = Math.Max(28, size), Margin = new Thickness(2,0,0,0), Padding = new Thickness(1), FontSize = 23 };
        System.Windows.Automation.AutomationProperties.SetName(menuButton, "Playback menu");
        menuButton.Click += (_, _) => { ScheduleOverlayHide(); ControlsRequested?.Invoke(); };
        overlayButtons.Children.Add(menuButton);
        SetControlShortcuts(interactionShortcut, menuShortcut);
        PositionControls();
        if (playbackStarted) RevealControls();
        if (overlay.Visibility == Visibility.Visible) ScheduleOverlayHide();
    }
    private void AddTimeline(double size)
    {
        var duration = capabilities.DurationSeconds.GetValueOrDefault();
        if (!double.IsFinite(duration) || duration <= 0) return;
        seekSlider = new Slider
        {
            Minimum = 0,
            Maximum = duration,
            Value = Math.Clamp(capabilities.PositionSeconds, 0, duration),
            Width = Math.Max(72, size * 3),
            Margin = new Thickness(4, 0, 4, 0),
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "Seek"
        };
        System.Windows.Automation.AutomationProperties.SetName(seekSlider, "Media timeline");
        seekSlider.PreviewMouseLeftButtonUp += (_, _) => RequestTimelineSeek();
        seekSlider.PreviewKeyUp += (_, e) =>
        {
            if (e.Key is Key.Left or Key.Right or Key.Home or Key.End or Key.PageUp or Key.PageDown) RequestTimelineSeek();
        };
        overlayButtons.Children.Add(seekSlider);
    }
    private void UpdateTimeline()
    {
        if (seekSlider == null || seekSlider.IsMouseCaptureWithin || seekSlider.IsKeyboardFocusWithin) return;
        if (DateTime.UtcNow - lastTimelineRefresh < TimeSpan.FromMilliseconds(250)) return;
        var duration = capabilities.DurationSeconds.GetValueOrDefault();
        if (!double.IsFinite(duration) || duration <= 0) return;
        seekSlider.Maximum = duration;
        seekSlider.Value = Math.Clamp(capabilities.PositionSeconds, 0, duration);
        lastTimelineRefresh = DateTime.UtcNow;
    }
    private void RequestTimelineSeek()
    {
        if (seekSlider != null) SeekRequested?.Invoke(seekSlider.Value);
        ScheduleOverlayHide();
    }
    private void AddControl(string text, string name, AudienceControlCommand command, bool enabled, double size)
    {
        if (!enabled) return;
        var button = new Button { Content = text, ToolTip = command switch { AudienceControlCommand.PreviousFile or AudienceControlCommand.NextFile => "File", AudienceControlCommand.ZoomIn or AudienceControlCommand.ZoomOut => "Zoom", AudienceControlCommand.SeekBack => "Rewind", AudienceControlCommand.SeekForward => "Forward", _ => null }, Width = size, Height = size, MinWidth = 0, MinHeight = 0, Margin = new Thickness(1), Padding = new Thickness(1), FontSize = Math.Max(10, size * .42), Tag = command };
        System.Windows.Automation.AutomationProperties.SetName(button, name);
        button.Click += (_, _) => { ControlRequested?.Invoke(command); ScheduleOverlayHide(); };
        overlayButtons.Children.Add(button);
    }
    internal static bool ShouldRevealControls(Point point, Size size, OverlayCorner corner, double speed)
    {
        if (point.X < 0 || point.Y < 0 || point.X > size.Width || point.Y > size.Height) return false;
        bool bottom = point.Y >= size.Height - 70;
        bool standard = bottom && (point.X <= 90 || point.X >= size.Width - 90 || Math.Abs(point.X - size.Width / 2) <= 90);
        bool chosen = (corner is OverlayCorner.BottomLeft or OverlayCorner.TopLeft ? point.X <= 70 : point.X >= size.Width - 70)
            && (corner is OverlayCorner.BottomLeft or OverlayCorner.BottomRight ? bottom : point.Y <= 70);
        return standard || chosen || speed >= 1000;
    }
    private void PollOverlayPointer()
    {
        if (!IsVisible || !overlayOptions.Enabled || failureNotice.Visibility == Visibility.Visible) return;
        if (!GetCursorPos(out var cursor)) return;
        var point = PointFromScreen(new Point(cursor.X,cursor.Y));
        var now = DateTime.UtcNow;
        var elapsed = (now-lastPointerTime).TotalSeconds;
        var speed = lastPointer is { } previous && elapsed > .02 && elapsed < .5 ? (point-previous).Length/elapsed : 0;
        var moved = lastPointer is { } last && (point-last).Length >= 2;
        lastPointer = point; lastPointerTime = now;
        var foreground = GetForegroundWindow();
        if (foreground != new WindowInteropHelper(this).Handle && foreground != PresenterHandle && foreground != thumbnailSource && foreground != ControlsHandle && !overlay.IsMouseOver) { HideControls(); return; }
        if (moved && ControlsVisible) ScheduleOverlayHide();
        if (moved && ShouldRevealControls(point, new Size(ActualWidth,ActualHeight), overlayOptions.Corner,speed)) RevealControls();
    }
    public void RevealControls()
    {
        if (!IsVisible || !overlayOptions.Enabled || overlayButtons.Children.Count == 0) return;
        overlay.Visibility = Visibility.Visible; PositionControls(); controlsPopup.IsOpen = true; ScheduleOverlayHide();
    }
    private void PositionControls()
    {
        overlay.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
        controlsPopup.HorizontalOffset = overlayOptions.Corner is OverlayCorner.BottomLeft or OverlayCorner.TopLeft ? 0 : Math.Max(0,ActualWidth-overlay.DesiredSize.Width-16);
        controlsPopup.VerticalOffset = overlayOptions.Corner is OverlayCorner.TopLeft or OverlayCorner.TopRight ? 0 : Math.Max(0,ActualHeight-overlay.DesiredSize.Height-38);
    }
    public void DismissControls() => HideControls();
    private void HideControls() { controlsPopup.IsOpen = false; overlay.Visibility = Visibility.Collapsed; }
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    private void ScheduleOverlayHide()
    {
        if (overlayOptions.HideSeconds > 0) overlayHideAt = DateTime.UtcNow.AddSeconds(overlayOptions.HideSeconds);
        else overlayHideAt = DateTime.MaxValue;
    }
    public void ShowFailureNotice(string message)
    {
        failureNotice.Child = new TextBlock { Text = message, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, FontSize = 18, TextAlignment = TextAlignment.Center };
        failureNotice.Visibility = Visibility.Visible;
        HideControls();
    }
    public void HideFailureNotice() => failureNotice.Visibility = Visibility.Collapsed;
    public void SetFitWidth(bool value) => SetZoom(value ? MFSP.Core.WebZoomMode.FitWidth : MFSP.Core.WebZoomMode.FitWindow, 100);
    public double CurrentZoomPercent => image.Source is { Width: > 0 } source && double.IsFinite(image.Width) ? image.Width / source.Width * 100 : zoomPercent;
    public void SetZoom(MFSP.Core.WebZoomMode mode, double percent) { zoomMode = mode; zoomPercent = percent; ApplyFit(); }
    private void ApplyFit()
    {
        if (image.Source == null) return;
        var width = image.Source.Width; var height = image.Source.Height;
        if (width <= 0 || height <= 0 || !double.IsFinite(width) || !double.IsFinite(height)) return;
        var availableWidth = Math.Max(1, (scrolling.ActualWidth > 0 ? scrolling.ActualWidth : ActualWidth) - 18);
        var availableHeight = Math.Max(1, (scrolling.ActualHeight > 0 ? scrolling.ActualHeight : ActualHeight) - 18);
        var scale = zoomMode switch
        {
            MFSP.Core.WebZoomMode.FitWidth => availableWidth / width,
            MFSP.Core.WebZoomMode.FitHeight => availableHeight / height,
            MFSP.Core.WebZoomMode.ActualSize => 1,
            MFSP.Core.WebZoomMode.Custom => zoomPercent / 100,
            _ => Math.Min(availableWidth / width, availableHeight / height)
        };
        scrolling.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        scrolling.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
        image.Stretch = Stretch.Fill; image.Width = width * scale; image.Height = height * scale;
    }
    public void ShowOnDisplay(int index, AudienceMode mode)
    {
        displayIndex = index;
        Show();
        SetMode(mode);
        Activate(); Focus();
    }
    public void SetMode(AudienceMode mode)
    {
        Mode = mode;
        WindowState = WindowState.Normal;
        WindowStyle = mode == AudienceMode.Borderless ? WindowStyle.None : WindowStyle.SingleBorderWindow;
        ResizeMode = mode == AudienceMode.Borderless ? ResizeMode.NoResize : ResizeMode.CanResize;
        var screens = System.Windows.Forms.Screen.AllScreens;
        var screen = screens[Math.Clamp(displayIndex, 0, screens.Length - 1)];
        var bounds = mode == AudienceMode.Borderless ? screen.Bounds : screen.WorkingArea;
        SetWindowPos(new WindowInteropHelper(this).Handle, IntPtr.Zero, bounds.X, bounds.Y, bounds.Width, bounds.Height, 0x34);
        if (mode == AudienceMode.Maximized) WindowState = WindowState.Maximized;
        if (mode == AudienceMode.ActualSize) SizeToContentFrame();
        UpdateLayout(); ApplyFit(); RevealControls(); ModeChanged?.Invoke(mode);
    }
    private void SizeToContentFrame()
    {
        var screens = System.Windows.Forms.Screen.AllScreens;
        var bounds = screens[Math.Clamp(displayIndex, 0, screens.Length - 1)].WorkingArea;
        var sourceWidth = image.Source?.Width > 0 ? image.Source.Width : 16d;
        var sourceHeight = image.Source?.Height > 0 ? image.Source.Height : 9d;
        var targetWidth = Math.Max(320, bounds.Width * .25);
        var targetHeight = Math.Max(240, bounds.Height * .25);
        var scale = Math.Min(targetWidth / sourceWidth, targetHeight / sourceHeight);
        var width = (int)Math.Round(Math.Min(Math.Max(320, sourceWidth * scale + 32), bounds.Width));
        var height = (int)Math.Round(Math.Min(Math.Max(240, sourceHeight * scale + 64), bounds.Height));
        SetWindowPos(new WindowInteropHelper(this).Handle, IntPtr.Zero, bounds.X + (bounds.Width - width) / 2, bounds.Y + (bounds.Height - height) / 2, width, height, 0x34);
    }
    public void ToggleFullScreen() => SetMode(Mode == AudienceMode.Borderless ? AudienceMode.ActualSize : AudienceMode.Borderless);
    public void LeaveFullScreen() => SetMode(AudienceMode.ActualSize);
    public System.Drawing.Rectangle WindowBounds
    {
        get
        {
            var handle = new WindowInteropHelper(this).Handle;
            if (handle == IntPtr.Zero || !GetWindowRect(handle, out var bounds)) return new System.Drawing.Rectangle(double.IsNaN(Left) ? 0 : (int)Left, double.IsNaN(Top) ? 0 : (int)Top, Math.Max(1, (int)ActualWidth), Math.Max(1, (int)ActualHeight));
            return new System.Drawing.Rectangle(bounds.Left, bounds.Top, Math.Max(1, bounds.Right - bounds.Left), Math.Max(1, bounds.Bottom - bounds.Top));
        }
    }
    private void ClearThumbnail() { if (thumbnail != IntPtr.Zero) { DwmUnregisterThumbnail(thumbnail); thumbnail = IntPtr.Zero; } }
    [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct NativePoint { public int X, Y; }
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out NativePoint point);
    [StructLayout(LayoutKind.Sequential)] private struct ThumbnailProperties { public uint Flags; public NativeRect Destination, Source; public byte Opacity; [MarshalAs(UnmanagedType.Bool)] public bool Visible; [MarshalAs(UnmanagedType.Bool)] public bool ClientOnly; }
    private void UpdateThumbnail()
    {
        if (thumbnail == IntPtr.Zero) return;
        GetClientRect(new WindowInteropHelper(this).Handle, out var bounds);
        if (GetClientRect(thumbnailSource, out var source) && source.Right > 0 && source.Bottom > 0)
        {
            var scale = Math.Min((double)bounds.Right / source.Right, (double)bounds.Bottom / source.Bottom);
            var width = (int)(source.Right * scale); var height = (int)(source.Bottom * scale);
            bounds.Left = (bounds.Right - width) / 2; bounds.Top = (bounds.Bottom - height) / 2;
            bounds.Right = bounds.Left + width; bounds.Bottom = bounds.Top + height;
        }
        var properties = new ThumbnailProperties { Flags = 1 | 4 | 8 | 16, Destination = bounds, Opacity = 255, Visible = true, ClientOnly = true };
        DwmUpdateThumbnailProperties(thumbnail, ref properties);
    }
    [DllImport("dwmapi.dll")] private static extern int DwmRegisterThumbnail(IntPtr target, IntPtr source, out IntPtr thumbnail);
    [DllImport("dwmapi.dll")] private static extern int DwmUnregisterThumbnail(IntPtr thumbnail);
    [DllImport("dwmapi.dll")] private static extern int DwmUpdateThumbnailProperties(IntPtr thumbnail, ref ThumbnailProperties properties);
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr window, out NativeRect bounds);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out NativeRect bounds);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags);
}


