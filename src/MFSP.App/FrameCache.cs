using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media.Imaging;

namespace MFSP.App;

public static class FrameCache
{
    public static long Limit => MemoryPolicy.FrameBudget;
    private static readonly Dictionary<string, (BitmapSource Frame, long Bytes, long Used)> frames = new();
    private static long clock;
    private static string[] protectedPaths = [];
    public static void Protect(System.Collections.Generic.IEnumerable<string> paths) { lock(frames) protectedPaths = paths.Where(p => !MFSP.Core.MediaFiles.IsUrl(p)).Select(Path.GetFullPath).ToArray(); }
    private static string Victim() => frames.OrderBy(x => protectedPaths.Any(p => x.Key.StartsWith(p+"|",StringComparison.OrdinalIgnoreCase))).ThenBy(x=>x.Value.Used).First().Key;
    public static long Bytes { get { lock (frames) return frames.Values.Sum(x => x.Bytes); } }
    public static string Key(string path, string suffix = "")
    {
        var file = new FileInfo(path);
        return $"{file.FullName}|{file.Length}|{file.LastWriteTimeUtc.Ticks}|{suffix}";
    }
    public static BitmapSource? Get(string key)
    {
        lock (frames)
        {
            if (!frames.TryGetValue(key, out var entry)) return null;
            frames[key] = (entry.Frame, entry.Bytes, ++clock); return entry.Frame;
        }
    }
    public static void Put(string key, BitmapSource frame)
    {
        var bytes = (long)frame.PixelWidth * frame.PixelHeight * Math.Max(4, (frame.Format.BitsPerPixel + 7) / 8);
        if (bytes > Limit) return;
        lock (frames)
        {
            frames[key] = (frame, bytes, ++clock);
            while (frames.Values.Sum(x => x.Bytes) > Limit || frames.Count > 2048)
                frames.Remove(Victim());
        }
    }
    public static void Clear() { lock (frames) frames.Clear(); }
    public static void TrimPressure()
    {
        if (!MemoryPolicy.UnderPressure) return;
        lock (frames)
        {
            var target = Bytes / 2;
            while (frames.Count > 0 && Bytes > target) frames.Remove(Victim());
        }
    }
}
