namespace MFSP.Core;

public interface IVisualSession : IDisposable { object Frame { get; } }
public interface IPlaybackHealth { string? Failure { get; } }

public interface IDocumentSession : IVisualSession
{
    int PageIndex { get; }
    int PageCount { get; }
    Task<bool> MoveAsync(int direction, CancellationToken cancellation);
}
