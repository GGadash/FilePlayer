namespace MFSP.Core;

public enum PlaybackState { Idle, Loading, Playing, Paused, Completed, Error }

// Call commands on one synchronization context. Loaders return detached frames and
// must never mutate the presentation window; only accepted generations are rendered.
public sealed class PlaybackController(Func<PlaylistItem, CancellationToken, Task<object>> load)
{
    private CancellationTokenSource? cancellation;
    private long generation;
    private PlaylistItem[] items = [];
    private IMediaSession? media;
    private IVisualSession? visual;
    public IDocumentSession? Document => visual as IDocumentSession;
    private bool mediaEnded;
    private int runtimeFailures;
    private bool runtimeFailed;
    private readonly HashSet<Guid> failedItems = new();
    public TimeSpan LoadTimeout { get; set; } = TimeSpan.FromSeconds(45);
    private double volume = 0.7;
    private bool muted;
    public PlaybackState State { get; private set; } = PlaybackState.Idle;
    public bool Automatic { get; private set; } = true;
    public bool Repeat { get; set; } = true;
    public IMediaSession? Media => media;
    public double Volume { get => volume; set { volume = Math.Clamp(value, 0, 1); if (media != null) media.Volume = volume; } }
    public bool Muted { get => muted; set { muted = value; if (media != null) media.Muted = value; } }
    public int Index { get; private set; } = -1;
    public int Count => items.Length;
    public double RemainingSeconds { get; private set; }
    public PlaylistItem? Current => Index >= 0 && Index < items.Length ? items[Index] : null;
    public PlaylistItem? Next => items.Skip(Index + 1).FirstOrDefault(i => i.Enabled && !failedItems.Contains(i.Id)) ?? (Repeat ? items.FirstOrDefault(i => i.Enabled && !failedItems.Contains(i.Id)) : null);
    public event Action? Changed;
    public event Action<object?>? FrameChanged;
    public event Action<string>? Problem;
    // The host may provide a cancellable audience-safe failure notice before the next item loads.
    public Func<PlaylistItem, string, CancellationToken, Task>? FailureNoticeAsync { get; set; }
    private void Notify() => Changed?.Invoke();

    public async Task PlayAsync(IEnumerable<PlaylistItem> playlist)
    {
        if (State is PlaybackState.Playing or PlaybackState.Paused or PlaybackState.Loading) return;
        items = playlist.ToArray();
        PlaylistStore.Validate(new Playlist { Items = items.ToList() });
        Automatic = true;
        runtimeFailures = 0; failedItems.Clear();
        Index = -1;
        if (!items.Any(i => i.Enabled)) { State = PlaybackState.Idle; Notify(); return; }
        await LoadAsync(0);
    }

    private async Task LoadAsync(int index)
    {
        cancellation?.Cancel();
        cancellation?.Dispose();
        cancellation = new();
        var token = cancellation.Token;
        var request = ++generation;
        ReleaseMedia();
        State = PlaybackState.Loading;
        FrameChanged?.Invoke(null);
        Notify();
        // Bounded traversal prevents an all-failed repeat playlist from spinning.
        for (var attempted = 0; attempted < items.Length; attempted++)
        {
            if (index >= items.Length)
            {
                if (!Repeat) { State = PlaybackState.Completed; Notify(); return; }
                index = 0;
            }
            Index = index;
            if (!items[index].Enabled || failedItems.Contains(items[index].Id)) { index++; continue; }
            Notify();
            try
            {
                using var attempt = CancellationTokenSource.CreateLinkedTokenSource(token);
                var loading = load(items[index], attempt.Token);
                object frame;
                try { frame = await loading.WaitAsync(LoadTimeout, token); }
                catch { attempt.Cancel(); _ = DisposeLateAsync(loading); throw; }
                if (request != generation || token.IsCancellationRequested) { (frame as IDisposable)?.Dispose(); return; }
                if (!items[index].Enabled) { (frame as IDisposable)?.Dispose(); index++; continue; }
                RemainingSeconds = items[index].Seconds;
                if (frame is IVisualSession visualSession) { visual = visualSession; frame = visualSession.Frame; }
                if (frame is IMediaSession session)
                {
                    media = session; mediaEnded = false;
                    session.Volume = volume; session.Muted = muted;
                    session.Ended += () => { if (request == generation) { mediaEnded = true; runtimeFailures = 0; Notify(); } };
                    session.Failed += message => { if (request == generation) { mediaEnded = true; runtimeFailed = true; runtimeFailures++; Problem?.Invoke(message); } };
                    if (items[index].PlayUntilEnd) RemainingSeconds = session.DurationSeconds ?? 0;
                    frame = session.Frame;
                }
                State = PlaybackState.Playing;
                FrameChanged?.Invoke(frame);
                media?.Play();
                Notify();
                return;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                if (request != generation) return;
                var failed = items[index];
                failedItems.Add(failed.Id); ReleaseMedia();
                Problem?.Invoke($"{failed.Name}: {ex.Message}");
                await NotifyFailureAsync(failed, ex.Message, token);
                if (request != generation || token.IsCancellationRequested) return;
                index++;
            }
        }
        State = PlaybackState.Error; FrameChanged?.Invoke(null);
        Problem?.Invoke("No playable resource was found in this pass. Playback stopped.");
        Notify();
    }

    public async Task TickAsync(double elapsedSeconds)
    {
        if (State is PlaybackState.Playing or PlaybackState.Paused && (runtimeFailed || visual is IPlaybackHealth { Failure: not null }))
        {
            var paused = State == PlaybackState.Paused;
            await FailCurrentAsync((visual as IPlaybackHealth)?.Failure ?? "Media playback failed.");
            if (paused) Pause();
            return;
        }
        if (State != PlaybackState.Playing) return;
        if (runtimeFailures >= items.Length)
        {
            ReleaseMedia(); State = PlaybackState.Error;
            Problem?.Invoke("Media failed repeatedly. Playback stopped."); Notify(); return;
        }
        if (media != null)
        {
            var end = Current!.PlayUntilEnd ? media.DurationSeconds : Current.Seconds;
            RemainingSeconds = Math.Max(0, (end ?? 0) - media.PositionSeconds);
            Notify();
            if (Automatic && (mediaEnded || (!Current.PlayUntilEnd && RemainingSeconds <= 0)))
            {
                if (!mediaEnded) runtimeFailures = 0;
                await AdvanceAsync(1, false);
            }
            return;
        }
        if (!Automatic) return;
        RemainingSeconds = Math.Max(0, RemainingSeconds - Math.Max(0, elapsedSeconds));
        Notify();
        if (RemainingSeconds == 0) await StepAsync(1, false);
    }

    public async Task StepAsync(int direction, bool enterManual = false)
    {
        if (Document is not { } document) { await AdvanceAsync(direction, enterManual); return; }
        if (State is not (PlaybackState.Playing or PlaybackState.Paused)) return;
        if (enterManual) Automatic = false;
        var request = generation;
        var token = cancellation!.Token;
        State = PlaybackState.Loading; Notify();
        try
        {
            var moved = await document.MoveAsync(direction, token);
            if (request != generation) return;
            if (!moved) { await AdvanceAsync(direction, enterManual); return; }
            RemainingSeconds = Current!.Seconds;
            State = PlaybackState.Playing;
            FrameChanged?.Invoke(document.Frame); Notify();
        }
        catch (OperationCanceledException) when (request != generation || token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (request != generation) return;
            await FailCurrentAsync(ex.Message);
        }
    }

    public async Task AdvanceAsync(int direction, bool enterManual = false)
    {
        if (State is PlaybackState.Idle or PlaybackState.Completed or PlaybackState.Error) return;
        if (enterManual) { Automatic = false; runtimeFailures = 0; }
        var target = Index + Math.Sign(direction);
        if (!items.Any(i => i.Enabled)) { Stop(); return; }
        for (var checkedItems = 0; checkedItems < items.Length; checkedItems++)
        {
            if (target < 0) target = Repeat ? items.Length - 1 : Array.FindIndex(items, i => i.Enabled);
            if (target >= items.Length) { if (Repeat) target = 0; else break; }
            if (items[target].Enabled && !failedItems.Contains(items[target].Id)) break;
            target += Math.Sign(direction);
        }
        if (target >= items.Length && !Repeat)
        {
            cancellation?.Cancel(); ++generation;
            ReleaseMedia();
            State = PlaybackState.Completed;
            RemainingSeconds = 0;
            FrameChanged?.Invoke(null);
            Notify();
            return;
        }
        await LoadAsync(target);
    }

    public async Task UpdateEnabledAsync(IEnumerable<PlaylistItem> edited)
    {
        var flags = edited.ToDictionary(i => i.Id, i => i.Enabled);
        items = items.Select(i => i with { Enabled = flags.TryGetValue(i.Id, out var enabled) && enabled }).ToArray();
        if (items.Length > 0 && !items.Any(i => i.Enabled)) { Stop(); return; }
        if (State is PlaybackState.Playing or PlaybackState.Paused)
        {
            if (!items.Any(i => i.Enabled)) { Stop(); return; }
            if (Current?.Enabled == false) await AdvanceAsync(1);
        }
        Notify();
    }

    public void SetAutomatic(bool automatic) { Automatic = automatic; Notify(); }
    public void Pause() { if (State == PlaybackState.Playing) { media?.Pause(); State = PlaybackState.Paused; Notify(); } }
    public void Resume() { if (State == PlaybackState.Paused) { if (!mediaEnded) media?.Play(); State = PlaybackState.Playing; Notify(); } }
    public void Seek(double seconds)
    {
        if (media?.DurationSeconds is not double duration || !double.IsFinite(seconds)) return;
        media.PositionSeconds = Math.Clamp(seconds, 0, duration);
        mediaEnded = false;
        if (State == PlaybackState.Playing) media.Play();
        Notify();
    }
    private static async Task DisposeLateAsync(Task<object> loading)
    {
        try { var resource = await loading; (resource as IDisposable)?.Dispose(); } catch { }
    }
    public async Task FailCurrentAsync(string message)
    {
        if (Current == null || State is PlaybackState.Idle or PlaybackState.Completed or PlaybackState.Error) return;
        var failed = Current;
        failedItems.Add(failed.Id); ReleaseMedia(); Problem?.Invoke($"Skipped {failed.Name}: {message}");
        var hasNextPlayableItem = items.Any(i => i.Enabled && !failedItems.Contains(i.Id));
        await NotifyFailureAsync(failed, message, cancellation?.Token ?? CancellationToken.None);
        if (cancellation?.IsCancellationRequested == true) return;
        if (!hasNextPlayableItem)
        {
            ReleaseMedia(); State = PlaybackState.Error; FrameChanged?.Invoke(null);
            Problem?.Invoke("All enabled files failed. Playback stopped safely; press Play to retry."); Notify(); return;
        }
        await AdvanceAsync(1);
    }
    private async Task NotifyFailureAsync(PlaylistItem item, string message, CancellationToken token)
    {
        if (FailureNoticeAsync == null) return;
        try { await FailureNoticeAsync(item, message, token); }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { Problem?.Invoke("Failure notice: " + ex.Message); }
    }
    private void ReleaseMedia()
    {
        var oldMedia = media; var oldVisual = visual;
        media = null; visual = null; mediaEnded = false; runtimeFailed = false;
        try { oldMedia?.Dispose(); } catch (Exception ex) { Problem?.Invoke("Media cleanup: " + ex.Message); }
        try { oldVisual?.Dispose(); } catch (Exception ex) { Problem?.Invoke("Display cleanup: " + ex.Message); }
    }
    public void Stop()
    {
        ++generation;
        ReleaseMedia();
        cancellation?.Cancel();
        cancellation?.Dispose(); cancellation = null;
        State = PlaybackState.Idle; Index = -1; RemainingSeconds = 0;
        FrameChanged?.Invoke(null); Notify();
    }
}
