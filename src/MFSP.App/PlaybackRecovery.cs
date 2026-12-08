using System;
using System.Threading.Tasks;
using System.Windows.Threading;
using MFSP.Core;

namespace MFSP.App;
public partial class MainWindow
{
    private bool ticking, recovering;
    private async Task SafePlaybackTickAsync()
    {
        if (ticking || recovering) return;
        ticking = true;
        try
        {
            RefreshKeyRoutes();
            var now = clock.Elapsed.TotalSeconds; var delta = now - lastTick; lastTick = now;
            await player.TickAsync(delta); await MirrorWebAsync();
            if (player.Document is INativeDocumentSession ppt && ppt.IsClosed && player.State != PlaybackState.Loading) await player.AdvanceAsync(1);
            if (now - lastMemoryCheck > 2) { lastMemoryCheck = now; FrameCache.TrimPressure(); webCache.TrimPressure(); PdfSession.TrimPressure(); if (MemoryPolicy.UnderPressure && player.Document is not PowerPointSession) PowerPointSession.ReleaseEngine(); }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { await RecoverPlaybackAsync(ex); }
        finally { ticking = false; }
    }
    private async Task RecoverPlaybackAsync(Exception error)
    {
        if (recovering) return;
        recovering = true;
        try { Report("Playback problem: " + error.Message); await player.FailCurrentAsync(error.Message); }
        catch (Exception ex) { try { player.Stop(); } catch { } Report("Playback stopped safely: " + ex.Message); }
        finally { recovering = false; }
    }
    private void RecoverUiException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        // Do not attempt to continue after process-corrupting/native or memory failures.
        if (e.Exception is OutOfMemoryException or AccessViolationException || recovering) return;
        e.Handled = true;
        var error = e.Exception;
        Dispatcher.BeginInvoke(async () => await RecoverPlaybackAsync(error));
    }
}
