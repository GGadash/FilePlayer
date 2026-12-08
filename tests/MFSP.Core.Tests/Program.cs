using MFSP.Core;

try
{
if (args.Contains("--verify-failure-reporting")) throw new InvalidOperationException("Intentional test-runner failure check.");
var passed = 0;
void Check(bool condition, string name) { if (!condition) throw new Exception("FAIL: " + name); Console.WriteLine("PASS: " + name); passed++; }
Check(FixedShortcuts.Resolve(0x46, true, true, false) == FixedCommand.NextFile && FixedShortcuts.Resolve(0x27, true, true, false) == FixedCommand.NextFile, "Forward letter and arrow alternatives");
Check(FixedShortcuts.Resolve(0x42, true, true, false) == FixedCommand.PreviousFile && FixedShortcuts.Resolve(0x25, true, true, false) == FixedCommand.PreviousFile, "Backward letter and arrow alternatives");
Check(FixedShortcuts.Resolve(0x49, true, true, true) == FixedCommand.ToggleWebInteraction && FixedShortcuts.Resolve(0x49, true, true, false) == null, "Interaction toggle avoids Ctrl Shift I");
Check(FixedShortcuts.Resolve(0x4d, true, true, true) == FixedCommand.PlaybackMenu && FixedShortcuts.Resolve(0x46, false, true, false) == null, "Menu combination and modifier requirements");
Check(WebZoom.Factor(WebZoomMode.FitWindow, 800, 600, 1600, 1800) == 1.0 / 3, "Web fit window fits both dimensions");
Check(WebZoom.Factor(WebZoomMode.FitWidth, 800, 600, 1600, 1800) == .5 && WebZoom.Factor(WebZoomMode.FitHeight, 800, 600, 1600, 1800) == 1.0 / 3, "Independent width and height fitting");
Check(WebZoom.Factor(WebZoomMode.ActualSize, 800, 600, 1600, 1800) == 1 && WebZoom.Factor(WebZoomMode.FitWindow, 800, 600, 1600, 100000) == .25, "100 percent and browser minimum zoom");
for (int digit = 0; digit <= 4; digit++) Check(FixedShortcuts.Resolve(0x30 + digit, true, true, true) == (FixedCommand)((int)FixedCommand.WebZoomCycle + digit) && FixedShortcuts.Resolve(0x60 + digit, true, true, true) == (FixedCommand)((int)FixedCommand.WebZoomCycle + digit), "Web zoom shortcut " + digit + " and numeric keypad alias");
var one = new PlaylistItem { Path = "one.png", Seconds = 2 };
var two = new PlaylistItem { Path = "two.png", Seconds = 3 };
var loads = 0;
var player = new PlaybackController((item, ct) => { loads++; return Task.FromResult<object>(item.Path); });
await player.PlayAsync([one, two]);
Check(player.Automatic && player.Index == 0, "Auto is default");
Check(player.Repeat, "Loop all files is enabled by default");
player.Repeat = false;
await player.PlayAsync([two]);
Check(loads == 1 && player.Count == 2, "Repeated Play does not start another session");
await player.TickAsync(0.5); player.Pause(); await player.TickAsync(10);
Check(player.RemainingSeconds == 1.5, "Pause freezes remaining duration");
player.Resume(); await player.TickAsync(1.5);
Check(player.Index == 1, "Timer advances when duration completes");
player.SetAutomatic(false); await player.TickAsync(100);
Check(player.Index == 1 && player.RemainingSeconds == 3, "Manual mode disables automatic advance");
player.SetAutomatic(true); await player.TickAsync(3);
Check(player.State == PlaybackState.Completed, "Nonrepeating playlist completes");
player.Repeat = true; await player.PlayAsync([one, two]); await player.TickAsync(2); await player.TickAsync(3);
Check(player.Index == 0, "Repeat wraps to first item");
player.Stop(); Check(player.State == PlaybackState.Idle && player.Current is null, "Stop clears session");

var late = new TaskCompletionSource<object>();
var staleFrames = 0;
var pending = new PlaybackController((item, ct) => late.Task);
pending.FrameChanged += value => { if (value != null) staleFrames++; };
var task = pending.PlayAsync([one]); pending.Stop(); late.SetResult("late"); await task;
Check(staleFrames == 0 && pending.State == PlaybackState.Idle, "Stop while loading rejects stale frames");

var errors = 0;
var broken = new PlaybackController((item, ct) => { errors++; throw new IOException("missing"); }) { Repeat = true };
await broken.PlayAsync([one, two]);
Check(errors == 2 && broken.State == PlaybackState.Error, "All-failed repeat loop is bounded");
var skip = new PlaybackController((item, ct) => item == one ? throw new IOException("missing") : Task.FromResult<object>(item.Path));
await skip.PlayAsync([one, two]); Check(skip.Index == 1 && skip.State == PlaybackState.Playing, "Failed item skips to next playable item");
var notices = 0;
var skipWithNotice = new PlaybackController((item, ct) => item == one ? throw new IOException("missing") : Task.FromResult<object>(item.Path))
{
    FailureNoticeAsync = (item, error, token) => { notices++; return Task.CompletedTask; }
};
await skipWithNotice.PlayAsync([one, two]);
Check(notices == 1 && skipWithNotice.Index == 1 && skipWithNotice.State == PlaybackState.Playing, "Load failure notifies once before continuing");
var noticeStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
var loadsBeforeStop = 0;
var stopDuringNotice = new PlaybackController((item, ct) =>
{
    loadsBeforeStop++;
    if (item == one) throw new IOException("missing");
    return Task.FromResult<object>(item.Path);
})
{
    FailureNoticeAsync = async (item, error, token) =>
    {
        noticeStarted.TrySetResult();
        await Task.Delay(Timeout.InfiniteTimeSpan, token);
    }
};
var stoppingPlay = stopDuringNotice.PlayAsync([one, two]);
await noticeStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));
stopDuringNotice.Stop();
await stoppingPlay;
Check(stopDuringNotice.State == PlaybackState.Idle && loadsBeforeStop == 1, "Stop cancels a failure notice without loading the next file");

var file = Path.Combine(Path.GetTempPath(), "mfsp-test-" + Guid.NewGuid() + ".json");
try
{
    await PlaylistStore.SaveAsync(file, new Playlist { Items = [one, two] });
    var restored = await PlaylistStore.LoadAsync(file);
    Check(restored.Items.Select(i => i.Id).SequenceEqual(new[] { one.Id, two.Id }) && restored.Items[1].Seconds == 3, "Playlist roundtrip preserves IDs, order and durations");
    try { PlaylistStore.Validate(new Playlist { Version = 99 }); throw new Exception("Accepted unsupported version"); } catch (InvalidDataException) { Check(true, "Reject unsupported playlist version"); }
    try { PlaylistStore.Validate(new Playlist { Items = [one with { Seconds = double.NaN }] }); throw new Exception("Accepted NaN"); } catch (InvalidDataException) { Check(true, "Reject invalid duration"); }
    try { PlaylistStore.Validate(new Playlist { Items = [one, one] }); throw new Exception("Accepted duplicate IDs"); } catch (InvalidDataException) { Check(true, "Reject duplicate entry IDs"); }
}
finally { if (File.Exists(file)) File.Delete(file); }
var selectionPlayer = new PlaybackController((item, token) => Task.FromResult<object>(item.Path));
await selectionPlayer.PlayAsync([one with { Enabled = false }, two]);
Check(selectionPlayer.Index == 1, "Disabled entries are skipped at startup");
await selectionPlayer.AdvanceAsync(-1);
Check(selectionPlayer.Index == 1 && selectionPlayer.Automatic, "Backward navigation skips disabled entries and preserves Auto");
await selectionPlayer.UpdateEnabledAsync([one, two]);
await selectionPlayer.AdvanceAsync(1);
Check(selectionPlayer.Index == 0, "Reenabled entries return to the active loop");
selectionPlayer.SetAutomatic(false); await selectionPlayer.StepAsync(1);
Check(!selectionPlayer.Automatic, "Forward navigation preserves Manual");
await selectionPlayer.UpdateEnabledAsync([one with { Enabled = false }, two with { Enabled = false }]);
Check(selectionPlayer.State == PlaybackState.Idle, "Deselect all stops playback without deleting entries");
selectionPlayer.Stop(); await selectionPlayer.PlayAsync([one with { Enabled = false }]);
Check(selectionPlayer.State == PlaybackState.Idle, "All-disabled playlist does not start");
var jsonDisabled = System.Text.Json.JsonSerializer.Deserialize<PlaylistItem>("{\"Path\":\"test.jpg\",\"Enabled\":false}")!;
Check(!jsonDisabled.Enabled && System.Text.Json.JsonSerializer.Deserialize<PlaylistItem>("{\"Path\":\"old.jpg\"}")!.Enabled, "Enabled flag roundtrip and old playlist default");
Check(MediaFiles.Supports("show.ppsx") && MediaFiles.Supports("show.pps"), "Modern and legacy PowerPoint Show files supported");
Check(DisplaySelection.ForPreset(3, 0, 5).SequenceEqual(new[] { 0, 1, 2 }), "Default extended preset includes primary and all displays");

FakeMedia? activeMedia = null;
var audio = new PlaylistItem { Path = "audio.m4a", Seconds = 2 };
var mediaController = new PlaybackController((item, token) => Task.FromResult<object>(MediaFiles.IsMedia(item.Path) ? activeMedia = new FakeMedia() : item.Path));
await mediaController.PlayAsync([audio, one]);
var firstMedia = activeMedia!;
Check(firstMedia.PlayCount == 1, "Accepted media starts once");
await mediaController.TickAsync(100);
Check(mediaController.Index == 0, "Full-length media waits for completion instead of image timer");
mediaController.Pause(); Check(firstMedia.PauseCount == 1, "Pause reaches the media adapter");
mediaController.Resume(); Check(firstMedia.PlayCount == 2, "Resume reaches the media adapter");
mediaController.Volume = 0.4; mediaController.Muted = true;
Check(firstMedia.Volume == 0.4 && firstMedia.Muted, "Volume and mute reach the active decoder");
mediaController.SetAutomatic(false); firstMedia.Finish(); await mediaController.TickAsync(1);
Check(mediaController.Index == 0, "Finished media waits for navigation in Manual");
mediaController.SetAutomatic(true); await mediaController.TickAsync(0.1);
Check(mediaController.Index == 1 && firstMedia.Disposed, "Returning to Auto advances finished media and releases decoder");
mediaController.Stop();
await mediaController.PlayAsync([audio with { PlayUntilEnd = false }, one]);
activeMedia!.PositionSeconds = 2;
await mediaController.TickAsync(0.1);
Check(mediaController.Index == 1, "Media duration cap advances to next item");
mediaController.Stop(); await mediaController.PlayAsync([audio, one]);
var abandoned = activeMedia!; await mediaController.AdvanceAsync(1); abandoned.Finish();
mediaController.SetAutomatic(true); await mediaController.TickAsync(0.1);
Check(mediaController.Index == 1 && mediaController.RemainingSeconds > 0, "Late completion from old media cannot advance new resource");
mediaController.Stop(); await mediaController.PlayAsync([audio, one]);
mediaController.Seek(999);
Check(activeMedia!.PositionSeconds == 20, "Seek is clamped to duration");
mediaController.Stop(); Check(activeMedia.Disposed, "Stop releases media resources");

var backward = new PlaybackController((item, token) => Task.FromResult<object>(item.Path));
await backward.PlayAsync([one, two]); await backward.AdvanceAsync(-1);
Check(backward.Index == 1, "Left at first item wraps when loop is enabled");
var document = new FakeDocument();
var docController = new PlaybackController((item, token) => Task.FromResult<object>(item.Path.EndsWith(".pdf") ? document : item.Path));
await docController.PlayAsync([new PlaylistItem { Path = "document.pdf", Seconds = 1 }, one]);
await docController.TickAsync(1);
Check(docController.Index == 0 && document.PageIndex == 1, "PDF timer advances page before playlist item");
await docController.StepAsync(-1);
Check(document.PageIndex == 0 && docController.Automatic, "Document navigation preserves Auto");
docController.SetAutomatic(true); await docController.TickAsync(1); await docController.TickAsync(1);
Check(docController.Index == 1 && document.Disposed, "Final PDF page advances playlist and releases document");
var webFile = Path.Combine(Path.GetTempPath(), "mfsp-url-" + Guid.NewGuid() + ".json");
try
{
    await PlaylistStore.SaveAsync(webFile, new Playlist { Items = [new PlaylistItem { Path = "https://example.com/a", Seconds = 20 }] });
    Check((await PlaylistStore.LoadAsync(webFile)).Items[0].Path == "https://example.com/a", "Playlist URLs survive save and reload without local path conversion");
}
finally { if (File.Exists(webFile)) File.Delete(webFile); }
var relocationRoot = Path.Combine(Path.GetTempPath(), "mfsp-relocate-" + Guid.NewGuid());
try
{
    var original = Path.Combine(relocationRoot, "original");
    var moved = Path.Combine(relocationRoot, "moved");
    Directory.CreateDirectory(Path.Combine(original, "Media"));
    await File.WriteAllTextAsync(Path.Combine(original, "Media", "sample.jpg"), "test");
    await PlaylistStore.SaveAsync(Path.Combine(original, "demo.json"), new Playlist { Items = [new PlaylistItem { Path = Path.Combine(original, "Media", "sample.jpg") }] });
    Directory.Move(original, moved);
    var relocated = await PlaylistStore.LoadAsync(Path.Combine(moved, "demo.json"));
    Check(File.Exists(relocated.Items[0].Path) && relocated.Items[0].Path.StartsWith(moved), "Saved relative media paths survive moving the playlist folder");
}
finally { if (Directory.Exists(relocationRoot)) Directory.Delete(relocationRoot, true); }
Check(MediaFiles.NormalizeLocation("https://example.com/a?q=1", AppContext.BaseDirectory) == "https://example.com/a?q=1", "HTTP URLs remain web locations");
Check(MediaFiles.NormalizeLocation("file:///C:/Demo/hello%20world.html", AppContext.BaseDirectory) == @"C:\Demo\hello world.html", "Browser file URLs decode into Windows paths");
Check(MediaFiles.NormalizeLocation("\"C:\\Demo\\sample.pdf\"", AppContext.BaseDirectory) == @"C:\Demo\sample.pdf", "Quoted Windows paths normalize");
Check(MediaFiles.IsWeb("C:/Demo/page.xhtml"), "XHTML uses web playback");
Check(DisplaySelection.ForPreset(3, 1, 0).SequenceEqual(new[] { 0, 1, 2 }), "Duplicate includes all three displays");
Check(DisplaySelection.ForPreset(3, 1, 1).SequenceEqual(new[] { 0 }), "Secondary preset respects a primary that is not display one");
Check(DisplaySelection.ForPreset(3, 1, 2).SequenceEqual(new[] { 0, 2 }), "Extended preset excludes the Windows primary");
Check(DisplaySelection.ForPreset(3, 1, 4).SequenceEqual(new[] { 1 }), "Primary-only preset selects the Windows primary");
Check(DisplaySelection.ForPreset(1, 0, 2).SequenceEqual(new[] { 0 }), "Single-display fallback stays usable");

var orderedItems = new[] {
    new PlaylistItem { Path = "B/z.png", AddedOrder = 1, Zoom = WebZoomMode.Custom, ZoomPercent = 175 },
    new PlaylistItem { Path = "A/b.pdf", AddedOrder = 2 },
    new PlaylistItem { Path = "A/a.pdf", AddedOrder = 3 },
    new PlaylistItem { Path = "B/a.png", AddedOrder = 4 }
};
Check(PlaylistOrder.Sort(orderedItems.Reverse(), 4, 0, false).SequenceEqual(orderedItems), "Order added survives rearrangement");
Check(PlaylistOrder.Sort(orderedItems, 0, 2, false).Select(i => i.Path).SequenceEqual(new[] { "A/a.pdf", "A/b.pdf", "B/a.png", "B/z.png" }), "Folder grouping sorts within groups");
Check(PlaylistOrder.Sort(orderedItems, 0, 1, true).Select(i => i.Name).SequenceEqual(new[] { "z.png", "a.png", "b.pdf", "a.pdf" }), "Type grouping keeps groups stable and reverses within each group");
var selectedIds = orderedItems.Skip(1).Take(2).Select(i => i.Id).ToHashSet();
Check(PlaylistOrder.Move(orderedItems, selectedIds, -1).Select(i => i.AddedOrder).SequenceEqual(new long[] { 2, 3, 1, 4 }), "Move multiple selected rows up preserving order");
Check(PlaylistOrder.Move(orderedItems, selectedIds, 1).Select(i => i.AddedOrder).SequenceEqual(new long[] { 1, 4, 2, 3 }), "Move multiple selected rows down preserving order");
Check(PlaylistOrder.Drop(orderedItems, selectedIds, null).Select(i => i.AddedOrder).SequenceEqual(new long[] { 1, 4, 2, 3 }), "Drag selected group to end");
Check(PlaylistOrder.Drop(orderedItems, selectedIds, orderedItems[1].Id).SequenceEqual(orderedItems), "Drop onto own selection leaves order intact");
Check(MediaFiles.Supports("sample.docx") && MediaFiles.Supports("sample.XLSX"), "Word and Excel discovery");
Check(new PlaylistItem { Path = "sample.docx" }.Kind == "Word document" && !new PlaylistItem { Path = "sample.xlsx" }.SupportsZoom, "Office kind and native zoom capability");
Check(TextFiles.Candidates.Contains(".tex") && !TextFiles.Supports("sample.tex"), "LaTeX source is optional and unchecked");
var renderedMarkdown = MarkdownFiles.Html(Path.GetFullPath("sample.md"), "# Title\n\n|A|B|\n|-|-|\n|1|2|\n\n```cs\nvar x = 1;\n```\n\n<script>alert(1)</script>\n\n![sample](image.png)");
Check(renderedMarkdown.Contains("<h1") && renderedMarkdown.Contains("<table>") && renderedMarkdown.Contains("<pre><code"), "Markdown headings tables and fenced code");
Check(renderedMarkdown.Contains("script-src 'none'") && renderedMarkdown.Contains("<base href=") && renderedMarkdown.Contains("src=\"image.png\""), "Markdown blocks scripts by CSP and resolves relative images");
Check(MediaFiles.Supports("notes.MD") && new PlaylistItem { Path = "notes.markdown" }.Kind == "Markdown", "Markdown discovery and playlist classification");
Check(TextFiles.Supports("notes.TXT") && TextFiles.Supports("notes.text") && !TextFiles.Supports("notes.csv"), "Text defaults and case-insensitive extensions");
Check(TextFiles.Normalize(" CSV ") == ".csv", "Normalise custom text extension");
try { TextFiles.Normalize("png"); Check(false, "Reject dedicated text extension"); } catch (InvalidDataException) { Check(true, "Reject dedicated text extension"); }
try { TextFiles.Normalize("../bad"); Check(false, "Reject text path extension"); } catch (InvalidDataException) { Check(true, "Reject text path extension"); }
TextFiles.Configure(new[] { ".csv", ".txt" });
Check(MediaFiles.Supports("data.csv") && !MediaFiles.Supports("notes.text"), "Enabled text extensions control file discovery");
Check(TextFiles.Html("<title>", "<script>alert(1)</script>").Contains("&lt;script&gt;") && !TextFiles.Html("x", "<script>").Contains("<script>"), "Plain text HTML is escaped");
TextFiles.Configure(new[] { ".txt", ".text" });
Check(PlaylistStore.SuggestedFileName(new DateTime(2026,11,27,10,58,0)) == "FilePlayer_Playlist_2026-11-27_10h58.mfsp.json", "Timestamped FilePlayer playlist filename");
var featureRoot = Path.Combine(Path.GetTempPath(), "MFSP-features-" + Guid.NewGuid());
Directory.CreateDirectory(Path.Combine(featureRoot, "child"));
try
{
    File.WriteAllText(Path.Combine(featureRoot, "a.png"), "sample");
    File.WriteAllText(Path.Combine(featureRoot, "ignore.bin"), "unsupported");
    File.WriteAllText(Path.Combine(featureRoot, "notes.txt"), "<script>plain text</script>");
    File.WriteAllText(Path.Combine(featureRoot, "child", "b.pdf"), "sample");
    var scan = FolderImport.Scan([featureRoot], true);
    Check(scan.Supported.Length == 3 && scan.Unsupported == 1, "Recursive folder import includes text and filters unsupported files");
    Check(FolderImport.Scan([featureRoot], false).Supported.Length == 2, "Nonrecursive import stays in selected folder");
    Check(await TextFiles.ReadAsync(Path.Combine(featureRoot, "notes.txt"), CancellationToken.None) == "<script>plain text</script>", "Read plain UTF-8 text unchanged");
    File.WriteAllText(Path.Combine(featureRoot, "binary.txt"), "bad\0data");
    try { await TextFiles.ReadAsync(Path.Combine(featureRoot, "binary.txt"), CancellationToken.None); Check(false, "Reject binary text"); } catch (InvalidDataException) { Check(true, "Reject binary text"); }
    var featureFile = Path.Combine(featureRoot, "playlist.mfsp.json");
    await PlaylistStore.SaveAsync(featureFile, new Playlist { Items = orderedItems.ToList() });
    var restored = await PlaylistStore.LoadAsync(featureFile);
    Check(restored.Items[0].AddedOrder == 1 && restored.Items[0].Zoom == WebZoomMode.Custom && restored.Items[0].ZoomPercent == 175 && restored.Items[1].Zoom == null, "Playlist zoom overrides, type default and added order roundtrip");
    try { PlaylistStore.Validate(new Playlist { Items = [orderedItems[0] with { ZoomPercent = double.NaN }] }); throw new Exception("Invalid zoom accepted"); } catch (InvalidDataException) { Check(true, "Reject invalid custom zoom"); }
}
finally { Directory.Delete(featureRoot, true); }
var failureSession = new FaultyVisual();
var resilient = new PlaybackController((i, _) => Task.FromResult<object>(i.Id == one.Id ? failureSession : "good"));
await resilient.PlayAsync([one, two]); resilient.SetAutomatic(false); failureSession.Failure = "renderer crashed";
await resilient.TickAsync(.1);
Check(resilient.Index == 1 && !resilient.Automatic && failureSession.Disposed, "Renderer failure skips next in Manual and tolerates cleanup failure");
await resilient.AdvanceAsync(1);
Check(resilient.Index == 1, "Failed file is quarantined for the playback run");
await resilient.FailCurrentAsync("second failed");
Check(resilient.State == PlaybackState.Error, "All runtime-failed files stop safely without retry loop");
var pendingResource = new TaskCompletionSource<object>();
var timeoutPlayer = new PlaybackController((i, _) => i.Id == one.Id ? pendingResource.Task : Task.FromResult<object>("good")) { LoadTimeout = TimeSpan.FromMilliseconds(20) };
await timeoutPlayer.PlayAsync([one, two]);
Check(timeoutPlayer.Index == 1 && timeoutPlayer.State == PlaybackState.Playing, "Hung asynchronous load times out and advances");
var lateResource = new FaultyVisual { ThrowOnDispose = false }; pendingResource.SetResult(lateResource); await Task.Delay(30);
Check(lateResource.Disposed, "Late timed-out resource is released");
await timeoutPlayer.UpdateEnabledAsync([]);
Check(timeoutPlayer.State == PlaybackState.Idle, "Removing all active rows stops playback");
Console.WriteLine($"{passed} checks passed.");

}
catch (Exception ex)
{
    Console.Error.WriteLine(ex);
    Environment.ExitCode = 1;
}

sealed class FakeDocument : IDocumentSession
{
    public int PageIndex { get; private set; }
    public int PageCount => 2;
    public object Frame => "page " + PageIndex;
    public bool Disposed { get; private set; }
    public Task<bool> MoveAsync(int direction, CancellationToken cancellation)
    {
        var target = PageIndex + Math.Sign(direction);
        if (target < 0 || target >= PageCount) return Task.FromResult(false);
        PageIndex = target; return Task.FromResult(true);
    }
    public void Dispose() => Disposed = true;
}

sealed class FakeMedia : IMediaSession
{
    public object Frame => "media frame";
    public double? DurationSeconds => 20;
    public double PositionSeconds { get; set; }
    public double Volume { get; set; }
    public bool Muted { get; set; }
    public event Action? Ended;
    public event Action<string>? Failed { add { } remove { } }
    public int PlayCount { get; private set; }
    public int PauseCount { get; private set; }
    public bool Disposed { get; private set; }
    public void Play() => PlayCount++;
    public void Pause() => PauseCount++;
    public void Finish() => Ended?.Invoke();
    public void Dispose() => Disposed = true;
}

sealed class FaultyVisual : IVisualSession, IPlaybackHealth
{
    public object Frame => "frame";
    public string? Failure { get; set; }
    public bool Disposed { get; private set; }
    public bool ThrowOnDispose { get; set; } = true;
    public void Dispose() { Disposed = true; if (ThrowOnDispose) throw new InvalidOperationException("cleanup failed"); }
}
