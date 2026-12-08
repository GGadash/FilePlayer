namespace MFSP.Core;

public sealed record ImportResult(string[] Supported, int Unsupported, int UnreadableFolders);
public static class FolderImport
{
    public static ImportResult Scan(IEnumerable<string> paths, bool recursive)
    {
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int skipped = 0, unreadable = 0;
        foreach (var path in paths)
        {
            try
            {
                var candidates = Directory.Exists(path) ? Directory.EnumerateFiles(path, "*", new EnumerationOptions { RecurseSubdirectories = recursive, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint }) : [path];
                foreach (var file in candidates)
                {
                    if (MediaFiles.Supports(file)) files.Add(Path.GetFullPath(file)); else skipped++;
                    if (files.Count > 10000) throw new InvalidDataException("The playlist limit is 10,000 entries.");
                }
            }
            catch (UnauthorizedAccessException) { unreadable++; }
            catch (DirectoryNotFoundException) { unreadable++; }
        }
        return new(files.OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToArray(), skipped, unreadable);
    }
}
