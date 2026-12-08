using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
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
            try { await Run(args[0], args[1], args.Contains("--powerpoint", StringComparer.OrdinalIgnoreCase)); }
            catch (Exception ex) { Console.WriteLine("FAIL: " + ex); result = 1; }
            finally { dispatcher.BeginInvokeShutdown(DispatcherPriority.Background); }
        });
        Dispatcher.Run();
        return result;
    }

    private static async Task Run(string folder, string output, bool testPowerPoint)
    {
        Directory.CreateDirectory(output);
        var files = Directory.EnumerateFiles(folder).OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase).ToArray();
        if (files.Length == 0) throw new InvalidDataException("No test-only files were found.");
        foreach (var path in files)
        {
            var name = Path.GetFileName(path);
            var extension = Path.GetExtension(path);
            var recognised = MediaFiles.Supports(path);
            if (ImageFiles.Supports(path))
            {
                try
                {
                    using var stream = File.OpenRead(path);
                    var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                    var frame = decoder.Frames[0];
                    Console.WriteLine($"PASS IMAGE {name}: recognised={recognised}; frames={decoder.Frames.Count}; first-frame={frame.PixelWidth}x{frame.PixelHeight}; extension={extension}");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"FAIL IMAGE {name}: recognised={recognised}; extension={extension}; {ex.GetType().Name}: {ex.Message}");
                }
                continue;
            }
            if (MediaFiles.IsMedia(path))
            {
                try
                {
                    using var session = await MediaSession.OpenAsync(path, CancellationToken.None);
                    session.Muted = true;
                    session.Play();
                    var deadline = DateTime.UtcNow.AddSeconds(10);
                    while (session.PositionSeconds < .2 && DateTime.UtcNow < deadline) await Task.Delay(100);
                    if (session.PositionSeconds < .2) throw new InvalidDataException("Playback position did not advance within 10 seconds.");
                    session.Pause();
                    var paused = session.PositionSeconds;
                    await Task.Delay(350);
                    if (Math.Abs(paused - session.PositionSeconds) > .2) throw new InvalidDataException("Playback advanced after pause.");
                    Console.WriteLine($"PASS MEDIA {name}: recognised={recognised}; duration={session.DurationSeconds:0.###}s; opened, played and paused at {paused:0.###}s; video-frame={session.Frame != null}; extension={extension}");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"FAIL MEDIA {name}: recognised={recognised}; extension={extension}; {ex.GetType().Name}: {ex.Message}");
                }
                continue;
            }
            if (MediaFiles.IsPowerPoint(path))
            {
                if (!testPowerPoint)
                {
                    Console.WriteLine($"INFO POWERPOINT {name}: recognised={recognised}; deferred to the focus-sensitive PowerPoint and hotkey test; extension={extension}");
                    continue;
                }
                var original = File.ReadAllBytes(path);
                try
                {
                    using var session = PowerPointSession.Open(path, CancellationToken.None);
                    session.Position(new System.Drawing.Rectangle(100, 100, 960, 600), AudienceMode.ActualSize);
                    if (session.PageCount < 1) throw new InvalidDataException("The show has no slides.");
                    var initial = session.PageIndex;
                    if (session.PageCount > 1 && (!await session.MoveAsync(1, CancellationToken.None) || session.PageIndex == initial)) throw new InvalidDataException("The show did not advance to the next slide.");
                    Console.WriteLine($"PASS POWERPOINT {name}: recognised={recognised}; slides={session.PageCount}; read-only show opened and navigated; extension={extension}");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"FAIL POWERPOINT {name}: recognised={recognised}; extension={extension}; {ex.GetType().Name}: {ex.Message}");
                }
                if (!original.SequenceEqual(File.ReadAllBytes(path))) Console.WriteLine($"FAIL POWERPOINT {name}: source bytes changed during playback.");
                else Console.WriteLine($"PASS POWERPOINT {name}: source bytes remain unchanged after close.");
                continue;
            }
            Console.WriteLine($"FAIL TYPE {name}: recognised={recognised}; extension={extension}; MFSP has no matching adapter.");
        }
    }
}
