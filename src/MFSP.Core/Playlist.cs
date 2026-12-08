using System.Text.Json;

namespace MFSP.Core;

public sealed record PlaylistItem
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Path { get; init; } = "";
    public double Seconds { get; init; } = 10;
    public bool PlayUntilEnd { get; init; } = true;
    public bool Enabled { get; init; } = true;
    public long AddedOrder { get; init; }
    public WebZoomMode? Zoom { get; init; }
    public double ZoomPercent { get; init; } = 100;
    public int ZoomChoice => Zoom is { } mode ? (int)mode + 1 : 0;
    public bool SupportsZoom => !MediaFiles.IsPowerPoint(Path) && !MediaFiles.IsOfficeDocument(Path) && !MediaFiles.IsAudio(Path);
    public bool IsMedia => MediaFiles.IsMedia(Path);
    public string Name => MediaFiles.IsUrl(Path) ? Path : System.IO.Path.GetFileName(Path);
    public string Kind => MediaFiles.IsOfficeDocument(Path) ? (System.IO.Path.GetExtension(Path).Equals(".xlsx", StringComparison.OrdinalIgnoreCase) ? "Spreadsheet" : "Word document") : MarkdownFiles.Supports(Path) ? "Markdown" : TextFiles.Supports(Path) ? "Text" : MediaFiles.IsPowerPoint(Path) ? "PowerPoint" : MediaFiles.IsPdf(Path) ? "PDF" : MediaFiles.IsWeb(Path) ? "Web" : MediaFiles.IsMedia(Path) ? (MediaFiles.IsAudio(Path) ? "Audio" : "Video") : "Image";
    public string Timing => MediaFiles.IsMedia(Path) && PlayUntilEnd ? "Until end" : $"{Seconds:0.##} s" + (MediaFiles.IsPdf(Path) ? "/page" : "");
}

public sealed record Playlist
{
    public int Version { get; init; } = 1;
    public string Name { get; init; } = "Untitled playlist";
    public List<PlaylistItem> Items { get; init; } = [];
}

public static class PlaylistStore
{
    public static string SuggestedFileName(DateTime now) => $"FilePlayer_Playlist_{now:yyyy-MM-dd_HH}h{now:mm}.mfsp.json";
    public static void Validate(Playlist playlist)
    {
        if (playlist.Version != 1) throw new InvalidDataException("Unsupported playlist version. This build supports version 1.");
        if (playlist.Items is null || playlist.Items.Count > 10000) throw new InvalidDataException("Playlist must contain at most 10,000 items.");
        var ids = new HashSet<Guid>();
        foreach (var item in playlist.Items)
        {
            if (item is null || string.IsNullOrWhiteSpace(item.Path) || !double.IsFinite(item.Seconds) || item.Seconds < 0.2 || item.Seconds > 86400)
                throw new InvalidDataException("Every item needs a path and a duration from 0.2 to 86,400 seconds.");
            if ((item.Zoom.HasValue && !Enum.IsDefined(item.Zoom.Value)) || !double.IsFinite(item.ZoomPercent) || item.ZoomPercent < 25 || item.ZoomPercent > 500 || item.AddedOrder < 0)
                throw new InvalidDataException("Zoom must be 25–500% and added order must be nonnegative.");
            if (item.Id == Guid.Empty || !ids.Add(item.Id)) throw new InvalidDataException("Playlist entry IDs must be unique.");
        }
    }

    public static async Task<Playlist> LoadAsync(string path)
    {
        if (new FileInfo(path).Length > 10 * 1024 * 1024) throw new InvalidDataException("Playlist exceeds the 10 MB limit.");
        await using var stream = File.OpenRead(path);
        var playlist = await JsonSerializer.DeserializeAsync<Playlist>(stream) ?? throw new InvalidDataException("Empty playlist.");
        Validate(playlist);
        var folder = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path))!;
        return playlist with { Items = playlist.Items.Select((i, index) => i with { AddedOrder = i.AddedOrder > 0 ? i.AddedOrder : index + 1, Path = MediaFiles.IsUrl(i.Path) ? i.Path : System.IO.Path.GetFullPath(i.Path, folder) }).ToList() };
    }

    public static async Task SaveAsync(string path, Playlist playlist)
    {
        Validate(playlist);
        var destination = System.IO.Path.GetFullPath(path);
        var temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var folder = System.IO.Path.GetDirectoryName(destination)!;
            var portable = playlist with { Items = playlist.Items.Select(item => item with
            {
                Path = MediaFiles.IsUrl(item.Path) ? item.Path : System.IO.Path.GetRelativePath(folder, System.IO.Path.GetFullPath(item.Path))
            }).ToList() };
            await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(portable, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temporary, destination, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}

public static class ImageFiles
{
    // These are recognised candidates. Actual decoding remains dependent on Windows imaging components.
    public static readonly string[] Extensions = [".jpg", ".jpeg", ".jfif", ".png", ".bmp", ".tif", ".tiff", ".gif", ".ico", ".wdp", ".jxr", ".heic", ".heif", ".webp", ".avif"];
    public static bool Supports(string path) => Extensions.Contains(System.IO.Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
    public static IEnumerable<string> Scan(string folder, bool recursive) => Directory.EnumerateFiles(folder, "*", new EnumerationOptions
    {
        RecurseSubdirectories = recursive, IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint
    }).Where(Supports).OrderBy(p => p, StringComparer.OrdinalIgnoreCase);
}

public static class MediaFiles
{
    public static readonly string[] AudioExtensions = [".m4a", ".mp3", ".wav", ".wma", ".aac", ".flac", ".ogg", ".opus", ".aif", ".aiff", ".ac3"];
    public static readonly string[] VideoExtensions = [".mp4", ".m4v", ".wmv", ".avi", ".mov", ".mkv", ".webm", ".mpeg", ".mpg", ".m2ts", ".mts", ".ts", ".3gp", ".3g2", ".ogv", ".flv"];
    public static string NormalizeLocation(string value, string baseFolder)
    {
        var text = value.Trim().Trim('"');
        if (string.IsNullOrWhiteSpace(text)) throw new InvalidDataException("Enter a file path or HTTP/HTTPS address.");
        if (IsUrl(text)) return new Uri(text).AbsoluteUri;
        if (Uri.TryCreate(text, UriKind.Absolute, out var uri))
        {
            if (uri.IsFile) text = uri.LocalPath;
            else throw new InvalidDataException("Use a Windows path, file:/// address, or HTTP/HTTPS URL.");
        }
        return System.IO.Path.GetFullPath(text, baseFolder);
    }
    public static bool IsOfficeDocument(string path) => new[] { ".docx", ".xlsx" }.Contains(System.IO.Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
    public static bool IsPowerPoint(string path) => new[] { ".ppt", ".pptx", ".pps", ".ppsx" }.Contains(System.IO.Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
    public static bool IsUrl(string path) => Uri.TryCreate(path, UriKind.Absolute, out var uri) && (uri.Scheme == "http" || uri.Scheme == "https");
    public static bool IsPdf(string path) => System.IO.Path.GetExtension(path).Equals(".pdf", StringComparison.OrdinalIgnoreCase);
    public static bool IsWeb(string path) => IsUrl(path) || MarkdownFiles.Supports(path) || TextFiles.Supports(path) || new[] { ".html", ".htm", ".xhtml", ".url" }.Contains(System.IO.Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
    public static bool IsAudio(string path) => AudioExtensions.Contains(System.IO.Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
    public static bool IsMedia(string path) => IsAudio(path) || VideoExtensions.Contains(System.IO.Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
    public static bool Supports(string path) => ImageFiles.Supports(path) || IsOfficeDocument(path) || IsMedia(path) || IsPdf(path) || IsWeb(path) || IsPowerPoint(path);
    public static IEnumerable<string> Scan(string folder, bool recursive) => Directory.EnumerateFiles(folder, "*", new EnumerationOptions
    {
        RecurseSubdirectories = recursive, IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint
    }).Where(Supports).OrderBy(p => p, StringComparer.OrdinalIgnoreCase);
}
