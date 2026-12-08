namespace MFSP.Core;

public static class DisplaySelection
{
    // Presets 0=duplicate, 1=secondary, 2=all secondary, 4=primary only.
    public static int[] ForPreset(int count, int primary, int preset)
    {
        if (count <= 0) return [];
        primary = Math.Clamp(primary, 0, count - 1);
        var secondary = Enumerable.Range(0, count).Where(i => i != primary).ToArray();
        return preset switch
        {
            0 or 5 => Enumerable.Range(0, count).ToArray(),
            1 => [secondary.FirstOrDefault(primary)],
            2 => secondary.Length > 0 ? secondary : [primary],
            4 => [primary],
            _ => []
        };
    }
}
