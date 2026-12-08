using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Linq;
using System.Reflection;
using MFSP.App;
using MFSP.Core;

internal static class TextIntegration
{
    public static async Task Run(string folder, string output)
    {
        var agreement = typeof(MainWindow).Assembly.GetType("MFSP.App.FirstRunAgreement")!;
        var agreementFolder = Path.GetFullPath(Path.Combine(output,"agreement-state"));
        bool Accepted() => (bool)agreement.GetMethod("IsAccepted")!.Invoke(null,new object[]{agreementFolder})!;
        agreement.GetMethod("SaveAcceptance")!.Invoke(null,new object[]{agreementFolder});
        foreach(var answers in new[]{(false,true),(true,false),(true,true)})
        {
            var removed=(bool)agreement.GetMethod("Withdraw")!.Invoke(null,new object[]{agreementFolder,new Func<bool>(()=>answers.Item1),new Func<bool>(()=>answers.Item2)})!;
            if(removed!=(answers.Item1&&answers.Item2) || Accepted()==removed) throw new Exception("Agreement withdrawal persistence failed.");
        }
        agreement.GetMethod("SaveAcceptance")!.Invoke(null,new object[]{agreementFolder});
        if(!Accepted()) throw new Exception("Agreement reacceptance failed.");
        Console.WriteLine("PASS AGREEMENT: either cancellation preserves acceptance; two confirmations remove it; reacceptance persists.");
        if(MemoryPolicy.Budget(8*1024*MemoryPolicy.MiB,400*MemoryPolicy.MiB)!=0 || MemoryPolicy.Budget(8*1024*MemoryPolicy.MiB,6*1024*MemoryPolicy.MiB)<=MemoryPolicy.Budget(8*1024*MemoryPolicy.MiB,1024*MemoryPolicy.MiB)) throw new Exception("Adaptive memory reserve/budget failed.");
        var warmOwner=new MainWindow();
        try
        {
            var warm=typeof(MainWindow).GetMethod("WarmPlaylistAsync",BindingFlags.NonPublic|BindingFlags.Instance)!;
            var imagePath=Path.GetFullPath(Path.Combine(folder,"PNG.png"));
            FrameCache.Clear();
            await (Task)warm.Invoke(warmOwner,new object[]{Task.CompletedTask,new[]{new PlaylistItem{Path=Path.Combine(output,"missing.png")},new PlaylistItem{Path=imagePath}},CancellationToken.None})!;
            if(!MemoryPolicy.UnderPressure && FrameCache.Get(FrameCache.Key(imagePath))==null) throw new Exception("Warmup did not continue after invalid item.");
            using var canceled=new CancellationTokenSource();canceled.Cancel();FrameCache.Clear();
            await (Task)warm.Invoke(warmOwner,new object[]{Task.CompletedTask,new[]{new PlaylistItem{Path=imagePath}},canceled.Token})!;
            if(FrameCache.Bytes!=0)throw new Exception("Canceled warmup populated cache.");
            Console.WriteLine("PASS ADAPTIVE WARMUP: low-memory reserve, growing budget, bad-item continuation and canceled queue.");
        }
        finally{warmOwner.Close();}
        CheckOverlayTriggersAndAgreement();
        CheckInteraction();
        CheckSettings();
        await CheckZoomControls(folder);
        var fixture = Path.GetFullPath(Path.Combine(output, "text-fixtures"));
        Directory.CreateDirectory(fixture);
        var textPath = Path.Combine(fixture, "sample.txt");
        var markdownPath = Path.Combine(fixture, "sample.md");
        await File.WriteAllTextAsync(textPath, "Unicode: café සිංහල\n<script>window.bad=true</script>");
        File.Copy(Path.Combine(folder, "PNG.png"), Path.Combine(fixture, "image.png"), true);
        await File.WriteAllTextAsync(markdownPath, "# FilePlayer\n\n|A|B|\n|-|-|\n|1|2|\n\n```text\ncode sample\n```\n\n![local image](image.png)\n\n<script>window.bad=true</script>");
        var window = new Window { Width = 800, Height = 600, ShowActivated = false, ShowInTaskbar = false, Title = "FilePlayer text rendering check" };
        try
        {
            window.Show();
            using var cache = new WebCache();
            void Attach(WebFrame frame) => window.Content = frame.Browser;
            WebFrame textFrame;
            using (var text = await cache.AcquireAsync(textPath, Attach, () => false, (_, _) => { }, CancellationToken.None))
            {
                textFrame = (WebFrame)text.Frame;
                var check = await textFrame.Browser.ExecuteScriptAsync("document.querySelector('pre').textContent.includes('<script>') && document.body.textContent.includes('සිංහල') && typeof window.bad==='undefined'");
                if (check != "true") throw new Exception("Literal Unicode text rendering failed: " + check);
                Console.WriteLine("PASS TEXT BROWSER: Unicode rendered; HTML remains literal and cannot execute.");
            }
            using (var markdown = await cache.AcquireAsync(markdownPath, Attach, () => true, (_, _) => { }, CancellationToken.None))
            {
                var frame = (WebFrame)markdown.Frame;
                var check = await frame.Browser.ExecuteScriptAsync("!!document.querySelector('h1') && !!document.querySelector('table') && !!document.querySelector('pre code') && typeof window.bad==='undefined'");
                if (check != "true") throw new Exception("Markdown DOM rendering failed: " + check);
                var deadline = DateTime.UtcNow.AddSeconds(5);
                while (await frame.Browser.ExecuteScriptAsync("document.querySelector('img').naturalWidth>0") != "true")
                {
                    if (DateTime.UtcNow > deadline) throw new Exception("Relative Markdown image failed to render.");
                    await Task.Delay(100);
                }
                frame.Zoom.SetMode(WebZoomMode.Custom, 150); await frame.Zoom.ApplyAsync();
                if (Math.Abs(frame.Browser.ZoomFactor - 1.5) > .01) throw new Exception("Markdown zoom failed.");
                Console.WriteLine("PASS MARKDOWN BROWSER: heading/table/code, local relative image, inert HTML, and 150% zoom.");
            }
            using (var reused = await cache.AcquireAsync(textPath, Attach, () => false, (_, _) => { }, CancellationToken.None))
                if (!ReferenceEquals(textFrame, reused.Frame)) throw new Exception("Text browser cache was not reused.");
            Console.WriteLine("PASS TEXT CACHE: original browser reused after visiting Markdown.");
            var htmlPath=Path.GetFullPath(Path.Combine(folder,"html.html"));
            var linkPath=Path.GetFullPath(Path.Combine(folder,"Link-URL.url"));
            for(var cycle=0;cycle<20;cycle++)
            {
                using var reused=await cache.AcquireAsync(cycle%2==0?htmlPath:linkPath,Attach,()=>false,(_,_)=>{},CancellationToken.None);
                var frame=(WebFrame)reused.Frame;
                await Task.Delay(60);
                if(!frame.Browser.IsVisible || !ReferenceEquals(window.Content,frame.Browser) || await frame.Browser.ExecuteScriptAsync("document.body.innerText.length>0")!="true") throw new Exception("Repeated browser reattachment failed at "+cycle);
            }
            Console.WriteLine("PASS CACHE STRESS: 20 alternating browser reattachments remain visible with live document content.");
            foreach (var name in new[] { "TXT-ASCII-art.txt", "MD-markdown.md" })
            {
                var samplePath = Path.GetFullPath(Path.Combine(folder, name));
                if (!File.Exists(samplePath)) continue;
                using var sample = await cache.AcquireAsync(samplePath, Attach, () => false, (_, _) => { }, CancellationToken.None);
                var frame = (WebFrame)sample.Frame;
                var source = await TextFiles.ReadAsync(samplePath, CancellationToken.None);
                string check;
                if (name.EndsWith(".txt"))
                {
                    var expected = System.Text.Json.JsonSerializer.Serialize(source.Replace("\r\n", "\n").Replace("\r", "\n"));
                    check = await frame.Browser.ExecuteScriptAsync("document.querySelector('pre').textContent === " + expected + " && getComputedStyle(document.querySelector('pre')).fontFamily.toLowerCase().includes('monospace')");
                }
                else check = await frame.Browser.ExecuteScriptAsync("document.querySelector('h1').textContent.includes('MARKDOWN SHOWCASE') && !!document.querySelector('table td h3') && !document.body.textContent.includes('<div style=')");
                if (check != "true") throw new Exception("Supplied sample rendering failed: " + name);
                using var preview = File.Create(Path.Combine(output, name + ".png"));
                await frame.Browser.CoreWebView2.CapturePreviewAsync(Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat.Png, preview);
                Console.WriteLine("PASS SUPPLIED SAMPLE: " + name + (name.EndsWith(".txt") ? " exact normalized text and monospaced font." : " Markdown heading and styled HTML tables rendered."));
            }

        }
        finally { window.Content = null; window.Close(); }
    }
    private static void CheckOverlayTriggersAndAgreement()
    {
        var method = typeof(AudienceWindow).GetMethod("ShouldRevealControls", BindingFlags.NonPublic | BindingFlags.Static)!;
        bool Reveal(double x,double y,double speed) => (bool)method.Invoke(null,new object[] {new Point(x,y),new Size(1366,768),OverlayCorner.TopRight,speed})!;
        if (!Reveal(20,750,0) || !Reveal(683,750,0) || !Reveal(600,400,1200) || Reveal(600,400,100) || Reveal(-5,400,1500)) throw new Exception("Overlay trigger policy failed.");
        var owner = new MainWindow();
        try
        {
            var parse=typeof(MainWindow).GetMethod("ParseCommandGesture",BindingFlags.NonPublic|BindingFlags.Static)!;
            parse.Invoke(null,new object[]{"Ctrl+Alt+Shift+Menu"}); parse.Invoke(null,new object[]{"Ctrl+Alt+Menu"});
            var resolve=typeof(MainWindow).GetMethod("ResolveCommand",BindingFlags.NonPublic|BindingFlags.Instance)!;
            if ((FixedCommand?)resolve.Invoke(owner,new object[]{0x5D,true,true,true})!=FixedCommand.TogglePlaybackControls || (FixedCommand?)resolve.Invoke(owner,new object[]{0x5D,true,false,true})!=FixedCommand.PlaybackMenu || resolve.Invoke(owner,new object[]{0x5D,false,false,false})!=null) throw new Exception("Menu-key modifiers or standard Menu preservation failed.");
            var viewerType=typeof(MainWindow).Assembly.GetType("MFSP.App.DocumentViewerWindow")!;
            var viewer=(Window)Activator.CreateInstance(viewerType,Path.GetFullPath("THIRD_PARTY_NOTICES.md"))!;
            var viewerRoot=(DockPanel)viewer.Content;
            if(!viewerRoot.Children.OfType<TextBox>().Single().Text.Contains("Markdig")) throw new Exception("In-app credits viewer failed.");
            viewer.Close();
            var choice=(ComboBox)owner.FindName("ThemeChoice");
            foreach (var theme in new[] {0,1})
            {
                choice.SelectedIndex=theme;
                typeof(MainWindow).GetMethod("ApplyTheme",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(owner,null);
                var type=typeof(MainWindow).Assembly.GetType("MFSP.App.FirstRunAgreementWindow")!;
                var dialog=(Window)Activator.CreateInstance(type)!;
                var root=(Grid)dialog.Content;
                var summary=root.Children.OfType<TextBox>().Single();
                var background=((System.Windows.Media.SolidColorBrush)dialog.Background).Color;
                var ink=((System.Windows.Media.SolidColorBrush)summary.Foreground).Color;
                if (theme==0 && (background.R>100 || ink.R<150) || theme==1 && (background.R<200 || ink.R>100)) throw new Exception("Agreement contrast failed.");
                root.Measure(new Size(740,540));root.Arrange(new Rect(0,0,740,540));root.UpdateLayout();
                var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap(740,540,96,96,System.Windows.Media.PixelFormats.Pbgra32);bitmap.Render(root);
                Directory.CreateDirectory("artifacts/validation/themes");
                using(var stream=File.Create($"artifacts/validation/themes/agreement-{theme}.png")) {var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));encoder.Save(stream);}
                dialog.Close();
            }
        }
        finally {owner.Close();}
        Console.WriteLine("PASS OVERLAY TRIGGERS / AGREEMENT: bottom-left, bottom-center, fast/slow movement and dark/light contrast.");
    }
    private static void CheckInteraction()
    {
        var prefs = Path.Combine(AppContext.BaseDirectory, "data", "presentation-settings.json");
        var previous = File.Exists(prefs) ? File.ReadAllBytes(prefs) : null;
        var owner = new MainWindow();
        MainWindow? reopened = null;
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        try
        {
            var checkbox = (CheckBox)owner.FindName("WebInteraction");
            var field = typeof(MainWindow).GetField("currentFrame", flags)!;
            var resolve = typeof(MainWindow).GetMethod("ResolveFocusedKey", flags)!;
            var native = new StubNative(); field.SetValue(owner, native);
            checkbox.IsChecked = false;
            object? Route(int key, bool ctrl=false, bool shift=false, bool alt=false) => resolve.Invoke(owner, new object[] { native.WindowHandle, key, ctrl, shift, alt });
            if (Route(0x27) == null) throw new Exception("Locked native content lost presentation arrows.");
            checkbox.IsChecked = true;
            if (Route(0x27) != null || Route(0x20) != null) throw new Exception("Unlocked Office keys were intercepted.");
            if (Route(0x46,true,true) == null || Route(0x49,true,true,true) == null) throw new Exception("Unlocked native content lost reserved navigation/lock keys.");
            field.SetValue(owner,null);
            reopened = new MainWindow();
            if (((CheckBox)reopened.FindName("WebInteraction")).IsChecked != true) throw new Exception("Interaction preference did not persist.");
            using var audience = new InteractionWindow();
            Console.WriteLine("PASS INTERACTION: locked navigation, unlocked native keys, reserved file/lock shortcuts and saved preference.");
        }
        finally
        {
            typeof(MainWindow).GetField("currentFrame",flags)!.SetValue(owner,null);
            owner.Close(); reopened?.Close();
            if (previous != null) File.WriteAllBytes(prefs,previous); else if(File.Exists(prefs)) File.Delete(prefs);
        }
    }
    private sealed class InteractionWindow : IDisposable
    {
        private readonly AudienceWindow window = new();
        public InteractionWindow()
        {
            var scroll = (ScrollViewer)typeof(AudienceWindow).GetField("scrolling",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(window)!;
            window.SetContentInteraction(false); if(scroll.IsHitTestVisible) throw new Exception("Locked scrolling still interactive.");
            window.SetContentInteraction(true); if(!scroll.IsHitTestVisible) throw new Exception("Unlocked scrolling unavailable.");
        }
        public void Dispose() => window.Close();
    }
    private sealed class StubNative : INativeDocumentSession
    {
        public IntPtr WindowHandle => new(12345); public bool IsClosed => false;
        public object Frame => this; public int PageIndex => 0; public int PageCount => 2;
        public Task<bool> MoveAsync(int direction,CancellationToken token) => Task.FromResult(true);
        public void Position(System.Drawing.Rectangle bounds,AudienceMode mode) { }
        public void SetPaused(bool paused) { } public void Dispose() { }
    }
    private static void CheckSettings()
    {
        var file = Path.Combine(AppContext.BaseDirectory, "data", "text-extensions.json");
        var previous = File.Exists(file) ? File.ReadAllBytes(file) : null;
        MainWindow? first = null, second = null;
        try
        {
            if (File.Exists(file)) File.Delete(file);
            first = new MainWindow();
            CheckThemes(first);
            var options = (WrapPanel)first.FindName("TextExtensionOptions");
            if (!options.Children.OfType<CheckBox>().Single(b => (string)b.Content == ".txt").IsChecked.GetValueOrDefault() || options.Children.OfType<CheckBox>().Single(b => (string)b.Content == ".csv").IsChecked == true) throw new Exception("Text settings defaults incorrect.");
            ((TextBox)first.FindName("CustomTextExtension")).Text = "TESTNOTE";
            void Click(MainWindow owner, string name) => typeof(MainWindow).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(owner, new object[] { owner, new RoutedEventArgs() });
            Click(first, "AddTextExtensionClick");
            options.Children.OfType<CheckBox>().Single(b => (string)b.Content == ".testnote").IsChecked = true;
            Click(first, "SaveTextExtensionsClick");
            first.Close(); first = null;
            second = new MainWindow();
            options = (WrapPanel)second.FindName("TextExtensionOptions");
            var custom = options.Children.OfType<CheckBox>().Single(b => (string)b.Content == ".testnote");
            if (custom.IsChecked != true || !TextFiles.Supports("example.testnote")) throw new Exception("Custom extension did not persist.");
            custom.IsChecked = false;
            Click(second, "RemoveCustomTextExtensionsClick"); Click(second, "SaveTextExtensionsClick");
            if (options.Children.OfType<CheckBox>().Any(b => (string)b.Content == ".testnote") || TextFiles.Supports("example.testnote")) throw new Exception("Custom extension removal failed.");
            if (second.FindName("TextZoomDefault") is not ComboBox || second.FindName("MarkdownZoomDefault") is not ComboBox) throw new Exception("Text zoom settings missing.");
            Console.WriteLine("PASS TEXT SETTINGS: defaults, custom addition/save/reload/removal, and separate text/Markdown zoom editors.");
        }
        finally
        {
            first?.Close(); second?.Close();
            if (previous != null) File.WriteAllBytes(file, previous); else if (File.Exists(file)) File.Delete(file);
            TextFiles.Configure(new[] { ".txt", ".text" });
        }
    }
    private static void CheckThemes(MainWindow owner)
    {
        var choice = (ComboBox)owner.FindName("ThemeChoice");
        var grid = (DataGrid)owner.FindName("PlaylistGrid");
        var tabs = (TabControl)owner.FindName("Tabs");
        foreach (var index in new[] { 0, 1, 2 })
        {
            choice.SelectedIndex = index;
            typeof(MainWindow).GetMethod("ApplyTheme", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(owner, null);
            var expected = (System.Windows.Media.SolidColorBrush)Application.Current.Resources["ControlBackground"];
            if (((System.Windows.Media.SolidColorBrush)grid.Background).Color != expected.Color) throw new Exception("Playlist did not follow theme.");
            if (index == 0 && expected.Color.R > 100 || index == 1 && expected.Color.R < 200) throw new Exception("Theme palette mismatch.");
            tabs.SelectedItem = tabs.Items.OfType<TabItem>().Single(t => (string)t.Header == "Settings");
            var content = (FrameworkElement)owner.Content;
            content.Measure(new Size(1240, 660)); content.Arrange(new Rect(0, 0, 1240, 660)); content.UpdateLayout();
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(1240, 660, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            bitmap.Render(content);
            Directory.CreateDirectory("artifacts/validation/themes");
            using var stream = File.Create($"artifacts/validation/themes/settings-{index}.png");
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap)); encoder.Save(stream);
        }
        tabs.SelectedItem = tabs.Items.OfType<TabItem>().Single(t => (string)t.Header == "Setup");
        ((System.Collections.IList)grid.ItemsSource).Add(new PlaylistItem { Path = "Sample.pdf" });
        ((System.Collections.IList)grid.ItemsSource).Add(new PlaylistItem { Path = "Sample.md" });
        foreach (int theme in new[] { 0, 1 })
        {
            choice.SelectedIndex = theme;
            typeof(MainWindow).GetMethod("ApplyTheme", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(owner, null);
            var content = (FrameworkElement)owner.Content;
            content.Measure(new Size(1240, 660)); content.Arrange(new Rect(0, 0, 1240, 660)); content.UpdateLayout();
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(1240, 660, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            bitmap.Render(content);
            using var stream = File.Create($"artifacts/validation/themes/playlist-{theme}.png");
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap)); encoder.Save(stream);
        }
        choice.SelectedIndex = 0;
        Console.WriteLine("PASS THEMES: dark/light/system playlist follows palette; Settings previews rendered.");
    }
    private static async Task CheckZoomControls(string folder)
    {
        var owner = new MainWindow();
        var audience = new AudienceWindow();
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        try
        {
            var player = (PlaybackController)typeof(MainWindow).GetField("player", flags)!.GetValue(owner)!;
            await player.PlayAsync(new[] { new PlaylistItem { Path = Path.GetFullPath(Path.Combine(folder, "PNG.png")), Seconds = 20 } });
            var adjust = typeof(MainWindow).GetMethod("AdjustAudienceZoom", flags)!;
            adjust.Invoke(owner, new object[] { 1 }); adjust.Invoke(owner, new object[] { 1 });
            var setting = (ZoomSetting)typeof(MainWindow).GetField("liveZoomOverride", flags)!.GetValue(owner)!;
            if (Math.Abs(setting.Percent - 121) > .01) throw new Exception("Repeated zoom did not accumulate.");
            for (int i = 0; i < 80; i++) adjust.Invoke(owner, new object[] { -1 });
            setting = (ZoomSetting)typeof(MainWindow).GetField("liveZoomOverride", flags)!.GetValue(owner)!;
            if (setting.Percent != 25) throw new Exception("Zoom lower limit failed.");
            audience.ConfigureControls(new OverlayOptions(), new AudienceControlCapabilities(true, false, true, false, true, false, false, false, true, Zoom: true));
            var panel = (Panel)typeof(AudienceWindow).GetField("overlayButtons", flags)!.GetValue(audience)!;
            if (!panel.Children.OfType<Button>().Any(b => b.Tag is AudienceControlCommand.ZoomIn)) throw new Exception("Zoom button missing.");
            audience.ConfigureControls(new OverlayOptions(), new AudienceControlCapabilities(true, false, true, false, true, true, true, false, true));
            if (panel.Children.OfType<Button>().Any(b => b.Tag is AudienceControlCommand.ZoomIn)) throw new Exception("Audio-only controls incorrectly expose zoom.");
            audience.SetControlShortcuts("Ctrl+Shift+U", "Ctrl+Shift+M");
            audience.SetContentInteraction(true);
            var toggle = panel.Children.OfType<CheckBox>().Single();
            if (toggle.Content != null || toggle.IsChecked != true || !toggle.ToolTip.ToString()!.Contains("Ctrl+Shift+U")) throw new Exception("Compact interaction checkbox/shortcut failed.");
            bool? interactionRequested = null; audience.InteractionRequested += enabled => interactionRequested = enabled;
            toggle.IsChecked = false; toggle.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            if (interactionRequested != false) throw new Exception("Checkbox did not request lock.");
            var menuButton = panel.Children.OfType<Button>().Single(b => (string?)b.Content == "☰");
            bool menuRequested = false; audience.ControlsRequested += () => menuRequested = true;
            menuButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (!menuRequested || menuButton.Width < 28 || !menuButton.ToolTip.ToString()!.Contains("Ctrl+Shift+M")) throw new Exception("Menu button/shortcut failed.");
            if (panel.Children.OfType<Button>().Any(b => b.Tag is AudienceControlCommand.PlayPause or AudienceControlCommand.VolumeUp or AudienceControlCommand.VolumeDown && b.ToolTip != null)) throw new Exception("Obvious controls still have tooltips.");
            var overlay = (Border)typeof(AudienceWindow).GetField("overlay", flags)!.GetValue(audience)!;
            overlay.Visibility = Visibility.Visible;
            var root = (FrameworkElement)audience.Content;
            root.Measure(new Size(800, 450)); root.Arrange(new Rect(0,0,800,450)); root.UpdateLayout();
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(800,450,96,96,System.Windows.Media.PixelFormats.Pbgra32); bitmap.Render(root);
            using (var stream = File.Create("artifacts/validation/themes/playback-strip.png"))
            { var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap)); encoder.Save(stream); }
            Console.WriteLine("PASS COMPACT CONTROLS: unlabelled synced checkbox, customized tooltip keys, menu event and minimal tooltips.");
            player.Stop();
            Console.WriteLine("PASS AUDIENCE ZOOM: cumulative increments, lower bound, visual buttons and audio-only hiding.");
        }
        finally { audience.Close(); owner.Close(); }
    }
}
