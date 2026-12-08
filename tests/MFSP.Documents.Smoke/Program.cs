using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MFSP.App;

internal static class Program
{
    private static int result;
    [STAThread]
    private static int Main(string[] args)
    {
        var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var markup = System.Xml.Linq.XDocument.Load(Path.Combine("src", "MFSP.App", "App.xaml"));
        System.Xml.Linq.XNamespace presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        var resources = new System.Xml.Linq.XElement(presentation + "ResourceDictionary",
            new System.Xml.Linq.XAttribute(System.Xml.Linq.XNamespace.Xmlns + "x", "http://schemas.microsoft.com/winfx/2006/xaml"),
            markup.Root!.Element(presentation + "Application.Resources")!.Elements());
        application.Resources = (ResourceDictionary)System.Windows.Markup.XamlReader.Parse(resources.ToString());
        var dispatcher = Dispatcher.CurrentDispatcher;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
        dispatcher.InvokeAsync(async () =>
        {
            try { await Run(args[0], args[1], args.Contains("--ui-only")); }
            catch (Exception ex) { Console.WriteLine("FAIL: " + ex); result = 1; }
            finally
            {
                application.Shutdown(result);
                dispatcher.BeginInvokeShutdown(DispatcherPriority.Background);
            }
        });
        Dispatcher.Run(); return result;
    }
    private static async Task Run(string folder, string output, bool uiOnly = false)
    {
        Directory.CreateDirectory(output);
        if(Environment.GetCommandLineArgs().Contains("--bar-keys"))
        {
            var flags=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
            var owner=new MainWindow();
            var player=(MFSP.Core.PlaybackController)typeof(MainWindow).GetField("player",flags)!.GetValue(owner)!;
            GetCursorPos(out var original);
            try
            {
                typeof(MainWindow).GetMethod("InitializeFocusedKeys",flags)!.Invoke(owner,null);
                ((CheckBox)owner.FindName("OverlayEnabled")).IsChecked=true;
                ((ComboBox)owner.FindName("OverlayHideChoice")).SelectedIndex=1;
                typeof(MainWindow).GetMethod("ShowAudienceClick",flags)!.Invoke(owner,new object[]{owner,new RoutedEventArgs()});
                await player.PlayAsync(new[]{new MFSP.Core.PlaylistItem{Path=Path.GetFullPath(Path.Combine(folder,"html.html")),Seconds=5}});player.SetAutomatic(false);
                var audience=(AudienceWindow)typeof(MainWindow).GetField("audience",flags)!.GetValue(owner)!;
                var handle=new System.Windows.Interop.WindowInteropHelper(audience).Handle;
                audience.Activate();ForceForeground(handle);
                if(!audience.ControlsVisible) throw new Exception("Bar not visible at playback start.");
                var center=audience.PointToScreen(new Point(200,150));SetCursorPos((int)center.X,(int)center.Y);
                await Task.Delay(3700);if(audience.ControlsVisible)throw new Exception("Bar did not hide after inactivity.");
                await SendFocusedKey(handle,0x5D,true,true,true);await Task.Delay(300);
                if(!audience.ControlsVisible)throw new Exception("Menu-key bar shortcut failed.");
                await SendFocusedKey(handle,0x5D,true,true,true);await Task.Delay(300);
                if(audience.ControlsVisible)throw new Exception("Menu-key bar hide failed.");
                if(((CheckBox)owner.FindName("OverlayEnabled")).IsChecked!=true)throw new Exception("Temporary hiding disabled future pointer reveal.");
                await SendFocusedKey(handle,0x5D,true,true,false);await Task.Delay(300);
                var menu=(System.Windows.Forms.ContextMenuStrip?)typeof(MainWindow).GetField("playbackMenu",flags)!.GetValue(owner);
                if(menu?.Visible!=true)throw new Exception("Menu-key playback menu failed.");menu.Close();
                Console.WriteLine("PASS BAR KEYS: startup reveal, 3-second inactivity, Ctrl+Alt+Shift+Menu toggle and Ctrl+Alt+Menu context menu.");
            }
            finally{player.Stop();owner.Close();SetCursorPos(original.X,original.Y);}
            return;
        }
        if (Environment.GetCommandLineArgs().Contains("--office-keys"))
        {
            await OfficeIntegration.RunKeys(folder);
            return;
        }
        if (Environment.GetCommandLineArgs().Contains("--office-only"))
        {
            await OfficeIntegration.Run(folder);
            return;
        }
        if (Environment.GetCommandLineArgs().Contains("--text-only"))
        {
            await TextIntegration.Run(folder, output);
            return;
        }
        if (Environment.GetCommandLineArgs().Contains("--corner-only"))
        {
            GetCursorPos(out var original);
            var cornerWindow = new AudienceWindow();
            try
            {
                foreach (var mode in new[] { AudienceMode.ActualSize, AudienceMode.Borderless })
                {
                    cornerWindow.ShowOnDisplay(0, mode);
                    using var web = await WebSession.OpenAsync(Path.Combine(folder, "html.html"), frame => cornerWindow.SetFrame(frame), () => true, (_, _) => { }, CancellationToken.None);
                    cornerWindow.ConfigureControls(new OverlayOptions(HideSeconds:3), new AudienceControlCapabilities(true,false,true,false,true,false,false,false,true));
                    cornerWindow.Activate(); ForceForeground(new System.Windows.Interop.WindowInteropHelper(cornerWindow).Handle);
                    foreach(var x in new[] {20d,cornerWindow.ActualWidth/2})
                    {
                        var corner=cornerWindow.PointToScreen(new Point(x,cornerWindow.ActualHeight-20));
                        SetCursorPos((int)corner.X,(int)corner.Y); await Task.Delay(450);
                        if(!cornerWindow.ControlsVisible) throw new Exception("Web overlay failed to reveal: "+mode);
                        var popup=(System.Windows.Controls.Primitives.Popup)typeof(AudienceWindow).GetField("controlsPopup",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!.GetValue(cornerWindow)!;
                        if(System.Windows.PresentationSource.FromVisual(popup.Child) is not System.Windows.Interop.HwndSource source || source.Handle==new System.Windows.Interop.WindowInteropHelper(cornerWindow).Handle) throw new Exception("Controls lack separate overlay HWND.");
                        var center=cornerWindow.PointToScreen(new Point(200,200));SetCursorPos((int)center.X,(int)center.Y);await Task.Delay(3700);
                        if(cornerWindow.ControlsVisible) throw new Exception("Overlay did not auto-hide.");
                    }
                    Console.WriteLine("PASS WEB OVERLAY: "+mode+" bottom-left/center reveal, separate popup HWND and auto-hide.");
                    cornerWindow.SetFrame(null);
                }
            }
            finally { cornerWindow.Close(); SetCursorPos(original.X, original.Y); }
            return;
        }

        if (!uiOnly && !Environment.GetCommandLineArgs().Contains("--web-keys-only"))
        {
        using (var pdf = await PdfSession.OpenAsync(Path.Combine(folder, "PDF.pdf"), CancellationToken.None))
        {
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create((BitmapSource)pdf.Frame));
            using (var stream = File.Create(Path.Combine(output, "pdf-page-1.png"))) encoder.Save(stream);
            for (var i = 1; i < pdf.PageCount; i++) if (!await pdf.MoveAsync(1, CancellationToken.None)) throw new Exception("PDF navigation failed");
            if (await pdf.MoveAsync(1, CancellationToken.None)) throw new Exception("PDF accepted out-of-range page");
            Console.WriteLine($"PASS PDF: {pdf.PageCount} pages rendered, navigation and final boundary verified.");
        }
        var host = new ContentControl();
        var window = new Window { Title = "MFSP document test — closes automatically", Content = host, Width = 960, Height = 640 };
        try
        {
            window.Show();
            foreach (var name in new[] { "html.html", "Link-URL.url" })
            {
                using var web = await WebSession.OpenAsync(Path.Combine(folder, name), frame => host.Content = frame.Browser, () => false, (_, _) => { }, CancellationToken.None);
                var frame = (WebFrame)web.Frame;
                var title = await frame.Browser.CoreWebView2.ExecuteScriptAsync("document.title");
                await Task.Delay(300); // Allow the initial fit-to-window layout to paint for the capture.
                using (var outputImage = File.Create(Path.Combine(output, name + ".png")))
                    await frame.Browser.CoreWebView2.CapturePreviewAsync(Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat.Png, outputImage);
                Console.WriteLine($"PASS WEB {name}: navigation completed; title={title}");
            }
            var fixture = Path.GetFullPath(Path.Combine(output, "zoom-fixture.html"));
            File.WriteAllText(fixture, "<html><body style='margin:0'><div style='width:1600px;height:1800px;background:linear-gradient(teal,navy)'>Zoom fixture</div></body></html>");
            using (var zoomSession = await WebSession.OpenAsync(fixture, frame => host.Content = frame.Browser, () => true, (_, _) => { }, CancellationToken.None))
            {
                var frame = (WebFrame)zoomSession.Frame;
                foreach (var mode in Enum.GetValues<MFSP.Core.WebZoomMode>().Where(m => m != MFSP.Core.WebZoomMode.Custom))
                {
                    frame.Zoom.SetMode(mode); await Task.Delay(350); await frame.Zoom.ApplyAsync();
                    var expected = MFSP.Core.WebZoom.Factor(mode, frame.Browser.ActualWidth, frame.Browser.ActualHeight, 1600, 1800);
                    if (Math.Abs(frame.Browser.ZoomFactor - expected) > .025) throw new Exception($"Zoom factor mismatch {mode}: {frame.Browser.ZoomFactor} vs {expected}");
                }
                frame.Zoom.SetMode(MFSP.Core.WebZoomMode.FitWidth); window.Width = 720; await Task.Delay(700);
                if (Math.Abs(frame.Browser.ZoomFactor - frame.Browser.ActualWidth / 1600) > .025) throw new Exception("Web fit did not follow window resize.");
                window.Width = 960;
                Console.WriteLine("PASS WEB ZOOM: actual browser factors for four modes and resize, without compounded scaling.");
            }
            // Keyboard assertions below exercise the production MainWindow listener.
            using var cache = new WebCache();
            var cachedPage = Path.Combine(folder, "html.html");
            var first = await cache.AcquireAsync(cachedPage, frame => host.Content = frame.Browser, () => false, (_, _) => { }, CancellationToken.None);
            var originalBrowser = ((WebFrame)first.Frame).Browser;
            await originalBrowser.CoreWebView2.ExecuteScriptAsync("window.mfspCacheSentinel=12345");
            first.Dispose();
            var watch = Stopwatch.StartNew();
            using (var again = await cache.AcquireAsync(cachedPage, frame => host.Content = frame.Browser, () => false, (_, _) => { }, CancellationToken.None))
            {
                if (!ReferenceEquals(((WebFrame)again.Frame).Browser, originalBrowser) || await originalBrowser.CoreWebView2.ExecuteScriptAsync("window.mfspCacheSentinel") != "12345") throw new Exception("Cached page was recreated/reloaded.");
                Console.WriteLine($"PASS WEB CACHE: same browser and DOM retained; revisit {watch.ElapsedMilliseconds} ms.");
            }
            for (var i = 0; i < 11; i++)
            {
                var smallPage = Path.GetFullPath(Path.Combine(output, $"cache-test-{i}.html"));
                File.WriteAllText(smallPage, $"<html><body>Cache test {i}</body></html>");
                using var lease = await cache.AcquireAsync(smallPage, frame => host.Content = frame.Browser, () => false, (_, _) => { }, CancellationToken.None);
                if (cache.Count > 10) throw new Exception("Browser cache exceeded its limit.");
            }
            Console.WriteLine("PASS WEB CACHE: ten-page limit and eviction.");
        }
        finally { host.Content = null; window.Close(); }
        ProbePowerPoint(Path.Combine(folder, "PPTX.pptx"));
        foreach (var name in new[] { "JPG.jpg", "PNG.png" })
        {
            using var stream = File.OpenRead(Path.Combine(folder, name));
            var image = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            if (image.PixelWidth <= 0 || image.PixelHeight <= 0) throw new Exception("Invalid image dimensions.");
            Console.WriteLine($"PASS IMAGE {name}: {image.PixelWidth} x {image.PixelHeight} decoded.");
        }
        }
        var dataFolder = Path.Combine(AppContext.BaseDirectory, "data");
        Directory.CreateDirectory(dataFolder);
        var prefsPath = Path.Combine(dataFolder, "presentation-settings.json");
        var previousPrefs = File.Exists(prefsPath) ? File.ReadAllBytes(prefsPath) : null;
        var agreementPath = Path.Combine(dataFolder, "first-run-agreement.json");
        var previousAgreement = File.Exists(agreementPath) ? File.ReadAllBytes(agreementPath) : null;
        File.WriteAllText(agreementPath, "{\"Version\":\"2026-12-07\",\"AcceptedAt\":\"2026-12-07T00:00:00+00:00\"}");
        var preview = new MainWindow { ShowActivated = !uiOnly };
        if (!uiOnly)
        {
        var audienceModes = new AudienceWindow();
        try
        {
            audienceModes.ShowOnDisplay(0, AudienceMode.Borderless);
            if (audienceModes.WindowStyle != WindowStyle.None || audienceModes.ResizeMode != ResizeMode.NoResize) throw new Exception("Fullscreen has window borders.");
            audienceModes.SetMode(AudienceMode.Maximized);
            if (audienceModes.WindowState != WindowState.Maximized || audienceModes.WindowStyle != WindowStyle.SingleBorderWindow) throw new Exception("Maximized window mode failed.");
            audienceModes.SetMode(AudienceMode.ActualSize);
            if (audienceModes.WindowState != WindowState.Normal) throw new Exception("100% window mode failed.");
            Console.WriteLine("PASS WINDOW MODES: borderless, maximized and normal window transitions.");
        }
        finally { audienceModes.Close(); }
        }
        try
        {
            preview.Width = 1240; preview.Height = 700;
            preview.Show();
            if (preview.Icon == null) throw new Exception("Window icon is missing.");
            if (((CheckBox)preview.FindName("WebInteraction")).IsChecked != false) throw new Exception("Web interaction default must be off.");
            var shortcutRows = (System.Collections.ObjectModel.ObservableCollection<ShortcutRow>)typeof(MainWindow).GetField("shortcutRows", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(preview)!;
            var saveShortcuts = typeof(MainWindow).GetMethod("SaveShortcutsClick", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            var keyResolver = typeof(MainWindow).GetMethod("CanonicalKey", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            shortcutRows[0].KeyName = "Q";
            saveShortcuts.Invoke(preview, new object[] { preview, new RoutedEventArgs() });
            if ((System.Windows.Input.Key)keyResolver.Invoke(preview, new object[] { System.Windows.Input.Key.Q })! != System.Windows.Input.Key.P) throw new Exception("Customized Play key not applied.");
            shortcutRows[1].KeyName = "Q";
            saveShortcuts.Invoke(preview, new object[] { preview, new RoutedEventArgs() });
            if ((System.Windows.Input.Key)keyResolver.Invoke(preview, new object[] { System.Windows.Input.Key.Q })! != System.Windows.Input.Key.P) throw new Exception("Duplicate shortcut replaced working bindings.");
            typeof(MainWindow).GetMethod("ResetShortcutsClick", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(preview, new object[] { preview, new RoutedEventArgs() });
            Console.WriteLine("PASS SHORTCUTS: custom Play key, duplicate rejection, defaults restored.");
            var commandResolver = typeof(MainWindow).GetMethod("ResolveCommand", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            var nextBinding = shortcutRows.First(r => r.Action == "Next file");
            nextBinding.KeyName = "ctrl+shift+n";
            saveShortcuts.Invoke(preview, new object[] { preview, new RoutedEventArgs() });
            if ((MFSP.Core.FixedCommand?)commandResolver.Invoke(preview, new object[] { 0x4e, true, true, false }) != MFSP.Core.FixedCommand.NextFile || commandResolver.Invoke(preview, new object[] { 0x46, true, true, false }) != null) throw new Exception("Edited combination not applied or old binding retained.");
            shortcutRows.First(r => r.Action == "Previous file").KeyName = "Ctrl+Shift+N";
            saveShortcuts.Invoke(preview, new object[] { preview, new RoutedEventArgs() });
            if ((MFSP.Core.FixedCommand?)commandResolver.Invoke(preview, new object[] { 0x4e, true, true, false }) != MFSP.Core.FixedCommand.NextFile) throw new Exception("Duplicate command modified working shortcuts.");
            typeof(MainWindow).GetMethod("ResetShortcutsClick", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(preview, new object[] { preview, new RoutedEventArgs() });
            Console.WriteLine("PASS EDITABLE COMBINATIONS: case-insensitive remap, old key removed, duplicate rejected, defaults restored.");

            if (File.Exists(Path.Combine(AppContext.BaseDirectory, "Demo", "Demo.mfsp.json")))
            {
                var grid = (DataGrid)preview.FindName("PlaylistGrid");
                for (var attempt = 0; attempt < 100 && grid.Items.Count == 0; attempt++) await Task.Delay(50);
                var bundled = System.Text.Json.JsonSerializer.Deserialize<MFSP.Core.Playlist>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Demo", "Demo.mfsp.json")))!;
                if (grid.Items.Count != bundled.Items.Count) throw new Exception("Bundled startup playlist did not load every current sample item.");
                foreach (MFSP.Core.PlaylistItem item in grid.Items)
                    if (!File.Exists(item.Path)) throw new Exception("Missing bundled media: " + item.Path);
                if (!((Button)preview.FindName("PlayButton")).IsEnabled) throw new Exception("Loaded demo is not ready to play.");
                Console.WriteLine($"PASS STARTUP: bundled {bundled.Items.Count}-item playlist loads automatically with existing media and Play enabled.");
                ((TextBox)preview.FindName("ImageSeconds")).Text = "13";
                ((TextBox)preview.FindName("PdfSeconds")).Text = "9";
                var createEntry = typeof(MainWindow).GetMethod("NewEntry", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
                if (((MFSP.Core.PlaylistItem)createEntry.Invoke(preview, new object[] { "test.jpg" })!).Seconds != 13 ||
                    ((MFSP.Core.PlaylistItem)createEntry.Invoke(preview, new object[] { "test.pdf" })!).Seconds != 9) throw new Exception("Per-type timing failed.");
                var firstItem = (MFSP.Core.PlaylistItem)grid.Items[0];
                var editBox = new TextBox { DataContext = firstItem, Text = "17" };
                typeof(MainWindow).GetMethod("EntrySecondsChanged", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(preview, new object[] { editBox, new RoutedEventArgs() });
                if (((MFSP.Core.PlaylistItem)grid.Items[0]).Seconds != 17 || ((MFSP.Core.PlaylistItem)grid.Items[1]).Seconds != 10) throw new Exception("Individual timing changed other entries.");
                Console.WriteLine("PASS TIMING: type defaults and individual row editing remain independent.");
                var pathEditor = new TextBox { DataContext = grid.Items[0], Text = "https://example.com/demo" };
                typeof(MainWindow).GetMethod("EntryPathChanged", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(preview, new object[] { pathEditor, new RoutedEventArgs() });
                if (((MFSP.Core.PlaylistItem)grid.Items[0]).Kind != "Web" || ((MFSP.Core.PlaylistItem)grid.Items[0]).Seconds != 17) throw new Exception("Path editing failed to switch media type or preserve timing.");
                Console.WriteLine("PASS PATH EDIT: local entry changes to HTTP web playback without losing timing.");
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                var setAll = typeof(MainWindow).GetMethod("SetAllEntriesAsync", flags)!;
                await (Task)setAll.Invoke(preview, new object[] { false })!;
                if (System.Linq.Enumerable.Any(System.Linq.Enumerable.Cast<MFSP.Core.PlaylistItem>(grid.Items), i => i.Enabled) || grid.Items.Count != bundled.Items.Count) throw new Exception("Deselect all deleted entries or left enabled rows.");
                await (Task)setAll.Invoke(preview, new object[] { true })!;
                var entryToggle = new CheckBox { DataContext = grid.Items[1], IsChecked = false };
                typeof(MainWindow).GetMethod("EntryEnabledChanged", flags)!.Invoke(preview, new object[] { entryToggle, new RoutedEventArgs() });
                if (((MFSP.Core.PlaylistItem)grid.Items[1]).Enabled) throw new Exception("Individual disable did not apply.");
                ((ComboBox)preview.FindName("SortChoice")).SelectedIndex = 1;
                typeof(MainWindow).GetMethod("SortClick", flags)!.Invoke(preview, new object[] { preview, new RoutedEventArgs() });
                var kinds = System.Linq.Enumerable.Select(System.Linq.Enumerable.Cast<MFSP.Core.PlaylistItem>(grid.Items), i => i.Kind).ToArray();
                if (!System.Linq.Enumerable.SequenceEqual(kinds, System.Linq.Enumerable.OrderBy(kinds, x => x, StringComparer.OrdinalIgnoreCase))) throw new Exception("Type sorting failed.");
                Console.WriteLine("PASS PLAYLIST: select/deselect all, individual enable checkbox, type sorting and retained rows.");
                var navigationPlayer = (MFSP.Core.PlaybackController)typeof(MainWindow).GetField("player", flags)!.GetValue(preview)!;
                var input = typeof(MainWindow).GetMethod("HandleInputAsync", flags)!;
                await navigationPlayer.PlayAsync(new[] { new MFSP.Core.PlaylistItem { Path = Path.GetFullPath(Path.Combine(folder, "PDF.pdf")), Seconds = 100 }, new MFSP.Core.PlaylistItem { Path = Path.GetFullPath(Path.Combine(folder, "JPG.jpg")), Seconds = 100 } });
                await (Task)input.Invoke(preview, new object[] { System.Windows.Input.Key.Right, false })!;
                await (Task)input.Invoke(preview, new object[] { System.Windows.Input.Key.Right, false })!;
                if (navigationPlayer.Document?.PageIndex != 2 || !navigationPlayer.Automatic) throw new Exception("Repeated Right should advance twice without changing Auto.");
                await (Task)input.Invoke(preview, new object[] { System.Windows.Input.Key.Right, true })!;
                if (navigationPlayer.Index != 1 || !navigationPlayer.Automatic) throw new Exception("Ctrl+Right failed to skip remaining PDF pages.");
                navigationPlayer.SetAutomatic(false);
                await (Task)input.Invoke(preview, new object[] { System.Windows.Input.Key.Left, true })!;
                if (navigationPlayer.Index != 0 || navigationPlayer.Automatic) throw new Exception("Ctrl+Left failed to preserve Manual.");
                navigationPlayer.Stop();
                Console.WriteLine("PASS NAVIGATION: rapid arrows retain Auto and advance pages; Ctrl arrows skip whole files and preserve mode.");
                var powerpoint = new MFSP.Core.PlaylistItem { Path = Path.Combine(folder, "PPTX.pptx") };
                if (!MFSP.Core.MediaFiles.Supports(powerpoint.Path)) throw new Exception("PowerPoint import is disabled.");
                var loader = typeof(MainWindow).GetMethod("LoadResourceAsync", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
                var imageItem = new MFSP.Core.PlaylistItem { Path = Path.GetFullPath(Path.Combine(folder, "JPG.jpg")) };
                var firstImage = await (Task<object>)loader.Invoke(preview, new object[] { imageItem, CancellationToken.None })!;
                var secondImage = await (Task<object>)loader.Invoke(preview, new object[] { imageItem, CancellationToken.None })!;
                if (!ReferenceEquals(firstImage, secondImage)) throw new Exception("Image was decoded again instead of reusing the cached frame.");
                using (var firstPdf = await PdfSession.OpenAsync(Path.Combine(folder, "PDF.pdf"), CancellationToken.None))
                using (var secondPdf = await PdfSession.OpenAsync(Path.Combine(folder, "PDF.pdf"), CancellationToken.None))
                    if (!ReferenceEquals(firstPdf.Frame, secondPdf.Frame)) throw new Exception("PDF page was rendered again instead of reusing cache.");
                for (var i = 0; i < 2050; i++) FrameCache.Put("limit-test-" + i, (BitmapSource)firstImage);
                if (FrameCache.Get("limit-test-0") != null || FrameCache.Bytes > FrameCache.Limit) throw new Exception("Frame cache limit failed.");
                Console.WriteLine("PASS FRAME CACHE: image/PDF reuse, old frame eviction and bounded memory accounting.");
                if (!PowerPointSession.MissingMessage.Contains("PDF") || !PowerPointSession.MissingMessage.Contains("needed")) throw new Exception("Missing PowerPoint guidance absent.");
                if (!MemoryPolicy.IsLow(16L * 1024 * MemoryPolicy.MiB, 600 * MemoryPolicy.MiB) || !MemoryPolicy.IsLow(4L * 1024 * MemoryPolicy.MiB, 499 * MemoryPolicy.MiB) || MemoryPolicy.IsLow(16L * 1024 * MemoryPolicy.MiB, 2L * 1024 * MemoryPolicy.MiB)) throw new Exception("Memory pressure thresholds incorrect.");
                if (!uiOnly && !Environment.GetCommandLineArgs().Contains("--web-keys-only"))
                {
                using (var native = (PowerPointSession)await (Task<object>)loader.Invoke(preview, new object[] { powerpoint, CancellationToken.None })!)
                {
                    if (native.PageCount != 6) throw new Exception("PowerPoint adapter slide count failed.");
                    native.Position(new System.Drawing.Rectangle(100, 100, 960, 600), AudienceMode.Borderless);
                    var shortcutCount = 0; var fileShortcutCount = 0;
                    native.InstallShortcuts(key => key == System.Windows.Input.Key.Right, _ => shortcutCount++, Dispatcher.CurrentDispatcher, _ => fileShortcutCount++);
                    SetForegroundWindow(native.WindowHandle);
                    await Task.Delay(250);
                    if (GetForegroundWindow() == native.WindowHandle)
                    {
                        keybd_event(0x27, 0, 0, UIntPtr.Zero); keybd_event(0x27, 0, 2, UIntPtr.Zero);
                        await Task.Delay(100);
                        keybd_event(0x27, 0, 0, UIntPtr.Zero); keybd_event(0x27, 0, 2, UIntPtr.Zero);
                        await Task.Delay(100);
                        await SendKeyAsync(0x27, true);
                        if (fileShortcutCount != 1) throw new Exception("PowerPoint Ctrl+Right forwarding failed.");
                        if (shortcutCount != 2) throw new Exception("Native slideshow arrow shortcut forwarding failed.");
                        Console.WriteLine("PASS POWERPOINT SHORTCUTS: two Right events and Ctrl+Right forwarded from owned slideshow.");
                    }
                    else
                    {
                        var foregroundClass = new System.Text.StringBuilder(256); GetClassName(GetForegroundWindow(), foregroundClass, 256);
                        Console.WriteLine($"SKIP physical PowerPoint shortcut test: Windows refused foreground activation; current class={foregroundClass}. Hook installation succeeded.");
                    }
                    using (var mirror = new MirrorTestWindow(native)) { await Task.Delay(100); }
                    native.SetPaused(true); native.SetPaused(false);
                    for (var slide = 1; slide < native.PageCount; slide++) if (!await native.MoveAsync(1, CancellationToken.None) || native.PageIndex != slide) throw new Exception("PowerPoint adapter navigation failed.");
                    if (await native.MoveAsync(1, CancellationToken.None)) throw new Exception("PowerPoint adapter did not finish.");
                }
                var ppsxPath = Path.Combine(folder, "PPSX.ppsx");
                if (File.Exists(ppsxPath))
                {
                    var originalBytes = File.ReadAllBytes(ppsxPath);
                    using (var showFile = PowerPointSession.Open(ppsxPath, CancellationToken.None))
                    {
                        showFile.Position(new System.Drawing.Rectangle(100, 100, 960, 600), AudienceMode.ActualSize);
                        if (showFile.PageCount < 1) throw new Exception("PPSX has no slides.");
                        if (showFile.PageCount > 1) await showFile.MoveAsync(1, CancellationToken.None);
                        dynamic deck = typeof(PowerPointSession).GetField("presentation", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(showFile)!;
                        deck.Saved = 0; // Simulate show settings or annotations marking this read-only session dirty.
                    }
                    if (!System.Linq.Enumerable.SequenceEqual(originalBytes, File.ReadAllBytes(ppsxPath))) throw new Exception("PPSX source changed during playback.");
                    Console.WriteLine("PASS PPSX: supplied show opens, navigates, closes despite dirty state, and source bytes remain unchanged.");
                }
                PowerPointSession.ReleaseEngine();
                Console.WriteLine("PASS POWERPOINT ADAPTER: six native slides, pause/resume, hook installation, borderless placement, end-of-deck and cleanup. PASS MEMORY thresholds.");
                }
            }
            if (!uiOnly)
            {
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                var webPlayer = (MFSP.Core.PlaybackController)typeof(MainWindow).GetField("player", flags)!.GetValue(preview)!;
                var interaction = (CheckBox)preview.FindName("WebInteraction");
                typeof(MainWindow).GetMethod("ShowAudience", flags)!.Invoke(preview, null);
                AudienceWindow Audience() => (AudienceWindow)typeof(MainWindow).GetField("audience", flags)!.GetValue(preview)!;
                async Task FocusWeb()
                {
                    Audience().Activate(); ForceForeground(new System.Windows.Interop.WindowInteropHelper(Audience()).Handle);
                    if (interaction.IsChecked == true && typeof(MainWindow).GetField("currentFrame", flags)!.GetValue(preview) is WebFrame frame) frame.Browser.Focus();
                    await Task.Delay(100);
                    if (GetForegroundWindow() != new System.Windows.Interop.WindowInteropHelper(Audience()).Handle) throw new Exception("MFSP audience focus required for end-to-end test.");
                }
                async Task CheckKey(byte key, bool alt, bool shift, int expected)
                {
                    await FocusWeb(); keyTarget = new System.Windows.Interop.WindowInteropHelper(Audience()).Handle; await SendKeyAsync(key, true, alt, shift);
                    var deadline = DateTime.UtcNow.AddSeconds(8);
                    while ((webPlayer.Index != expected || webPlayer.State == MFSP.Core.PlaybackState.Loading) && DateTime.UtcNow < deadline) await Task.Delay(100);
                    if (webPlayer.Index != expected || webPlayer.State == MFSP.Core.PlaybackState.Loading) throw new Exception($"Actual web navigation failed key={key:X} interaction={interaction.IsChecked} index={webPlayer.Index}, expected={expected}");
                }
                webPlayer.SetAutomatic(false);
                await webPlayer.PlayAsync(new[] {
                    new MFSP.Core.PlaylistItem { Path = Path.GetFullPath(Environment.GetCommandLineArgs().Contains("--text-keys") ? "artifacts/validation/settings-theme/text-fixtures/sample.txt" : Path.Combine(folder, "html.html")), Seconds = 20 },
                    new MFSP.Core.PlaylistItem { Path = Path.GetFullPath(Environment.GetCommandLineArgs().Contains("--text-keys") ? "artifacts/validation/settings-theme/text-fixtures/sample.md" : Path.Combine(folder, "Link-URL.url")), Seconds = 20 } });
                foreach (var interact in new[] { false, true })
                {
                    interaction.IsChecked = interact;
                    await CheckKey(0x46, false, true, 1); await CheckKey(0x42, false, true, 0);
                    await CheckKey(0x27, false, true, 1); await CheckKey(0x25, false, true, 0);
                    await CheckKey(0x22, true, false, 1); await CheckKey(0x21, true, false, 0);
                }
                nextBinding.KeyName = "Ctrl+Shift+N";
                saveShortcuts.Invoke(preview, new object[] { preview, new RoutedEventArgs() });
                foreach (var interact in new[] { false, true }) { interaction.IsChecked = interact; await CheckKey(0x4e, false, true, 1); await CheckKey(0x42, false, true, 0); }
                typeof(MainWindow).GetMethod("ResetShortcutsClick", flags)!.Invoke(preview, new object[] { preview, new RoutedEventArgs() });
                Console.WriteLine("PASS CUSTOM WEB KEYS: remapped Ctrl+Shift+N advances the selected web/text fixtures with interaction on/off.");
                var zoomChoice = (ComboBox)preview.FindName("WebZoomChoice");
                foreach (var interact in new[] { false, true })
                {
                    interaction.IsChecked = interact;
                    for (int digit = 1; digit <= 4; digit++)
                    {
                        await FocusWeb(); keyTarget = new System.Windows.Interop.WindowInteropHelper(Audience()).Handle;
                        await SendKeyAsync((byte)(0x30 + digit), true, true, true); await Task.Delay(350);
                        if (zoomChoice.SelectedIndex != digit - 1 || ((WebFrame)typeof(MainWindow).GetField("currentFrame", flags)!.GetValue(preview)!).Zoom.Mode != (MFSP.Core.WebZoomMode)(digit - 1)) throw new Exception("Zoom shortcut failed: " + digit);
                    }
                    await SendKeyAsync(0x30, true, true, true); await Task.Delay(350);
                    if (zoomChoice.SelectedIndex != 0) throw new Exception("Zoom cycle did not wrap.");
                }
                Console.WriteLine("PASS WEB ZOOM KEYS: four direct modes and cycle with interaction on/off.");
                await FocusWeb(); keyTarget = new System.Windows.Interop.WindowInteropHelper(Audience()).Handle; await SendKeyAsync(0x49, true, true, true);
                if (interaction.IsChecked != false) throw new Exception("Web interaction hotkey failed.");
                await FocusWeb(); keyTarget = new System.Windows.Interop.WindowInteropHelper(Audience()).Handle; await SendKeyAsync(0x4d, true, true, true); await Task.Delay(700);
                var menu = (System.Windows.Forms.ContextMenuStrip?)typeof(MainWindow).GetField("playbackMenu", flags)!.GetValue(preview);
                if (menu == null || !menu.Visible) throw new Exception("Playback menu shortcut failed. " + ((TextBlock)preview.FindName("Feedback")).Text);
                var cornerPoint = Audience().PlaybackMenuAnchor();
                if (Math.Abs(menu.Left - cornerPoint.X) > 40 || Math.Abs((Audience().MenuAbove ? menu.Bottom : menu.Top) - cornerPoint.Y) > 40 || menu.Font.Size > 10 || menu.Width > 360) throw new Exception("Context menu is not compact and corner anchored.");
                if (preview.IsActive || GetForegroundWindow() == new System.Windows.Interop.WindowInteropHelper(preview).Handle) throw new Exception("Context menu activated main window.");
                menu.Close(); await Task.Delay(150);
                var cornerButton = (Button)typeof(AudienceWindow).GetField("menuButton", flags)!.GetValue(Audience())!;
                cornerButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(250);
                menu = (System.Windows.Forms.ContextMenuStrip?)typeof(MainWindow).GetField("playbackMenu", flags)!.GetValue(preview);
                if (menu == null || !menu.Visible || preview.IsActive || Math.Abs(menu.Left - cornerPoint.X) > 40) throw new Exception("Corner button menu location/focus failed.");
                var nextButton = menu.Items.OfType<System.Windows.Forms.ToolStripMenuItem>().First(b => b.Text == "Next file");
                nextButton.PerformClick(); await Task.Delay(500);
                if (webPlayer.Index != 1) throw new Exception("Playback menu next file failed.");
                webPlayer.Stop();
                await webPlayer.PlayAsync(new[] { new MFSP.Core.PlaylistItem { Path = Path.GetFullPath(Path.Combine(folder, "html.html")), Seconds = 20 }, new MFSP.Core.PlaylistItem { Path = Path.GetFullPath(Path.Combine(folder, "JPG.jpg")), Seconds = 20, Zoom = MFSP.Core.WebZoomMode.Custom, ZoomPercent = 175 } });
                webPlayer.SetAutomatic(false);
                var crashFrame = (WebFrame)typeof(MainWindow).GetField("currentFrame", flags)!.GetValue(preview)!;
                try { await crashFrame.Browser.CoreWebView2.CallDevToolsProtocolMethodAsync("Page.crash", "{}").WaitAsync(TimeSpan.FromSeconds(3)); } catch { }
                var recoveryDeadline = DateTime.UtcNow.AddSeconds(10);
                while ((webPlayer.Index != 1 || webPlayer.State != MFSP.Core.PlaybackState.Playing) && DateTime.UtcNow < recoveryDeadline) await Task.Delay(100);
                if (webPlayer.Index != 1 || webPlayer.State != MFSP.Core.PlaybackState.Playing || webPlayer.Automatic) throw new Exception("Native web renderer failure did not advance safely in Manual.");
                Console.WriteLine("PASS RECOVERY: deliberately crashed owned HTML renderer; MFSP continued to image in Manual without exiting.");
                var audienceImage = (Image)typeof(AudienceWindow).GetField("image", flags)!.GetValue(Audience())!;
                if (Math.Abs(audienceImage.Width - audienceImage.Source.Width * 1.75) > 1) throw new Exception("Image row custom zoom did not apply.");
                webPlayer.Stop();
                ((ComboBox)preview.FindName("PdfZoomDefault")).SelectedIndex = 1;
                typeof(MainWindow).GetMethod("SaveZoomDefaultsClick", flags)!.Invoke(preview, new object[] { preview, new RoutedEventArgs() });
                await webPlayer.PlayAsync(new[] { new MFSP.Core.PlaylistItem { Path = Path.GetFullPath(Path.Combine(folder, "PDF.pdf")), Seconds = 20 } });
                await Task.Delay(300);
                if (audienceImage.Width < Audience().ActualWidth - 80) throw new Exception("PDF type-default Fit width did not apply.");
                webPlayer.Stop();
                await webPlayer.PlayAsync(new[] { new MFSP.Core.PlaylistItem { Path = Path.GetFullPath(Path.Combine(folder, "PDF.pdf")), Seconds = 20, Zoom = MFSP.Core.WebZoomMode.ActualSize } });
                await Task.Delay(200);
                if (Math.Abs(audienceImage.Width - audienceImage.Source.Width) > 1) throw new Exception("PDF 100 percent row override did not beat type default.");
                ((ComboBox)preview.FindName("PdfZoomDefault")).SelectedIndex = 0;
                typeof(MainWindow).GetMethod("SaveZoomDefaultsClick", flags)!.Invoke(preview, new object[] { preview, new RoutedEventArgs() });
                Console.WriteLine("PASS VISUAL ZOOM: image custom percent, PDF type-default Fit width and row 100 percent override.");
                var outputMap = (System.Collections.Generic.Dictionary<string, AudienceWindow>)typeof(MainWindow).GetField("outputs", flags)!.GetValue(preview)!;
                var originalAudience = Audience();
                var survivor = new AudienceWindow();
                outputMap.Add("test-secondary-output", survivor);
                survivor.Show();
                ((ComboBox)preview.FindName("OutputMode")).SelectedIndex = 0;
                ((ComboBox)preview.FindName("ExtendedOutputMode")).SelectedIndex = 2;
                typeof(MainWindow).GetMethod("ApplyOutputModes", flags)!.Invoke(preview, null);
                if (survivor.Mode != AudienceMode.Borderless || originalAudience.Mode != AudienceMode.ActualSize) throw new Exception("Primary/extended modes were coupled.");
                var mayExit = typeof(MainWindow).GetMethod("CanExitPresentation", flags)!;
                if ((bool)mayExit.Invoke(preview, new object[] { (Func<bool>)(() => false) })! || !(bool)mayExit.Invoke(preview, new object[] { (Func<bool>)(() => true) })!) throw new Exception("Running playback exit confirmation failed.");
                originalAudience.Close();
                if (webPlayer.State != MFSP.Core.PlaybackState.Playing || Audience() != survivor || !survivor.IsVisible) throw new Exception("Closing primary stopped remaining output.");
                await webPlayer.StepAsync(1);
                if (webPlayer.State != MFSP.Core.PlaybackState.Playing) throw new Exception("Surviving output cannot progress.");
                webPlayer.Stop();
                if (survivor.IsVisible) throw new Exception("Stop left audience output visible.");
                typeof(MainWindow).GetMethod("CloseOutputs", flags)!.Invoke(preview, null);
                if (!(bool)mayExit.Invoke(preview, new object[] { (Func<bool>)(() => throw new Exception("Idle exit prompted")) })!) throw new Exception("Idle exit failed.");
                Console.WriteLine("PASS INDEPENDENT OUTPUTS: primary/extended modes, surviving-window playback/navigation, stop hides outputs, exit confirmation decision. Secondary window simulated on available monitor.");

                if (((ComboBox)preview.FindName("DisplayPreset")).SelectedIndex != 5) throw new Exception("Closing audience reset display preset.");
                typeof(MainWindow).GetMethod("ShowAudience", flags)!.Invoke(preview, null);
                if (!Audience().IsVisible) throw new Exception("Audience did not reopen with retained preset.");
                webPlayer.Stop(); typeof(MainWindow).GetMethod("CloseOutputs", flags)!.Invoke(preview, null);
                Console.WriteLine("PASS actual MFSP HTML/URL playback: F/B, modifier arrows, legacy page keys in both interaction modes; interaction toggle, menu next file, retained display preset and reopen.");
            }
            if (((TextBlock)preview.FindName("HelpText")).Text.Length < 1000) throw new Exception("Packaged help missing.");
            var choices = (WrapPanel)preview.FindName("DisplayChoices");
            if (System.Linq.Enumerable.Any(System.Linq.Enumerable.Cast<CheckBox>(choices.Children), c => c.IsChecked != true)) throw new Exception("Default display selection excludes a screen.");
            if (choices.Children.Count != System.Windows.Forms.Screen.AllScreens.Length) throw new Exception("Display inventory mismatch.");
            if (!uiOnly)
            {
            typeof(MainWindow).GetMethod("ShowAudience", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(preview, null);
            typeof(MainWindow).GetMethod("CloseOutputs", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(preview, null);
            Console.WriteLine("PASS DISPLAY: detected display checkboxes and audience window creation/cleanup.");
            }
            foreach (CheckBox choice in choices.Children) choice.IsChecked = false;
            await (Task)typeof(MainWindow).GetMethod("PlayAsync", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(preview, null)!;
            var controller = (MFSP.Core.PlaybackController)typeof(MainWindow).GetField("player", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(preview)!;
            if (controller.State != MFSP.Core.PlaybackState.Idle) throw new Exception("Playback started with no audience selection.");
            foreach (CheckBox choice in choices.Children) choice.IsChecked = true;
            Console.WriteLine("PASS DISPLAY: empty audience selection prevents playback.");
            {
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                var grid = (DataGrid)preview.FindName("PlaylistGrid");
                var rows = (System.Collections.ObjectModel.ObservableCollection<MFSP.Core.PlaylistItem>)grid.ItemsSource;
                var originalRows = rows.ToArray();
                for (int n = rows.Count; n < 35; n++) rows.Add(new MFSP.Core.PlaylistItem { Path = Path.GetFullPath(Path.Combine(folder, "JPG.jpg")), AddedOrder = n + 1 });
                ((TabControl)preview.FindName("Tabs")).SelectedIndex = 1; preview.UpdateLayout(); await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                if (grid.SelectionMode != DataGridSelectionMode.Extended || grid.ActualHeight < 280 || grid.RowHeight > 22 || preview.Height > 720) throw new Exception($"HD layout too dense or too tall: grid={grid.ActualHeight}, row={grid.RowHeight}, window={preview.Height}");
                var selectedIds = rows.Skip(1).Take(2).Select(x => x.Id).ToArray();
                grid.SelectedItems.Clear(); grid.SelectedItems.Add(rows[1]); grid.SelectedItems.Add(rows[2]);
                typeof(MainWindow).GetMethod("UpClick", flags)!.Invoke(preview, new object[] { preview, new RoutedEventArgs() });
                if (!rows.Take(2).Select(x => x.Id).SequenceEqual(selectedIds)) throw new Exception("UI multi-row move failed.");
                await (Task)typeof(MainWindow).GetMethod("RemoveSelectedAsync", flags)!.Invoke(preview, null)!;
                if (rows.Any(x => selectedIds.Contains(x.Id))) throw new Exception("UI multi-row removal failed.");
                var zoomRow = rows[0];
                var zoomChoice = new ComboBox { DataContext = zoomRow }; for (int n=0;n<6;n++) zoomChoice.Items.Add(n); zoomChoice.SelectedIndex = 5;
                typeof(MainWindow).GetMethod("EntryZoomChanged", flags)!.Invoke(preview, new object[] { zoomChoice, new SelectionChangedEventArgs(ComboBox.SelectionChangedEvent, Array.Empty<object>(), Array.Empty<object>()) });
                var percent = new TextBox { DataContext = rows[0], Text = "175" };
                typeof(MainWindow).GetMethod("EntryZoomPercentChanged", flags)!.Invoke(preview, new object[] { percent, new RoutedEventArgs() });
                if (rows[0].Zoom != MFSP.Core.WebZoomMode.Custom || rows[0].ZoomPercent != 175) throw new Exception("Per-row custom zoom edit failed.");
                ((ComboBox)preview.FindName("PdfZoomDefault")).SelectedIndex = 1;
                typeof(MainWindow).GetMethod("SaveZoomDefaultsClick", flags)!.Invoke(preview, new object[] { preview, new RoutedEventArgs() });
                if (!File.Exists(prefsPath)) throw new Exception("Presentation defaults were not saved.");
                typeof(MainWindow).GetMethod("UiLargerClick", flags)!.Invoke(preview, new object[] { preview, new RoutedEventArgs() });
                if (((ScaleTransform)((Grid)preview.FindName("AppLayout")).LayoutTransform).ScaleX <= 1) throw new Exception("UI scaling failed.");
                typeof(MainWindow).GetMethod("UiResetClick", flags)!.Invoke(preview, new object[] { preview, new RoutedEventArgs() });
                var dpiSize = (preview.Width, preview.Height); preview.Width = 1050; preview.Height = 560; preview.UpdateLayout(); await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                if (grid.ActualHeight < 140) throw new Exception("Playlist unavailable in smaller logical work area.");
                preview.Width = dpiSize.Item1; preview.Height = dpiSize.Item2;
                typeof(MainWindow).GetMethod("ClearListClick", flags)!.Invoke(preview, new object[] { preview, new RoutedEventArgs() });
                if (rows.Count != 0 || controller.State != MFSP.Core.PlaybackState.Idle) throw new Exception("Clear list failed.");
                foreach (var row in originalRows) rows.Add(row);
                ((ComboBox)preview.FindName("PdfZoomDefault")).SelectedIndex = 0;
                typeof(MainWindow).GetMethod("SaveZoomDefaultsClick", flags)!.Invoke(preview, new object[] { preview, new RoutedEventArgs() });
                Console.WriteLine("PASS COMPACT UI: HD work area and smaller logical work area; extended selection move/delete, clear, zoom row editing/default save and interface scaling.");
            }
            if (uiOnly)
            {
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                var outputMap = (System.Collections.Generic.Dictionary<string, AudienceWindow>)typeof(MainWindow).GetField("outputs", flags)!.GetValue(preview)!;
                var ownerField = typeof(MainWindow).GetField("audience", flags)!;
                var closed = typeof(MainWindow).GetMethod("OutputClosed", flags)!;
                var primaryKey = System.Windows.Forms.Screen.PrimaryScreen!.DeviceName;
                var first = new AudienceWindow { ShowActivated = false };
                var second = new AudienceWindow { ShowActivated = false };
                outputMap.Add(primaryKey, first); outputMap.Add("simulated-extended", second);
                ownerField.SetValue(preview, first);
                first.Closed += (_, _) => closed.Invoke(preview, new object[] { primaryKey, first });
                second.Closed += (_, _) => closed.Invoke(preview, new object[] { "simulated-extended", second });
                first.Show(); second.Show();
                ((ComboBox)preview.FindName("OutputMode")).SelectedIndex = 0;
                ((ComboBox)preview.FindName("ExtendedOutputMode")).SelectedIndex = 2;
                typeof(MainWindow).GetMethod("ApplyOutputModes", flags)!.Invoke(preview, null);
                if (first.Mode != AudienceMode.ActualSize || second.Mode != AudienceMode.Borderless) throw new Exception("Independent output modes failed.");
                await controller.PlayAsync(new[] { new MFSP.Core.PlaylistItem { Path = Path.GetFullPath(Path.Combine(folder, "html.html")), Seconds = 5 }, new MFSP.Core.PlaylistItem { Path = Path.GetFullPath(Path.Combine(folder, "JPG.jpg")), Seconds = 5 } });
                controller.SetAutomatic(false);
                var mayExit = typeof(MainWindow).GetMethod("CanExitPresentation", flags)!;
                if ((bool)mayExit.Invoke(preview, new object[] { (Func<bool>)(() => false) })! || !(bool)mayExit.Invoke(preview, new object[] { (Func<bool>)(() => true) })!) throw new Exception("Exit decision failed.");
                nextBinding.KeyName = "Ctrl+Shift+N";
                saveShortcuts.Invoke(preview, new object[] { preview, new RoutedEventArgs() });
                var focusedResolver = typeof(MainWindow).GetMethod("ResolveFocusedKey", flags)!;
                foreach (var interact in new[] { false, true })
                {
                    ((CheckBox)preview.FindName("WebInteraction")).IsChecked = interact;
                    var action = (Action?)focusedResolver.Invoke(preview, new object[] { new System.Windows.Interop.WindowInteropHelper(first).Handle, 0x4e, true, true, false });
                    if (action == null) throw new Exception("Remapped web command was not routed.");
                    action();
                    for (int n = 0; n < 100 && (controller.Index != 1 || controller.State == MFSP.Core.PlaybackState.Loading); n++) await Task.Delay(25);
                    if (controller.Index != 1) throw new Exception("Remapped command did not navigate actual content.");
                    await controller.AdvanceAsync(-1);
                }
                typeof(MainWindow).GetMethod("ResetShortcutsClick", flags)!.Invoke(preview, new object[] { preview, new RoutedEventArgs() });
                Console.WriteLine("PASS WEB COMMAND ROUTING: edited Ctrl+Shift+N navigates actual HTML with interaction on/off via focused-window route; no physical input injected.");
                first.Close();
                if (controller.State != MFSP.Core.PlaybackState.Playing || ownerField.GetValue(preview) != second) throw new Exception("Owner closure stopped remaining playback.");
                var live = (WebFrame)typeof(MainWindow).GetField("currentFrame", flags)!.GetValue(preview)!;
                if (live.Browser.Parent == null) throw new Exception("Live web frame was not transferred.");
                await controller.AdvanceAsync(1);
                if (controller.Index != 1 || !second.IsVisible) throw new Exception("Remaining output did not advance.");
                controller.Repeat = false; await controller.AdvanceAsync(1);
                if (second.IsVisible) throw new Exception("Completed playback left output visible.");
                controller.Stop();
                typeof(MainWindow).GetMethod("CloseOutputs", flags)!.Invoke(preview, null);
                if (!(bool)mayExit.Invoke(preview, new object[] { (Func<bool>)(() => throw new Exception("Idle exit prompted")) })!) throw new Exception("Idle exit failed.");
                Console.WriteLine("PASS OUTPUT LIFECYCLE: independent modes, live HTML owner transfer on closure, remaining output advances, end hides outputs, running/idle exit decisions; second display simulated.");
            }
            foreach (var theme in new[] { 0, 1, 2 })
            foreach (var page in new[] { 0, 1, 2, 3, 4 })
            {
                ((ComboBox)preview.FindName("ThemeChoice")).SelectedIndex = theme;
                ((TabControl)preview.FindName("Tabs")).SelectedIndex = page;
                preview.UpdateLayout();
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                var bitmap = new RenderTargetBitmap((int)preview.ActualWidth, (int)preview.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(preview);
                var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var file = File.Create(Path.Combine(output, $"ui-theme{theme}-{page}.png")); encoder.Save(file);
            }
            ((ComboBox)preview.FindName("ThemeChoice")).SelectedIndex = 0;
            Console.WriteLine("PASS UI: five tabs rendered in dark/light/system modes; help present.");
        }
        finally { ((MFSP.Core.PlaybackController)typeof(MainWindow).GetField("player", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(preview)!).Stop(); preview.Close(); if (previousPrefs != null) File.WriteAllBytes(prefsPath, previousPrefs); else if (File.Exists(prefsPath)) File.Delete(prefsPath); if (previousAgreement != null) File.WriteAllBytes(agreementPath, previousAgreement); else if (File.Exists(agreementPath)) File.Delete(agreementPath); }
    }
    [StructLayout(LayoutKind.Sequential)] private struct CursorPoint { public int X, Y; }
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out CursorPoint point);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    internal static async Task SendFocusedKey(IntPtr target, byte key, bool control = false, bool alt = false, bool shift = false)
    {
        ForceForeground(target); await Task.Delay(150);
        if (GetForegroundWindow() != target) throw new Exception("Owned Office window did not acquire focus; no keys sent.");
        keyTarget = target;
        await SendKeyAsync(key, control, alt, shift);
    }
    private static IntPtr keyTarget;
    private static async Task SendKeyAsync(byte key, bool control = false, bool alt = false, bool shift = false)
    {
        if (control) { keybd_event(0x11, 0, 0, UIntPtr.Zero); await Task.Delay(40); }
        if (shift) { keybd_event(0x10, 0, 0, UIntPtr.Zero); await Task.Delay(40); }
        if (alt) { keybd_event(0x12, 0, 0, UIntPtr.Zero); await Task.Delay(40); }
        var target = keyTarget;
        if (target != IntPtr.Zero) ForceForeground(target);
        var extended = key is >= 0x21 and <= 0x28 ? 1u : 0u;
        try { keybd_event(key, 0, extended, UIntPtr.Zero); await Task.Delay(40); keybd_event(key, 0, extended | 2u, UIntPtr.Zero); }
        finally { if (shift) keybd_event(0x10, 0, 2, UIntPtr.Zero); if (alt) keybd_event(0x12, 0, 2, UIntPtr.Zero); if (control) keybd_event(0x11, 0, 2, UIntPtr.Zero); }
        await Task.Delay(150);
    }
    private static void ForceForeground(IntPtr target)
    {
        var currentThread = GetCurrentThreadId();
        var foregroundThread = GetWindowThreadProcessId(GetForegroundWindow(), out _);
        var attached = foregroundThread != currentThread && AttachThreadInput(currentThread, foregroundThread, true);
        try { SetForegroundWindow(target); }
        finally { if (attached) AttachThreadInput(currentThread, foregroundThread, false); }
    }
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint first, uint second, bool attach);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, System.Text.StringBuilder name, int count);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);
    private sealed class MirrorTestWindow : IDisposable
    {
        private readonly AudienceWindow window = new();
        public MirrorTestWindow(PowerPointSession session) { window.Show(); window.SetFrame(session); }
        public void Dispose() => window.Close();
    }
    private static void ProbePowerPoint(string path)
    {
        if (Process.GetProcessesByName("POWERPNT").Length != 0) { Console.WriteLine("SKIP PowerPoint probe: an existing PowerPoint process is running."); return; }
        dynamic? application = null; dynamic? presentation = null; dynamic? show = null;
        try
        {
            application = Activator.CreateInstance(Type.GetTypeFromProgID("PowerPoint.Application")!);
            application!.AutomationSecurity = 3;
            presentation = application.Presentations.Open(Path.GetFullPath(path), -1, 0, 0);
            int count = presentation.Slides.Count;
            presentation.SlideShowSettings.ShowType = 2;
            presentation.SlideShowSettings.AdvanceMode = 1;
            show = presentation.SlideShowSettings.Run();
            show.View.GotoSlide(Math.Min(2, count));
            int position = show.View.CurrentShowPosition;
            if (position != Math.Min(2, count)) throw new Exception("PowerPoint slide navigation failed.");
            Console.WriteLine($"PASS PowerPoint feasibility: opened {count} slides read-only; windowed slideshow; native GotoSlide({position}); click count={show.View.GetClickCount()}.");
        }
        finally
        {
            try
            {
                if (show != null) { try { show.View.Exit(); } catch (COMException) { } finally { Marshal.FinalReleaseComObject(show); } }
            }
            finally
            {
                try
                {
                    if (presentation != null)
                    {
                        // A hidden read-only presentation may already be removed when its show exits.
                        try { presentation.Saved = -1; presentation.Close(); }
                        catch (COMException ex) when (ex.HResult == unchecked((int)0x80048010) || ex.HResult == unchecked((int)0x80010108)) { }
                        finally { Marshal.FinalReleaseComObject(presentation); }
                    }
                }
                finally
                {
                    if (application != null)
                    {
                        try { if (application.Presentations.Count == 0) application.Quit(); }
                        catch (COMException ex) when (ex.HResult == unchecked((int)0x80010108)) { }
                        finally { Marshal.FinalReleaseComObject(application); }
                    }
                }
            }
        }
    }
}

