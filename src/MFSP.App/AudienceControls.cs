using System;

namespace MFSP.App;

public enum AudienceControlCommand
{
    PreviousFile,
    PreviousPage,
    PlayPause,
    NextPage,
    NextFile,
    SeekBack,
    SeekForward,
    VolumeDown,
    VolumeUp,
    ToggleMute,
    ZoomIn,
    ZoomOut
}

public enum OverlayCorner { BottomLeft, BottomRight, TopLeft, TopRight }

public sealed record OverlayOptions(
    bool Enabled = true,
    OverlayCorner Corner = OverlayCorner.BottomLeft,
    int Size = 0,
    int HideSeconds = 3,
    double Opacity = .88,
    bool ShowOnMirrors = false);

public sealed record AudienceControlCapabilities(
    bool PreviousFile,
    bool PreviousPage,
    bool PlayPause,
    bool NextPage,
    bool NextFile,
    bool Seek,
    bool Volume,
    bool Muted,
    bool IsPlaying,
    double PositionSeconds = 0,
    double? DurationSeconds = null,
    bool Zoom = false);
