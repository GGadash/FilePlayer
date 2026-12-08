using System;
using System.Runtime.InteropServices;

namespace MFSP.App;

public static class MemoryPolicy
{
    public const long MiB = 1024 * 1024;
    [StructLayout(LayoutKind.Sequential)]
    private struct Status { public uint Length, Load; public ulong Total, Available, TotalPage, AvailablePage, TotalVirtual, AvailableVirtual, Extended; }
    [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref Status status);
    public static (long Total, long Available) Read()
    {
        var status = new Status { Length = (uint)Marshal.SizeOf<Status>() };
        return GlobalMemoryStatusEx(ref status) ? ((long)status.Total, (long)status.Available) : (4L * 1024 * MiB, 1024 * MiB);
    }
    public static bool IsLow(long total, long available) => available < Math.Max(500 * MiB, total / 20);
    public static bool UnderPressure { get { var m = Read(); return IsLow(m.Total, m.Available); } }
    public static long Budget(long total, long available) => Math.Max(0, Math.Min(total / 4, (available - Math.Max(500 * MiB, total / 20)) / 2));
    public static long FrameBudget { get { var m = Read(); return Math.Min(4L * 1024 * MiB, Budget(m.Total, m.Available)); } }
    public static int WebCapacity { get { var m = Read(); return IsLow(m.Total,m.Available) ? 1 : (int)Math.Clamp(Budget(m.Total,m.Available)/(128*MiB), 10, 40); } }
    public static int WarmCount { get { var m = Read(); return IsLow(m.Total,m.Available) ? 0 : (int)Math.Clamp(Budget(m.Total,m.Available)/(32*MiB), 3, 256); } }
}
