using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MFSP.Core;
using Microsoft.Win32;

namespace MFSP.App;

public partial class MainWindow : Window
{
    private readonly ObservableCollection<PlaylistItem> entries = [];
    private readonly PlaybackController player;
    // Presentation timing is calculated from the stopwatch, so a 100 ms UI tick
    // keeps controls responsive without repeatedly rebuilding UI during video decode.
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private double lastTick;
    private double lastMemoryCheck;
    private PlaybackState lastNativeState;
    private AudienceWindow? audience;
    private object? currentFrame;
    private bool busyImport;
    private bool syncingOutputMode;
    private WebCache webCache = new();
    private CancellationTokenSource warmupCancellation = new();
    private Task imageWarmup = Task.CompletedTask;
    private readonly string dataFolder = Path.Combine(AppContext.BaseDirectory, "data");

    public MainWindow()
    {
        InitializeComponent();
        PlaylistGrid.ItemsSource = entries;
        player = new PlaybackController(LoadResourceAsync);
        player.Changed += UpdateState;
        player.Changed += () => { if(player.State is PlaybackState.Idle or PlaybackState.Completed or PlaybackState.Error) warmupCancellation.Cancel(); };
        player.FailureNoticeAsync = ShowFailureNoticeAsync;
        player.Changed += () => { if (player.Document is INativeDocumentSession ppt && lastNativeState != player.State) ppt.SetPaused(player.State == PlaybackState.Paused); lastNativeState = player.State; };
        player.FrameChanged += frame => { currentFrame = frame; ApplyPreviewVisibility(); SetOutputFrame(frame); if (frame != null && player.Current is { } current) ScheduleWarmup(current); };
        player.Problem += Report;
        entries.CollectionChanged += (_, _) => { CountText.Text = $"{entries.Count(i => i.Enabled)} enabled / {entries.Count} items"; UpdateState(); };
        timer.Tick += async (_, _) => await SafePlaybackTickAsync();
        RepeatList.IsChecked = true;
        RepeatList.Checked += (_, _) => player.Repeat = true;
        RepeatList.Unchecked += (_, _) => player.Repeat = false;
        VolumeSlider.ValueChanged += (_, _) => player.Volume = VolumeSlider.Value / 100;
        MuteAudio.Checked += (_, _) => player.Muted = true;
        MuteAudio.Unchecked += (_, _) => player.Muted = false;
        FitWidth.Checked += (_, _) => { foreach (var output in outputs.Values) output.SetFitWidth(true); };
        FitWidth.Unchecked += (_, _) => { foreach (var output in outputs.Values) output.SetFitWidth(false); };
        Closed += (_, _) => { Dispatcher.UnhandledException -= RecoverUiException; focusedKeys?.Dispose(); playbackMenu?.Close(); warmupCancellation.Cancel(); timer.Stop(); player.Stop(); webCache.Dispose(); FrameCache.Clear(); PdfSession.ClearCache(); PowerPointSession.ReleaseEngine(); CloseOutputs(); SystemEvents.DisplaySettingsChanged -= DisplaysChanged; SystemEvents.UserPreferenceChanged -= PreferencesChanged; };
        Closing += ConfirmPresentationExit;
        InitializeDisplayModes();
        InitializeShortcuts();
        InitializeAppearanceAndHelp();
        AgreementAccepted.IsChecked = FirstRunAgreement.IsAccepted(dataFolder);
        SystemEvents.DisplaySettingsChanged += DisplaysChanged;
        LoadTimingDefaults();
        InitializePresentationSettings();
        InitializeTextSettings();
        Dispatcher.UnhandledException += RecoverUiException;
        RefreshDisplays();
        UpdateState();
        timer.Start();
        Loaded += async (_, _) =>
        {
            if (!FirstRunAgreement.EnsureAccepted(this, dataFolder)) { Close(); return; }
            AgreementAccepted.IsChecked = true;
            InitializeFocusedKeys();
            Tabs.IsEnabled = false;
            try
            {
                var saved = Path.Combine(dataFolder, "startup.mfsp.json");
                await LoadPlaylistIntoEditorAsync(File.Exists(saved) ? saved : BundledPlaylistPath);
            }
            catch (Exception ex) { Report($"Startup playlist could not load: {ex.Message}. Use Open playlist or Load bundled demo."); }
            finally { Tabs.IsEnabled = true; }
        };
    }

    private static string BundledPlaylistPath => Path.Combine(AppContext.BaseDirectory, "Demo", "Demo.mfsp.json");
    private void ScheduleWarmup(PlaylistItem current)
    {
        warmupCancellation.Cancel(); warmupCancellation.Dispose(); warmupCancellation = new();
        var token = warmupCancellation.Token;
        var snapshot = entries.Where(x=>x.Enabled).ToArray();
        var index = Array.FindIndex(snapshot,x=>x.Id==current.Id);
        if(index<0) return;
        var offsets = new[]{1,2,-1,0}.Concat(Enumerable.Range(3,Math.Max(0,snapshot.Length-3)));
        var ordered = offsets.Select(n=>index+n).Where(n=>player.Repeat || (n>=0 && n<snapshot.Length))
            .Select(n=>snapshot[(n%snapshot.Length+snapshot.Length)%snapshot.Length]).DistinctBy(x=>x.Id).ToArray();
        var protectedPaths = ordered.Take(4).Select(x=>x.Path).ToArray();
        FrameCache.Protect(protectedPaths); webCache.Protect(protectedPaths);
        // Serialize warmers; cancellation prevents stale work from competing with a new selection.
        imageWarmup = WarmPlaylistAsync(imageWarmup, ordered, token);
    }
    private async Task WarmPlaylistAsync(Task previous, PlaylistItem[] ordered, CancellationToken token)
    {
        try { await previous; await Task.Delay(350,token); }
        catch(OperationCanceledException) { return; }
        var warmed=0;
        foreach(var next in ordered.Take(MemoryPolicy.WarmCount))
        {
            if(token.IsCancellationRequested || MemoryPolicy.UnderPressure || (warmed>=4 && FrameCache.Bytes>FrameCache.Limit*9/10)) break;
            warmed++;
            try
            {
                if(ImageFiles.Supports(next.Path)) await LoadImageAsync(next,token);
                else if(MediaFiles.IsPdf(next.Path))
                {
                    using var pdf=await PdfSession.OpenAsync(next.Path,token);
                    for(var page=1;page<3 && !MemoryPolicy.UnderPressure;page++) if(!await pdf.MoveAsync(1,token)) break;
                }
                else if(MediaFiles.IsMedia(next.Path)) await WarmSmallMediaAsync(next.Path,token);
                await Task.Delay(80,token);
            }
            catch(OperationCanceledException) { break; }
            catch(Exception) { /* One bad speculative item must not prevent later warming. */ }
        }
    }
    private static async Task WarmSmallMediaAsync(string path, CancellationToken token)
    {
        var info=new FileInfo(path);
        if(!info.Exists || info.Length>10*MemoryPolicy.MiB || MemoryPolicy.UnderPressure) return;
        // Read through Windows' shared file cache: the native media decoder consumes this
        // same cache, unlike an unused managed byte[] copy. No second decoder or sound.
        await using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete,65536,FileOptions.Asynchronous);
        var buffer=new byte[65536];
        while(!MemoryPolicy.UnderPressure && await stream.ReadAsync(buffer,token)>0) { }
    }
    private void ClearCacheClick(object sender, RoutedEventArgs e)
    {
        warmupCancellation.Cancel(); warmupCancellation.Dispose(); warmupCancellation = new();
        player.Stop(); webCache.Dispose(); webCache = new WebCache(); FrameCache.Clear(); PdfSession.ClearCache(); PowerPointSession.ReleaseEngine();
        Report("Playback stopped and memory caches cleared. Press Play to reload. Browser cookies and disk cache are retained.");
    }
    private async Task LoadPlaylistIntoEditorAsync(string path)
    {
        if (!File.Exists(path)) return;
        var playlist = await PlaylistStore.LoadAsync(path);
        player.Stop(); entries.Clear();
        foreach (var entry in playlist.Items) entries.Add(entry);
        Report($"Loaded {playlist.Name}: {entries.Count} items. Press Play to start; edit or replace them in Setup.");
    }
    private async void BundledDemoClick(object sender, RoutedEventArgs e) => await Guard(() => LoadPlaylistIntoEditorAsync(BundledPlaylistPath));
    private async void SaveStartupClick(object sender, RoutedEventArgs e) => await Guard(async () =>
    {
        Directory.CreateDirectory(dataFolder);
        await PlaylistStore.SaveAsync(Path.Combine(dataFolder, "startup.mfsp.json"), new Playlist { Name = "My startup playlist", Items = entries.ToList() });
        Report("Current playlist saved as the startup playlist. It will load next time you open FilePlayer.");
    });

    private async Task<object> LoadResourceAsync(PlaylistItem item, CancellationToken token)
    {
        if (MediaFiles.IsOfficeDocument(item.Path)) return OfficeDocumentSession.Open(item.Path, token);
        if (MediaFiles.IsPowerPoint(item.Path))
        {
            token.ThrowIfCancellationRequested();
            if (PowerPointSession.IsInstalled) return PowerPointSession.Open(item.Path, token);
            Report(PowerPointSession.MissingMessage);
            var drawing = new DrawingVisual();
            using (var context = drawing.RenderOpen())
            {
                context.DrawRectangle(new SolidColorBrush(Color.FromRgb(16, 24, 39)), null, new Rect(0, 0, 1280, 720));
                var message = new FormattedText(PowerPointSession.MissingMessage,
                    System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 32, Brushes.White, 1)
                    { MaxTextWidth = 1100, MaxTextHeight = 550, Trimming = TextTrimming.CharacterEllipsis };
                context.DrawText(message, new Point(90, 100));
            }
            var frame = new RenderTargetBitmap(1280, 720, 96, 96, PixelFormats.Pbgra32);
            frame.Render(drawing); frame.Freeze();
            return frame;
        }
        if (MediaFiles.IsMedia(item.Path)) return await MediaSession.OpenAsync(item.Path, token);
        if (MediaFiles.IsPdf(item.Path)) return await PdfSession.OpenAsync(item.Path, token);
        if (MediaFiles.IsWeb(item.Path))
            return await webCache.AcquireAsync(item.Path, frame => audience?.SetFrame(frame), () => WebInteraction.IsChecked == true,
                async (key, repeat) => { if (!repeat) await Guard(() => HandleInputAsync(KeyInterop.KeyFromVirtualKey(key & 0xffff), (key & 0x10000) != 0)); }, token, key => IsPresentationKey(KeyInterop.KeyFromVirtualKey(key)));
        return await LoadImageAsync(item, token);
    }

    private static Task<object> LoadImageAsync(PlaylistItem item, CancellationToken token) => Task.Run<object>(() =>
    {
        token.ThrowIfCancellationRequested();
        if (!ImageFiles.Supports(item.Path)) throw new InvalidDataException("Unsupported file type.");
        var info = new FileInfo(item.Path);
        if (!info.Exists) throw new FileNotFoundException("File not found.", item.Path);
        if (info.Length > 100 * 1024 * 1024) throw new InvalidDataException("Image exceeds the 100 MB preview limit.");
        var key = FrameCache.Key(item.Path);
        if (FrameCache.Get(key) is { } cached) return cached;
        using var stream = File.OpenRead(item.Path);
        var metadata = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
        var pixels = (long)metadata.PixelWidth * metadata.PixelHeight;
        var decodeWidth = pixels > 16000000 ? (int)(metadata.PixelWidth * Math.Sqrt(16000000.0 / pixels)) : 0;
        stream.Position = 0;
        var bitmap = new BitmapImage();
        bitmap.BeginInit(); bitmap.CacheOption = BitmapCacheOption.OnLoad;
        if (decodeWidth > 0) bitmap.DecodePixelWidth = decodeWidth;
        bitmap.StreamSource = stream; bitmap.EndInit(); bitmap.Freeze();
        token.ThrowIfCancellationRequested();
        FrameCache.Put(key, bitmap);
        return bitmap;
    }, token);

    private void UpdateState()
    {
        StatusText.Text = $"{player.State} \u00B7 {(player.Automatic ? "Auto" : "Manual")}";
        CurrentText.Text = player.Current is null ? "No presentation running" : $"{player.Index + 1} / {player.Count}   {player.Current.Name}";
        NextText.Text = player.Next is null ? "End of playlist" : $"Up next: {player.Next.Name}";
        TimerText.Text = player.State == PlaybackState.Loading ? "Loading\u2026" : player.Current is null ? "" : $"{player.RemainingSeconds:0.0}s remaining{(!player.Automatic ? " \u00B7 waiting for manual navigation" : "")}";
        if (player.Media is { } media)
            TimerText.Text = $"{media.PositionSeconds:0.0}s / {(media.DurationSeconds is double duration ? duration.ToString("0.0") + "s" : "unknown duration")}{(!player.Automatic ? " \u00B7 Manual: next item waits for you" : "")}";
        if (player.Document is { } document) TimerText.Text = $"Page {document.PageIndex + 1} / {document.PageCount} \u00B7 " + TimerText.Text;
        PresenterCurrent.Text = CurrentText.Text;
        PresenterNext.Text = NextText.Text;
        PresenterTiming.Text = $"{StatusText.Text} \u00B7 {TimerText.Text}";
        SeekBackButton.IsEnabled = SeekForwardButton.IsEnabled = player.Media?.DurationSeconds != null;
        PlayButton.IsEnabled = entries.Any(i => i.Enabled) && player.State is PlaybackState.Idle or PlaybackState.Completed or PlaybackState.Error;
        PauseButton.IsEnabled = player.State == PlaybackState.Playing;
        ResumeButton.IsEnabled = player.State == PlaybackState.Paused;
        StopButton.IsEnabled = player.State != PlaybackState.Idle;
        if (player.State is PlaybackState.Idle or PlaybackState.Completed or PlaybackState.Error)
            foreach (var window in outputs.Values) window.Hide();
        ConfigureAudienceControls();
        UpdateOutputStatus();
    }

    private void Report(string message)
    {
        Feedback.Text = message;
        try { Directory.CreateDirectory(dataFolder); File.AppendAllText(Path.Combine(dataFolder, "playback.log"), $"{DateTimeOffset.Now:O} {message}{Environment.NewLine}"); }
        catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
    private async Task Guard(Func<Task> action) { try { await action(); } catch (Exception ex) { Report(ex.Message); } }
    private static double ReadSeconds(string text)
    {
        if (!double.TryParse(text, out var seconds) || !double.IsFinite(seconds) || seconds < 0.2 || seconds > 86400)
            throw new InvalidDataException("Choose seconds from 0.2 to 86,400.");
        return seconds;
    }
    private PlaylistItem NewEntry(string path)
    {
        var box = MediaFiles.IsPowerPoint(path) ? PowerPointSeconds : (MediaFiles.IsPdf(path) || MediaFiles.IsOfficeDocument(path)) ? PdfSeconds : MediaFiles.IsWeb(path) ? WebSeconds : MediaFiles.IsAudio(path) ? AudioSeconds : MediaFiles.IsMedia(path) ? VideoSeconds : ImageSeconds;
        nextAddedOrder = Math.Max(nextAddedOrder, entries.Select(i => i.AddedOrder).DefaultIfEmpty().Max()) + 1;
        return new PlaylistItem { AddedOrder = nextAddedOrder, Path = path, Seconds = ReadSeconds(box.Text), PlayUntilEnd = MediaFiles.IsAudio(path) ? AudioUntilEnd.IsChecked == true : MediaFiles.IsMedia(path) && VideoUntilEnd.IsChecked == true };
    }
    private void EntrySecondsChanged(object sender, RoutedEventArgs e)
    {
        if (sender is not TextBox box || box.DataContext is not PlaylistItem item) return;
        try { var seconds = ReadSeconds(box.Text); var index = entries.IndexOf(item); if (index >= 0 && seconds != item.Seconds) entries[index] = item with { Seconds = seconds }; }
        catch (Exception ex) { box.Text = item.Seconds.ToString(); Report(ex.Message); }
    }
    private void EntryUntilEndChanged(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox box && box.DataContext is PlaylistItem item && item.IsMedia)
        { var index = entries.IndexOf(item); if (index >= 0) entries[index] = item with { PlayUntilEnd = box.IsChecked == true }; }
    }
    private void SaveTimingClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var boxes = new[] { ImageSeconds, VideoSeconds, AudioSeconds, PdfSeconds, WebSeconds, PowerPointSeconds };
            var values = boxes.Select(box => ReadSeconds(box.Text)).Concat(new[] { VideoUntilEnd.IsChecked == true ? 1.0 : 0, AudioUntilEnd.IsChecked == true ? 1.0 : 0 }).ToArray();
            Directory.CreateDirectory(dataFolder);
            File.WriteAllText(Path.Combine(dataFolder, "timing.json"), System.Text.Json.JsonSerializer.Serialize(values));
            Report("Timing defaults saved. These apply to new files; existing rows keep their own timing.");
        }
        catch (Exception ex) { Report(ex.Message); }
    }
    private void LoadTimingDefaults()
    {
        try
        {
            var path = Path.Combine(dataFolder, "timing.json"); if (!File.Exists(path)) return;
            var values = System.Text.Json.JsonSerializer.Deserialize<double[]>(File.ReadAllText(path));
            if (values == null || values.Length != 8) return;
            var boxes = new[] { ImageSeconds, VideoSeconds, AudioSeconds, PdfSeconds, WebSeconds, PowerPointSeconds };
            for (var i = 0; i < boxes.Length; i++) boxes[i].Text = ReadSeconds(values[i].ToString()).ToString();
            VideoUntilEnd.IsChecked = values[6] == 1; AudioUntilEnd.IsChecked = values[7] == 1;
        }
        catch (Exception ex) { Report("Could not load timing defaults: " + ex.Message); }
    }
    private void OutputModeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (syncingOutputMode || !displayModesReady) return;
        SaveDisplayModes();
        ApplyOutputModes();
    }
    private async Task<bool> ImportAsync(string[] paths, bool replace = false)
    {
        if (busyImport) return false;
        busyImport = true;
        try
        {

            var recursive = Recursive.IsChecked == true;
            Report("Scanning folder(s)\u2026 supported files will be added; inaccessible folders and unsupported files are skipped.");
            var scan = await Task.Run(() => FolderImport.Scan(paths, recursive));
            var result = scan.Supported;
            if (result.Length == 0) { Report($"No supported files found. Skipped {scan.Unsupported} unsupported files and {scan.UnreadableFolders} unreadable roots."); return false; }
            if (result.Length + (replace ? 0 : entries.Count) > 10000) throw new InvalidDataException("The playlist limit is 10,000 entries.");
            var imported = result.Select(NewEntry).ToArray();
            if (replace) { player.Stop(); entries.Clear(); }
            foreach (var entry in imported) entries.Add(entry);
            Report($"Added {result.Length} supported files. Skipped {scan.Unsupported} unsupported files; inaccessible/hidden/system folders are ignored. Playlist additions apply on next Play.");
            return true;
        }
        finally { busyImport = false; }
    }

    private async Task<bool> PickFilesAsync(bool replace = false)
    {
        var images = string.Join(';', ImageFiles.Extensions.Select(extension => "*" + extension));
        var media = string.Join(';', MediaFiles.VideoExtensions.Concat(MediaFiles.AudioExtensions).Select(extension => "*" + extension));
        var textFiles = string.Join(';', TextFiles.Enabled.Select(extension => "*" + extension));
        var supported = string.Join(';', [images, media, textFiles, "*.docx", "*.xlsx", "*.md", "*.markdown", "*.pdf", "*.html", "*.htm", "*.xhtml", "*.url", "*.ppt", "*.pptx", "*.pps", "*.ppsx"]);
        var dialog = new OpenFileDialog { Multiselect = true, Filter = $"Supported files|{supported}|Images|{images}|Video and audio|{media}", Title = "Choose files for FilePlayer" };
        return dialog.ShowDialog(this) == true && await ImportAsync(dialog.FileNames, replace);
    }
    private async Task<bool> PickFolderAsync(bool replace = false)
    {
        var dialog = new OpenFolderDialog { Title = "Choose a media folder", Multiselect = true };
        return dialog.ShowDialog(this) == true && await ImportAsync(dialog.FolderNames, replace);
    }
    private async void AddFilesClick(object sender, RoutedEventArgs e) => await Guard(async () => { await PickFilesAsync(); });
    private async void AddFolderClick(object sender, RoutedEventArgs e) => await Guard(async () => { await PickFolderAsync(); });
    private async void QuickFilesClick(object sender, RoutedEventArgs e) => await Guard(async () => { if (await PickFilesAsync(true)) await PlayAsync(); });
    private async void QuickFolderClick(object sender, RoutedEventArgs e) => await Guard(async () => { if (await PickFolderAsync(true)) await PlayAsync(); });
    private async void FilesDropped(object sender, DragEventArgs e) => await Guard(async () => { if (e.Data.GetData(DataFormats.FileDrop) is string[] paths) await ImportAsync(paths); });
    private async Task PlayAsync()
    {
        if (!entries.Any(i => i.Enabled)) { Report("Select at least one Play checkbox in Setup first."); return; }
        OverlayEnabled.IsChecked = true;
        initialBarShown = false;
        ShowAudience();
        if (audience == null) return;
        lastTick = clock.Elapsed.TotalSeconds;
        await player.PlayAsync(entries);
    }
    private async void PlayClick(object sender, RoutedEventArgs e) => await Guard(PlayAsync);
    private void PauseClick(object sender, RoutedEventArgs e) { player.Pause(); }
    private void ResumeClick(object sender, RoutedEventArgs e) { if (outputs.Count == 0) { Report("Select an audience display and press Play."); return; } lastTick = clock.Elapsed.TotalSeconds; player.Resume(); }
    private void StopClick(object sender, RoutedEventArgs e) { warmupCancellation.Cancel(); player.Stop(); foreach (var output in outputs.Values) output.Hide(); }
    private async void NextClick(object sender, RoutedEventArgs e) { await Guard(() => player.AdvanceAsync(1)); }
    private async void PreviousClick(object sender, RoutedEventArgs e) { await Guard(() => player.AdvanceAsync(-1)); }
    private void AutoClick(object sender, RoutedEventArgs e) { player.SetAutomatic(true); }
    private void ManualClick(object sender, RoutedEventArgs e) { player.SetAutomatic(false); }
    private void SetupClick(object sender, RoutedEventArgs e) => Tabs.SelectedIndex = 1;

    private async void SaveClick(object sender, RoutedEventArgs e) => await Guard(async () =>
    {
        var dialog = new SaveFileDialog { Filter = "FilePlayer playlist|*.mfsp.json", FileName = PlaylistStore.SuggestedFileName(DateTime.Now) };
        if (dialog.ShowDialog(this) == true) { await PlaylistStore.SaveAsync(dialog.FileName, new Playlist { Name = Path.GetFileNameWithoutExtension(dialog.FileName), Items = entries.ToList() }); Report("Playlist saved."); }
    });
    private async void OpenClick(object sender, RoutedEventArgs e) => await Guard(async () =>
    {
        var dialog = new OpenFileDialog { Filter = "FilePlayer playlist|*.mfsp.json;*.json" };
        if (dialog.ShowDialog(this) != true) return;
        var playlist = await PlaylistStore.LoadAsync(dialog.FileName);
        player.Stop(); entries.Clear();
        foreach (var entry in playlist.Items) entries.Add(entry);
        Report($"Loaded {playlist.Name}. Images, video, audio, PDF and web supported.");
    });
    private void SeekBackClick(object sender, RoutedEventArgs e) { if (player.Media is { } media) player.Seek(media.PositionSeconds - 10); }
    private void SeekForwardClick(object sender, RoutedEventArgs e) { if (player.Media is { } media) player.Seek(media.PositionSeconds + 10); }
    private async void NextPageClick(object sender, RoutedEventArgs e) { await Guard(() => player.StepAsync(1)); }
    private async void PreviousPageClick(object sender, RoutedEventArgs e) { await Guard(() => player.StepAsync(-1)); }
    private void AddUrlClick(object sender, RoutedEventArgs e)
    {
        var url = UrlInput.Text.Trim();
        if (!MediaFiles.IsUrl(url)) { Report("Enter a complete HTTP or HTTPS address."); return; }
        try { entries.Add(NewEntry(url)); UrlInput.Clear(); }
        catch (Exception ex) { Report(ex.Message); }
    }
    private void UpClick(object sender, RoutedEventArgs e) => MoveSelected(-1);
    private void DownClick(object sender, RoutedEventArgs e) => MoveSelected(1);
    private async void RemoveClick(object sender, RoutedEventArgs e) => await Guard(RemoveSelectedAsync);
    private void ReplaceOrder(PlaylistItem[] list) { entries.Clear(); foreach (var entry in list) entries.Add(entry); }
    private void SortClick(object sender, RoutedEventArgs e)
    {
        ReplaceOrder(PlaylistOrder.Sort(entries, SortChoice.SelectedIndex, GroupChoice.SelectedIndex, SortDescending.IsChecked == true));
        Report("Playlist grouped/sorted. Sorting is within each group. Playback order updates on next Play; save to retain it.");
    }
    private async void EntryEnabledChanged(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox box && box.DataContext is PlaylistItem item)
        {
            var index = entries.IndexOf(item);
            if (index >= 0) entries[index] = item with { Enabled = box.IsChecked == true };
            await Guard(() => player.UpdateEnabledAsync(entries));
        }
    }
    private async Task SetAllEntriesAsync(bool enabled)
    {
        for (var i = 0; i < entries.Count; i++) entries[i] = entries[i] with { Enabled = enabled };
        await player.UpdateEnabledAsync(entries);
    }
    private async void SelectAllEntriesClick(object sender, RoutedEventArgs e) => await Guard(() => SetAllEntriesAsync(true));
    private async void DeselectAllEntriesClick(object sender, RoutedEventArgs e) => await Guard(() => SetAllEntriesAsync(false));
    private void ShuffleClick(object sender, RoutedEventArgs e) { var list = entries.ToArray(); Random.Shared.Shuffle(list); ReplaceOrder(list); }

    private static bool IsEditingInput(DependencyObject? element)
    {
        while (element != null)
        {
            if (element is TextBox or ComboBox or Slider or PasswordBox or DataGrid) return true;
            element = element is Visual ? VisualTreeHelper.GetParent(element) : (element as FrameworkContentElement)?.Parent;
        }
        return false;
    }
    private async void PresentationKey(object sender, KeyEventArgs e)
    {
        if (sender == audience && currentFrame is WebFrame) return;
        // Preserve normal typing/dropdown behavior, but do not disable all Setup shortcuts.
        if (IsEditingInput(Keyboard.FocusedElement as DependencyObject)) return;
        var pressedKey = e.Key == Key.System ? e.SystemKey : e.Key;
        if (ResolveCommand(KeyInterop.VirtualKeyFromKey(pressedKey), Keyboard.Modifiers.HasFlag(ModifierKeys.Control), Keyboard.Modifiers.HasFlag(ModifierKeys.Shift), Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) is { } command)
        {
            e.Handled = true;
            if (!e.IsRepeat) await Guard(() => RunFixedCommandAsync(command));
            return;
        }
        var control = Keyboard.Modifiers == ModifierKeys.Control && e.Key is Key.Left or Key.Right;
        if (Keyboard.Modifiers != ModifierKeys.None && !control) return;
        if (!IsPresentationKey(e.Key)) return;
        if (e.IsRepeat) { e.Handled = true; return; }
        e.Handled = true;
        await Guard(() => HandleInputAsync(e.Key, control));
    }
    private Task HandleInputAsync(Key key, bool control) => control && key is Key.Left or Key.Right ? player.AdvanceAsync(key == Key.Right ? 1 : -1) : HandleKeyAsync(key);
    private async Task HandleKeyAsync(Key key)
    {
            key = CanonicalKey(key);
            switch (key)
            {
                case Key.P: await PlayAsync(); break;
                case Key.S: StopClick(this, new RoutedEventArgs()); break;
                case Key.A: player.SetAutomatic(true); break;
                case Key.M: player.SetAutomatic(false); break;
                case Key.Space: if (player.State == PlaybackState.Paused) player.Resume(); else player.Pause(); break;
                case Key.Left: case Key.PageUp: await player.StepAsync(-1); break;
                case Key.PageDown: await player.StepAsync(1); break;
                case Key.Right: await player.StepAsync(1); break;
                case Key.F11: if (audience is not null) { audience.ToggleFullScreen(); SetOutputFrame(currentFrame); } break;
                case Key.Escape: audience?.LeaveFullScreen(); SetOutputFrame(currentFrame); break;
            }
    }

    private async void DemoClick(object sender, RoutedEventArgs e) => await Guard(async () =>
    {
        var folder = Path.Combine(dataFolder, "demo"); Directory.CreateDirectory(folder);
        for (var i = 1; i <= 3; i++)
        {
            var visual = new DrawingVisual();
            using (var drawing = visual.RenderOpen())
            {
                drawing.DrawRectangle(new SolidColorBrush(i == 1 ? Color.FromRgb(15, 90, 100) : i == 2 ? Color.FromRgb(45, 55, 110) : Color.FromRgb(110, 45, 75)), null, new Rect(0, 0, 1280, 720));
                var text = new FormattedText($"FilePlayer\nDemo image {i}\nAuto by default. Manual when you need it.", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 48, Brushes.White, 1);
                drawing.DrawText(text, new Point(90, 210));
            }
            var bitmap = new RenderTargetBitmap(1280, 720, 96, 96, PixelFormats.Pbgra32); bitmap.Render(visual);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream = File.Create(Path.Combine(folder, $"Demo-{i}.png")); encoder.Save(stream);
        }
        await ImportAsync(Directory.GetFiles(folder, "*.png"), true);
        Report("Three demo images loaded. Press Play to try the presentation.");
    });
}




