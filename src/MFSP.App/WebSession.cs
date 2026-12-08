using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using MFSP.Core;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace MFSP.App;

public sealed record WebFrame(WebView2 Browser, ImageSource Preview)
{
    public string? Failure { get; set; }
    public Action? ToggleControls { get; set; }
    public WebZoomController Zoom { get; } = new(Browser);
}

public sealed class WebSession : IVisualSession
{
    private static Task<CoreWebView2Environment>? sharedEnvironment;
    private readonly WebView2 browser = new();
    public object Frame { get; private set; } = null!;
    public static async Task<WebSession> OpenAsync(string path, Action<WebFrame> attach, Func<bool> interact, Action<int, bool> keyAction, CancellationToken cancellation, Func<int, bool>? acceptsKey = null)
    {
        var displayPath = path;
        if (TextFiles.Supports(path) || MarkdownFiles.Supports(path))
        {
            var text = await TextFiles.ReadAsync(path, cancellation);
            var folder = Path.Combine(AppContext.BaseDirectory, "data", "text-cache");
            Directory.CreateDirectory(folder);
            var key = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(path))));
            displayPath = Path.Combine(folder, key + ".html");
            await File.WriteAllTextAsync(displayPath, MarkdownFiles.Supports(path) ? MarkdownFiles.Html(path, text) : TextFiles.Html(Path.GetFileName(path), text), cancellation);
        }
        var uri = Resolve(displayPath);
        var session = new WebSession();
        try
        {
            session.Frame = new WebFrame(session.browser, Card(path));
            attach((WebFrame)session.Frame);
            var profile = Path.Combine(AppContext.BaseDirectory, "data", "browser");
            if (sharedEnvironment == null || sharedEnvironment.IsFaulted || sharedEnvironment.IsCanceled) sharedEnvironment = CoreWebView2Environment.CreateAsync(null, profile);
            var environment = await sharedEnvironment.WaitAsync(TimeSpan.FromSeconds(20), cancellation);
            cancellation.ThrowIfCancellationRequested();
            await session.browser.EnsureCoreWebView2Async(environment).WaitAsync(TimeSpan.FromSeconds(20), cancellation);
            var web = session.browser.CoreWebView2;
            web.ProcessFailed += (_, args) => ((WebFrame)session.Frame).Failure = "Web renderer failure: " + args.ProcessFailedKind;
            web.Settings.AreDevToolsEnabled = false;
            web.Settings.AreDefaultContextMenusEnabled = true;
            web.ContextMenuRequested += (_, args) =>
            {
                var item = environment.CreateContextMenuItem("Show / hide playback controls", null, CoreWebView2ContextMenuItemKind.Command);
                item.CustomItemSelected += (_, _) => browserDispatcher();
                void browserDispatcher() => session.browser.Dispatcher.BeginInvoke(() => ((WebFrame)session.Frame).ToggleControls?.Invoke());
                args.MenuItems.Insert(0, item);
            };
            web.Settings.IsStatusBarEnabled = false;
            web.DownloadStarting += (_, args) => args.Cancel = true;
            web.NewWindowRequested += (_, args) => args.Handled = true;
            web.PermissionRequested += (_, args) => args.State = CoreWebView2PermissionState.Deny;
            web.NavigationStarting += (_, args) =>
            {
                if (!Uri.TryCreate(args.Uri, UriKind.Absolute, out var target) ||
                    !(target.Scheme is "https" or "http" || (uri.IsFile && target.IsFile && Path.GetFullPath(target.LocalPath).StartsWith(Path.GetDirectoryName(uri.LocalPath)! + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))))
                    args.Cancel = true;
            };
            session.browser.PreviewKeyDown += (_, args) =>
            {
                var pressedKey = args.Key == Key.System ? args.SystemKey : args.Key;
                var alternative = false; // Combination shortcuts are routed through the editable focused-window map.
                var control = Keyboard.Modifiers == ModifierKeys.Control && pressedKey is Key.Left or Key.Right;
                if (args.Handled || (interact() && !alternative) || (Keyboard.Modifiers != ModifierKeys.None && !control && !alternative)) return;
                if (alternative || (acceptsKey?.Invoke(KeyInterop.VirtualKeyFromKey(pressedKey)) ?? (pressedKey is Key.Left or Key.Right or Key.PageUp or Key.PageDown or Key.Space or Key.A or Key.M or Key.F11 or Key.Escape)))
                {
                    args.Handled = true;
                    var key = KeyInterop.VirtualKeyFromKey(alternative ? (pressedKey == Key.PageDown ? Key.Right : Key.Left) : pressedKey) | (control || alternative ? 0x10000 : 0); var repeated = args.IsRepeat;
                    session.browser.Dispatcher.BeginInvoke(() => keyAction(key, repeated));
                }
            };
            var ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            web.NavigationCompleted += (_, args) =>
            {
                if (args.IsSuccess && (args.HttpStatusCode == 0 || args.HttpStatusCode < 400)) ready.TrySetResult(true);
                else ready.TrySetException(new IOException($"Web page failed: {args.WebErrorStatus} (HTTP {args.HttpStatusCode})."));
            };
            web.NavigationCompleted += (_, _) => ((WebFrame)session.Frame).Zoom.Schedule();
            web.Navigate(uri.AbsoluteUri);
            await ready.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellation);
            cancellation.ThrowIfCancellationRequested();
            await ((WebFrame)session.Frame).Zoom.ApplyAsync();
            return session;
        }
        catch { session.Dispose(); throw; }
    }

    public static Uri Resolve(string path)
    {
        if (MediaFiles.IsUrl(path)) return new Uri(path);
        if (Path.GetExtension(path).Equals(".url", StringComparison.OrdinalIgnoreCase))
        {
            var url = File.ReadLines(path).Select(line => line.Trim()).FirstOrDefault(line => line.StartsWith("URL=", StringComparison.OrdinalIgnoreCase))?[4..];
            if (url == null || !MediaFiles.IsUrl(url)) throw new InvalidDataException("URL shortcut must contain an HTTP or HTTPS URL.");
            return new Uri(url);
        }
        if (!File.Exists(path)) throw new FileNotFoundException("HTML file not found.", path);
        return new Uri(Path.GetFullPath(path));
    }
    private static ImageSource Card(string title)
    {
        var drawing = new DrawingGroup();
        using (var context = drawing.Open())
        {
            context.DrawRectangle(new SolidColorBrush(Color.FromRgb(17, 35, 58)), null, new Rect(0, 0, 1280, 720));
            var text = new FormattedText("WEB PRESENTATION\n\n" + title + "\n\nLive page is on the audience screen.", CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 32, Brushes.White, 1) { MaxTextWidth = 1100, MaxTextHeight = 600 };
            context.DrawText(text, new Point(90, 100));
        }
        return new DrawingImage(drawing);
    }
    public void Dispose()
    {
        if (browser.Parent is ContentControl host && ReferenceEquals(host.Content, browser)) host.Content = null;
        if (Frame is WebFrame frame) frame.Zoom.Dispose();
        browser.Dispose();
    }
}
