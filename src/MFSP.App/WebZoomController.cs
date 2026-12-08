using System;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Wpf;
using MFSP.Core;

namespace MFSP.App;

public sealed class WebZoomController : IDisposable
{
    private readonly WebView2 browser;
    private readonly DispatcherTimer debounce = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private bool disposed, applying, pending;
    public double CustomPercent { get; private set; } = 100;
    public WebZoomMode Mode { get; private set; }
    public WebZoomController(WebView2 browser)
    {
        this.browser = browser;
        browser.SizeChanged += Resized;
        debounce.Tick += async (_, _) => { debounce.Stop(); await ApplyAsync(); };
    }
    private void Resized(object sender, SizeChangedEventArgs args) => Schedule();
    public void SetMode(WebZoomMode mode, double percent = 100) { Mode = mode; CustomPercent = Math.Clamp(percent, 25, 500); Schedule(); }
    public void Schedule() { if (disposed) return; debounce.Stop(); debounce.Start(); }
    public async Task ApplyAsync()
    {
        if (disposed || browser.CoreWebView2 == null || browser.ActualWidth <= 0 || browser.ActualHeight <= 0) return;
        if (applying) { pending = true; return; }
        applying = true;
        try
        {
            // Measure from 100% each time, avoiding compounded zoom on resize/reuse.
            browser.ZoomFactor = 1;
            if (Mode == WebZoomMode.Custom) { browser.ZoomFactor = CustomPercent / 100; return; }
            if (Mode == WebZoomMode.ActualSize) return;
            var dimensions = await browser.ExecuteScriptAsync("({w:Math.max(document.documentElement.scrollWidth,document.body?.scrollWidth||0),h:Math.max(document.documentElement.scrollHeight,document.body?.scrollHeight||0)})");
            if (disposed) return;
            using var size = JsonDocument.Parse(dimensions);
            if (!size.RootElement.TryGetProperty("w", out var width) || !size.RootElement.TryGetProperty("h", out var height)) return;
            browser.ZoomFactor = WebZoom.Factor(Mode, browser.ActualWidth, browser.ActualHeight, width.GetDouble(), height.GetDouble());
        }
        catch (Exception) { /* Navigation/disposal may interrupt measurement. Retry on the next navigation or resize. */ }
        finally { applying = false; if (pending) { pending = false; Schedule(); } }
    }
    public void Dispose() { disposed = true; debounce.Stop(); browser.SizeChanged -= Resized; }
}
