using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using MFSP.Core;

namespace MFSP.App;

/// <summary>One native decoder shared by the presenter preview and audience surface.</summary>
public sealed class MediaSession : IMediaSession
{
    private readonly MediaPlayer player = new();
    private readonly TaskCompletionSource<bool> ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool disposed;
    public object Frame { get; private set; } = null!;
    public double? DurationSeconds => player.NaturalDuration.HasTimeSpan ? player.NaturalDuration.TimeSpan.TotalSeconds : null;
    public double PositionSeconds { get => player.Position.TotalSeconds; set => player.Position = TimeSpan.FromSeconds(value); }
    public double Volume { get => player.Volume; set => player.Volume = value; }
    public bool Muted { get => player.IsMuted; set => player.IsMuted = value; }
    public event Action? Ended;
    public event Action<string>? Failed;

    private MediaSession(string path)
    {
        player.Volume = 0; // Loading must not produce sound before the controller accepts the session.
        player.MediaOpened += (_, _) =>
        {
            if (disposed) return;
            if (player.HasVideo && player.NaturalVideoWidth > 0)
                Frame = new DrawingImage(new VideoDrawing { Player = player, Rect = new Rect(0, 0, player.NaturalVideoWidth, player.NaturalVideoHeight) });
            else
            {
                var drawing = new DrawingGroup();
                using (var context = drawing.Open())
                {
                    context.DrawRectangle(new SolidColorBrush(Color.FromRgb(17, 35, 58)), null, new Rect(0, 0, 1280, 720));
                    var text = new FormattedText("AUDIO\n\n" + Path.GetFileName(path), CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 42, Brushes.White, 1) { MaxTextWidth = 1100, MaxTextHeight = 500 };
                    context.DrawText(text, new Point(90, 180));
                }
                Frame = new DrawingImage(drawing);
            }
            ready.TrySetResult(true);
        };
        player.MediaEnded += (_, _) => { if (!disposed) Ended?.Invoke(); };
        player.MediaFailed += (_, args) =>
        {
            if (disposed) return;
            var error = new InvalidDataException($"Cannot play {Path.GetFileName(path)}. {args.ErrorException.Message}", args.ErrorException);
            if (!ready.TrySetException(error)) Failed?.Invoke(error.Message);
        };
    }

    public static async Task<MediaSession> OpenAsync(string path, CancellationToken cancellation)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("Media file not found.", path);
        var session = new MediaSession(path);
        try
        {
            session.player.Open(new Uri(Path.GetFullPath(path)));
            await session.ready.Task.WaitAsync(TimeSpan.FromSeconds(20), cancellation);
            cancellation.ThrowIfCancellationRequested();
            return session;
        }
        catch { session.Dispose(); throw; }
    }

    public void Play() { if (!disposed) player.Play(); }
    public void Pause() { if (!disposed) player.Pause(); }
    public void Dispose() { if (disposed) return; disposed = true; player.Close(); Ended = null; Failed = null; }
}
