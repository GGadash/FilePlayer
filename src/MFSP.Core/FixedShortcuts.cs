namespace MFSP.Core;

public enum FixedCommand { NextFile, PreviousFile, ToggleWebInteraction, PlaybackMenu, WebZoomCycle, WebFitWindow, WebFitWidth, WebFitHeight, WebActualSize, TogglePlaybackControls }

public static class FixedShortcuts
{
    // Virtual-key codes are independent of Caps Lock and the generated letter case.
    public static FixedCommand? Resolve(int key, bool control, bool shift, bool alt)
    {
        if (!control) return null;
        if (shift && alt) return key switch { 0x30 or 0x60 => FixedCommand.WebZoomCycle, 0x31 or 0x61 => FixedCommand.WebFitWindow, 0x32 or 0x62 => FixedCommand.WebFitWidth, 0x33 or 0x63 => FixedCommand.WebFitHeight, 0x34 or 0x64 => FixedCommand.WebActualSize, 0x49 => FixedCommand.ToggleWebInteraction, 0x4d => FixedCommand.PlaybackMenu, _ => null };
        if (shift) return key switch { 0x46 or 0x27 => FixedCommand.NextFile, 0x42 or 0x25 => FixedCommand.PreviousFile, _ => null };
        if (alt) return key switch { 0x22 => FixedCommand.NextFile, 0x21 => FixedCommand.PreviousFile, _ => null };
        return null;
    }
}
