using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using MFSP.Core;

namespace MFSP.App;

public sealed class WebCache : IDisposable
{
    private sealed class Entry(WebSession session)
    {
        public WebSession Session = session;
        public bool Busy;
        public long Used;
        public Task Parked = Task.CompletedTask;
    }
    private readonly Dictionary<string, Entry> pages = new();
    private readonly SemaphoreSlim gate = new(1);
    private bool disposed;
    private long clock;
    private readonly HashSet<string> protectedKeys = new(StringComparer.OrdinalIgnoreCase);
    public void Protect(IEnumerable<string> paths) { protectedKeys.Clear(); foreach(var path in paths) { try { protectedKeys.Add(MediaFiles.IsUrl(path)?path:FrameCache.Key(path)); } catch(System.IO.IOException) { } } }
    private KeyValuePair<string,Entry> Victim() => pages.Where(p=>!p.Value.Busy).OrderBy(p=>protectedKeys.Contains(p.Key)).ThenBy(p=>p.Value.Used).FirstOrDefault();
    public int Count => pages.Count;
    public async Task<IVisualSession> AcquireAsync(string path, Action<WebFrame> attach, Func<bool> interact, Action<int, bool> keyAction, CancellationToken token, Func<int, bool>? acceptsKey = null)
    {
        await gate.WaitAsync(token);
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            var key = MediaFiles.IsUrl(path) ? path : FrameCache.Key(path);
            if (!pages.TryGetValue(key, out var entry))
            {
                while (pages.Count >= MemoryPolicy.WebCapacity)
                {
                    var victim = Victim();
                    if (victim.Value == null) throw new InvalidOperationException("All cached pages are in use.");
                    pages.Remove(victim.Key); victim.Value.Session.Dispose();
                }
                var session = await WebSession.OpenAsync(path, attach, interact, keyAction, token, acceptsKey);
                if (disposed || token.IsCancellationRequested) { session.Dispose(); token.ThrowIfCancellationRequested(); throw new ObjectDisposedException(nameof(WebCache)); }
                pages[key] = entry = new Entry(session);
            }
            if (entry.Busy) throw new InvalidOperationException("Web page is already in use.");
            await entry.Parked;
            token.ThrowIfCancellationRequested();
            ObjectDisposedException.ThrowIf(disposed, this);
            var frame = (WebFrame)entry.Session.Frame;
            // Reattach to a live, measured host before resuming the browser compositor.
            attach(frame);
            frame.Browser.Visibility = Visibility.Visible;
            frame.Browser.UpdateLayout();
            frame.Browser.CoreWebView2.Resume();
            frame.Browser.CoreWebView2.IsMuted = false;
            frame.Zoom.Schedule();
            entry.Busy = true; entry.Used = ++clock;
            return new Lease(entry.Session.Frame, () => Release(entry));
        }
        finally { gate.Release(); }
    }
    private void Release(Entry entry)
    {
        if (disposed) return;
        entry.Busy = false; entry.Used = ++clock;
        if (((WebFrame)entry.Session.Frame).Failure != null)
        {
            var key = pages.FirstOrDefault(p => ReferenceEquals(p.Value, entry)).Key;
            if (key != null) pages.Remove(key);
            entry.Session.Dispose(); return;
        }
        entry.Parked = ParkAsync((WebFrame)entry.Session.Frame);
    }
    private static async Task ParkAsync(WebFrame frame)
    {
        try
        {
            frame.Browser.CoreWebView2.IsMuted = true;
            frame.Browser.Visibility = Visibility.Hidden;
            if (frame.Browser.Parent is ContentControl host) host.Content = null;
            await frame.Browser.CoreWebView2.ExecuteScriptAsync("document.querySelectorAll('video,audio').forEach(m=>m.pause())").WaitAsync(TimeSpan.FromSeconds(2));
            // Keep retained pages awake: suspension across HWND reattachment can leave a blank surface.
            // Memory pressure is handled by eviction, not asynchronous compositor suspension.
        }
        catch (Exception) { /* Eviction or browser shutdown may race an asynchronous suspension. */ }
    }
    public void Dispose()
    {
        disposed = true;
        foreach (var entry in pages.Values) entry.Session.Dispose();
        pages.Clear();
    }
    public void TrimPressure()
    {
        if (!MemoryPolicy.UnderPressure) return;
        var victim = pages.Where(p => !p.Value.Busy && p.Value.Parked.IsCompleted).MinBy(p => p.Value.Used);
        if (victim.Value != null) { pages.Remove(victim.Key); victim.Value.Session.Dispose(); }
    }
    private sealed class Lease(object frame, Action release) : IVisualSession, IPlaybackHealth
    {
        private Action? returnPage = release;
        public object Frame => frame;
        public string? Failure => (frame as WebFrame)?.Failure;
        public void Dispose() { var action = returnPage; returnPage = null; action?.Invoke(); }
    }
}
