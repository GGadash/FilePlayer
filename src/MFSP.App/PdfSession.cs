using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using MFSP.Core;
using Windows.Data.Pdf;
using Windows.Storage;
using Windows.Storage.Streams;

namespace MFSP.App;

public sealed class PdfSession : IDocumentSession
{
    private static readonly Dictionary<string, (PdfDocument Document, long Used)> documents = new();
    private static long clock;
    public static void ClearCache() => documents.Clear();
    public static void TrimPressure() { if (MemoryPolicy.UnderPressure && documents.Count > 0) documents.Remove(documents.MinBy(x => x.Value.Used).Key); }
    private PdfDocument? document;
    private string cacheKey = "";
    public int PageIndex { get; private set; }
    public int PageCount { get; private set; }
    public object Frame { get; private set; } = null!;
    private PdfSession(PdfDocument document) { this.document = document; PageCount = checked((int)document.PageCount); }

    public static async Task<PdfSession> OpenAsync(string path, CancellationToken cancellation)
    {
        var key = FrameCache.Key(path, "pdf");
        PdfDocument document;
        if (documents.TryGetValue(key, out var cached)) document = cached.Document;
        else
        {
            var file = await StorageFile.GetFileFromPathAsync(Path.GetFullPath(path)).AsTask(cancellation);
            document = await PdfDocument.LoadFromFileAsync(file).AsTask(cancellation).WaitAsync(TimeSpan.FromSeconds(20), cancellation);
        }
        cancellation.ThrowIfCancellationRequested();
        documents[key] = (document, ++clock);
        while (documents.Count > (MemoryPolicy.UnderPressure ? 1 : Math.Clamp(MemoryPolicy.WarmCount, 20, 64))) documents.Remove(documents.MinBy(x => x.Value.Used).Key);
        var session = new PdfSession(document);
        session.cacheKey = key;
        try
        {
            if (session.PageCount == 0) throw new InvalidDataException("PDF has no pages.");
            await session.RenderAsync(0, cancellation);
            return session;
        }
        catch { session.Dispose(); throw; }
    }

    private async Task RenderAsync(int index, CancellationToken cancellation)
    {
        var current = document ?? throw new ObjectDisposedException(nameof(PdfSession));
        if (FrameCache.Get(cacheKey + index) is { } cached) { Frame = cached; PageIndex = index; return; }
        using var page = current.GetPage((uint)index);
        using var output = new InMemoryRandomAccessStream();
        var aspect = page.Size.Height / Math.Max(1, page.Size.Width);
        var width = (uint)Math.Clamp(Math.Min(page.Size.Width * 2, Math.Sqrt(16000000 / Math.Max(.01, aspect))), 1, 2560);
        await page.RenderToStreamAsync(output, new PdfPageRenderOptions { DestinationWidth = width }).AsTask(cancellation).WaitAsync(TimeSpan.FromSeconds(20), cancellation);
        cancellation.ThrowIfCancellationRequested();
        if (document == null) throw new OperationCanceledException();
        using var stream = output.AsStreamForRead();
        var bitmap = new BitmapImage();
        bitmap.BeginInit(); bitmap.CacheOption = BitmapCacheOption.OnLoad; bitmap.StreamSource = stream; bitmap.EndInit(); bitmap.Freeze();
        var stride = (bitmap.PixelWidth * bitmap.Format.BitsPerPixel + 7) / 8;
        var pixels = new byte[checked(stride * bitmap.PixelHeight)]; bitmap.CopyPixels(pixels, stride, 0);
        var natural = System.Windows.Media.Imaging.BitmapSource.Create(bitmap.PixelWidth, bitmap.PixelHeight, 96 * bitmap.PixelWidth / page.Size.Width, 96 * bitmap.PixelHeight / page.Size.Height, bitmap.Format, bitmap.Palette, pixels, stride); natural.Freeze();
        Frame = natural; PageIndex = index;
        FrameCache.Put(cacheKey + index, natural);
    }

    public async Task<bool> MoveAsync(int direction, CancellationToken cancellation)
    {
        var target = PageIndex + Math.Sign(direction);
        if (target < 0 || target >= PageCount) return false;
        await RenderAsync(target, cancellation); return true;
    }
    public void Dispose() { document = null; }
}
