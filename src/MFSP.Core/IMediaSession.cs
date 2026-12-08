namespace MFSP.Core;

// Methods and events run on the controller's synchronization context.
public interface IMediaSession : IDisposable
{
    object Frame { get; }
    double? DurationSeconds { get; }
    double PositionSeconds { get; set; }
    double Volume { get; set; }
    bool Muted { get; set; }
    event Action? Ended;
    event Action<string>? Failed;
    void Play();
    void Pause();
}
