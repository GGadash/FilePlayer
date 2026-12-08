using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows;
using System.Windows.Threading;
using MFSP.App;
using MFSP.Core;

internal static class Program
{
    private static int result;
    [STAThread]
    private static int Main(string[] args)
    {
        var dispatcher = Dispatcher.CurrentDispatcher;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
        dispatcher.InvokeAsync(async () =>
        {
            try { await Run(args[0], args[1]); }
            catch (Exception ex) { Console.WriteLine("FAIL: " + ex); result = 1; }
            finally { dispatcher.BeginInvokeShutdown(DispatcherPriority.Background); }
        });
        Dispatcher.Run();
        return result;
    }

    private static async Task Run(string folder, string output)
    {
        Directory.CreateDirectory(output);
        foreach (var name in new[] { "MP4.mp4", "M4A.m4a" })
        {
            using var session = await MediaSession.OpenAsync(Path.Combine(folder, name), CancellationToken.None);
            session.Muted = true; // Actual decoding test without playing sound into the user's room.
            Console.WriteLine($"OPEN {name}: duration={session.DurationSeconds:0.000}s");
            if (session.DurationSeconds is not double duration || duration <= 0) throw new Exception("No valid duration.");
            var finished = new TaskCompletionSource<bool>();
            session.Ended += () => finished.TrySetResult(true);
            session.Failed += message => finished.TrySetException(new Exception(message));
            session.Play();
            var playingDeadline = DateTime.UtcNow.AddSeconds(15);
            while (session.PositionSeconds < 0.2 && DateTime.UtcNow < playingDeadline) await Task.Delay(100);
            if (session.PositionSeconds < 0.2) throw new Exception("Playback position did not advance within 15 seconds.");
            session.Pause();
            await Task.Delay(200);
            var paused = session.PositionSeconds;
            await Task.Delay(400);
            if (Math.Abs(paused - session.PositionSeconds) > 0.2) throw new Exception("Position advanced while paused.");
            var visual = new DrawingVisual();
            using (var context = visual.RenderOpen()) context.DrawImage((ImageSource)session.Frame, new Rect(0, 0, 960, 540));
            var bitmap = new RenderTargetBitmap(960, 540, 96, 96, PixelFormats.Pbgra32); bitmap.Render(visual);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var stream = File.Create(Path.Combine(output, name + ".png"))) encoder.Save(stream);
            session.PositionSeconds = Math.Max(0, duration - 1);
            session.Play();
            await finished.Task.WaitAsync(TimeSpan.FromSeconds(15));
            Console.WriteLine($"PASS {name}: native open, play, pause, seek, resume, completion; rendered frame saved.");
        }
        var controller = new PlaybackController(async (item, token) => MediaFiles.IsMedia(item.Path)
            ? await MediaSession.OpenAsync(item.Path, token) : "test still image") { Muted = true };
        await controller.PlayAsync(new[] {
            new PlaylistItem { Path = Path.Combine(folder, "MP4.mp4") },
            new PlaylistItem { Path = Path.Combine(folder, "M4A.m4a") },
            new PlaylistItem { Path = "still.png", Seconds = 0.2 }
        });
        for (var index = 0; index < 2; index++)
        {
            if (controller.Index != index || controller.Media?.DurationSeconds is not double duration) throw new Exception("Wrong mixed-playlist resource.");
            controller.Seek(Math.Max(0, duration - 0.5));
            var deadline = DateTime.UtcNow.AddSeconds(15);
            while (controller.Index == index && DateTime.UtcNow < deadline) { await Task.Delay(50); await controller.TickAsync(0.05); }
            if (controller.Index != index + 1) throw new Exception("Mixed playlist failed to advance on native MediaEnded.");
        }
        await controller.TickAsync(0.3);
        if (controller.Index != 0 || controller.Media == null) throw new Exception("Mixed playlist did not loop to first video.");
        controller.Stop();
        Console.WriteLine("PASS mixed playlist: MP4 -> M4A -> still -> MP4 loop, native completion and cleanup.");
    }
}
