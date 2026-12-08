namespace MFSP.Core;

public enum WebZoomMode { FitWindow, FitWidth, FitHeight, ActualSize, Custom }

public static class WebZoom
{
    public static double Factor(WebZoomMode mode, double viewportWidth, double viewportHeight, double contentWidth, double contentHeight)
    {
        if (mode == WebZoomMode.ActualSize || viewportWidth <= 0 || viewportHeight <= 0 || contentWidth <= 0 || contentHeight <= 0) return 1;
        var width = viewportWidth / contentWidth;
        var height = viewportHeight / contentHeight;
        return Math.Clamp(mode switch { WebZoomMode.FitWidth => width, WebZoomMode.FitHeight => height, _ => Math.Min(width, height) }, 0.25, 5);
    }
}
