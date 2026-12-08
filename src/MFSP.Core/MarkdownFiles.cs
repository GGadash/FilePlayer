using System.Net;
using Markdig;

namespace MFSP.Core;

public static class MarkdownFiles
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().UseAdvancedExtensions().Build();
    public static bool Supports(string path) => !MediaFiles.IsUrl(path) && new[] { ".md", ".markdown" }.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
    public static string Html(string path, string text)
    {
        var folder = new Uri(Path.GetDirectoryName(Path.GetFullPath(path))! + Path.DirectorySeparatorChar).AbsoluteUri;
        return "<!doctype html><html><head><meta charset='utf-8'><meta http-equiv='Content-Security-Policy' content=\"default-src 'none'; script-src 'none'; object-src 'none'; frame-src 'none'; form-action 'none'; style-src 'unsafe-inline'; img-src file: https: data:\"><base href=\"" + WebUtility.HtmlEncode(folder) + "\"><title>" + WebUtility.HtmlEncode(Path.GetFileName(path)) + "</title><style>body{margin:24px;background:white;color:#172033;font:20px/1.6 Segoe UI,sans-serif}img{max-width:100%;height:auto}pre{white-space:pre-wrap;overflow-wrap:anywhere;background:#eef2f7;padding:12px}code{font-family:Consolas,monospace}table{border-collapse:collapse}td,th{border:1px solid #9aa7b8;padding:6px 12px}blockquote{border-left:4px solid #578080;margin-left:0;padding-left:16px}</style></head><body>" + Markdown.ToHtml(text, Pipeline) + "</body></html>";
    }
}
