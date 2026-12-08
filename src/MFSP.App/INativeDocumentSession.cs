using System;
using System.Drawing;
using MFSP.Core;

namespace MFSP.App;

public interface INativeDocumentSession : IDocumentSession
{
    IntPtr WindowHandle { get; }
    bool IsClosed { get; }
    void Position(Rectangle bounds, AudienceMode mode);
    void SetPaused(bool paused);
}
