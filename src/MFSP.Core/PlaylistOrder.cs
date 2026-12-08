namespace MFSP.Core;

public static class PlaylistOrder
{
    public static PlaylistItem[] Sort(IEnumerable<PlaylistItem> source, int criterion, int grouping, bool descending)
    {
        string Group(PlaylistItem i) => grouping switch { 1 => i.Kind + " " + Path.GetExtension(i.Path).ToLowerInvariant(), 2 => MediaFiles.IsUrl(i.Path) ? new Uri(i.Path).Host : Path.GetDirectoryName(i.Path) ?? "", _ => "" };
        return source.GroupBy(Group, StringComparer.OrdinalIgnoreCase).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase).SelectMany(group =>
        {
            IEnumerable<PlaylistItem> sorted = criterion switch
            {
                1 => group.OrderBy(i => i.Kind, StringComparer.OrdinalIgnoreCase).ThenBy(i => Path.GetExtension(i.Path), StringComparer.OrdinalIgnoreCase).ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase),
                2 => group.OrderBy(i => i.Path, StringComparer.OrdinalIgnoreCase),
                3 => group.OrderBy(i => i.Seconds),
                4 => group.OrderBy(i => i.AddedOrder),
                _ => group.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
            };
            return descending ? sorted.Reverse() : sorted;
        }).ToArray();
    }
    public static PlaylistItem[] Move(IEnumerable<PlaylistItem> source, ISet<Guid> selected, int direction)
    {
        var items = source.ToList();
        if (direction < 0) { for (var i = 1; i < items.Count; i++) if (selected.Contains(items[i].Id) && !selected.Contains(items[i - 1].Id)) (items[i - 1], items[i]) = (items[i], items[i - 1]); }
        else { for (var i = items.Count - 2; i >= 0; i--) if (selected.Contains(items[i].Id) && !selected.Contains(items[i + 1].Id)) (items[i], items[i + 1]) = (items[i + 1], items[i]); }
        return items.ToArray();
    }
    public static PlaylistItem[] Drop(IEnumerable<PlaylistItem> source, ISet<Guid> selected, Guid? before)
    {
        var original = source.ToArray();
        if (before.HasValue && selected.Contains(before.Value)) return original;
        var remaining = original.Where(i => !selected.Contains(i.Id)).ToList();
        var index = before.HasValue ? remaining.FindIndex(i => i.Id == before.Value) : remaining.Count;
        remaining.InsertRange(index < 0 ? remaining.Count : index, original.Where(i => selected.Contains(i.Id)));
        return remaining.ToArray();
    }
}
