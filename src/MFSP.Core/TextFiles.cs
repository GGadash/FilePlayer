using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace MFSP.Core;

public static class TextFiles
{
    public static readonly string[] Candidates = [".txt", ".text", ".info", ".nfo", ".csv", ".tsv", ".log", ".ini", ".cfg", ".conf", ".json", ".xml", ".yaml", ".yml", ".tex", ".bib", ".sty", ".cls"];
    private static HashSet<string> enabled = new([".txt", ".text"], StringComparer.OrdinalIgnoreCase);
    public static string[] Enabled => enabled.Order().ToArray();
    public static string Normalize(string value)
    {
        var extension = "." + value.Trim().TrimStart('.').ToLowerInvariant();
        if (!Regex.IsMatch(extension, @"^\.[a-z0-9][a-z0-9_-]{0,19}$")) throw new InvalidDataException("Enter an extension such as txt, without a path or wildcard.");
        if (ImageFiles.Supports("file" + extension) || MediaFiles.IsMedia("file" + extension) || MediaFiles.IsPdf("file" + extension) || MediaFiles.IsPowerPoint("file" + extension) || new[] { ".html", ".htm", ".xhtml", ".url", ".md", ".markdown", ".docx", ".xlsx" }.Contains(extension))
            throw new InvalidDataException("This extension is reserved for a dedicated file viewer.");
        return extension;
    }
    public static void Configure(IEnumerable<string> extensions) => enabled = extensions.Select(Normalize).ToHashSet(StringComparer.OrdinalIgnoreCase);
    public static bool Supports(string path) => !MediaFiles.IsUrl(path) && enabled.Contains(Path.GetExtension(path));
    public static async Task<string> ReadAsync(string path, CancellationToken token)
    {
        await using var input = File.OpenRead(path);
        if (input.Length > 5 * 1024 * 1024) throw new InvalidDataException("Text exceeds the 5 MB display limit.");
        using var reader = new StreamReader(input, new UTF8Encoding(false, true), detectEncodingFromByteOrderMarks: true);
        var value = await reader.ReadToEndAsync(token);
        if (value.Contains('\0')) throw new InvalidDataException("This appears to be a binary file, not plain text.");
        return value;
    }
    public static string Html(string title, string text) => "<!doctype html><html><head><meta charset='utf-8'><meta http-equiv='Content-Security-Policy' content=\"default-src 'none'; style-src 'unsafe-inline'\"><title>" + WebUtility.HtmlEncode(title) + "</title><style>body{margin:24px;background:#fff;color:#172033;font:20px/1.5 Consolas,monospace}pre{white-space:pre-wrap;overflow-wrap:anywhere;margin:0}</style></head><body><pre>" + WebUtility.HtmlEncode(text) + "</pre></body></html>";
}
