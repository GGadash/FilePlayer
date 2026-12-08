using System;
using System.Threading.Tasks;
using MFSP.Core;

namespace MFSP.App;

public partial class MainWindow
{
    private bool initialBarShown;
    private void ConfigureAudienceControls()
    {
        var current = player.Current;
        var active = current is not null && player.State is (PlaybackState.Playing or PlaybackState.Paused or PlaybackState.Loading);
        if (!active) initialBarShown = false;
        var showInitial = !initialBarShown && player.State == PlaybackState.Playing;
        if (showInitial) initialBarShown = true;
        var media = player.Media;
        var document = player.Document;
        var capabilities = new AudienceControlCapabilities(
            PreviousFile: active,
            PreviousPage: active && document != null,
            PlayPause: active,
            NextPage: active && document != null,
            NextFile: active,
            Seek: media?.DurationSeconds != null,
            Volume: media != null,
            Muted: player.Muted,
            IsPlaying: player.State == PlaybackState.Playing,
            PositionSeconds: media?.PositionSeconds ?? 0,
            DurationSeconds: media?.DurationSeconds,
            Zoom: active && current?.SupportsZoom == true);
        foreach (var pair in outputs)
        {
            var options = pair.Value == audience || overlayOptions.ShowOnMirrors ? overlayOptions : overlayOptions with { Enabled = false };
            pair.Value.ConfigureControls(options, capabilities);
            if (showInitial) pair.Value.RevealControls();
            pair.Value.SetContentInteraction(WebInteraction.IsChecked == true);
            pair.Value.SetControlShortcuts(CommandLabel(FixedCommand.ToggleWebInteraction), CommandLabel(FixedCommand.PlaybackMenu));
        }
    }
    private async Task HandleAudienceControlAsync(AudienceControlCommand command)
    {
        switch (command)
        {
            case AudienceControlCommand.ZoomIn: AdjustAudienceZoom(1); break;
            case AudienceControlCommand.ZoomOut: AdjustAudienceZoom(-1); break;
            case AudienceControlCommand.PreviousFile: await player.AdvanceAsync(-1); break;
            case AudienceControlCommand.NextFile: await player.AdvanceAsync(1); break;
            case AudienceControlCommand.PreviousPage: await player.StepAsync(-1); break;
            case AudienceControlCommand.NextPage: await player.StepAsync(1); break;
            case AudienceControlCommand.PlayPause:
                if (player.State == PlaybackState.Playing) player.Pause();
                else if (player.State == PlaybackState.Paused) player.Resume();
                break;
            case AudienceControlCommand.SeekBack:
                if (player.Media is { } back) player.Seek(back.PositionSeconds - 10);
                break;
            case AudienceControlCommand.SeekForward:
                if (player.Media is { } forward) player.Seek(forward.PositionSeconds + 10);
                break;
            case AudienceControlCommand.VolumeDown: player.Volume = Math.Max(0, player.Volume - .1); break;
            case AudienceControlCommand.VolumeUp: player.Volume = Math.Min(1, player.Volume + .1); break;
            case AudienceControlCommand.ToggleMute: player.Muted = !player.Muted; break;
        }
        ConfigureAudienceControls();
    }
    private void AdjustAudienceZoom(int direction)
    {
        if (player.Current is not { SupportsZoom: true } item) return;
        var current = zoomItemId == item.Id && liveZoomOverride is { Mode: WebZoomMode.Custom } saved ? saved.Percent : currentFrame is WebFrame web ? web.Browser.ZoomFactor * 100 : audience?.CurrentZoomPercent ?? 100;
        zoomItemId = item.Id;
        liveZoomOverride = new ZoomSetting(WebZoomMode.Custom, Math.Clamp(current * (direction > 0 ? 1.1 : 1 / 1.1), 25, 500));
        ApplyPresentationZoom(currentFrame);
    }
    private Task HandleAudienceSeekAsync(double seconds)
    {
        player.Seek(seconds);
        ConfigureAudienceControls();
        return Task.CompletedTask;
    }
}
