using System.Runtime.InteropServices;

namespace Skaphe.Exporter.Worker;

public sealed class ResourceMonitor
{
    private ulong _prevIdle;
    private ulong _prevKernel;
    private ulong _prevUser;
    private bool _hasCpuSample;

    public ResourceSnapshot Read()
    {
        var cpuUsed = OperatingSystem.IsWindows() ? ReadWindowsCpuUsed() : ReadLinuxCpuUsed();
        var ramFree = OperatingSystem.IsWindows() ? ReadWindowsRamFree() : ReadLinuxRamFree();
        return new ResourceSnapshot(Math.Clamp(100 - cpuUsed, 0, 100), Math.Clamp(ramFree, 0, 100));
    }

    private double ReadWindowsCpuUsed()
    {
        if (!GetSystemTimes(out var idleFt, out var kernelFt, out var userFt)) return 100;
        var idle = ToUInt64(idleFt); var kernel = ToUInt64(kernelFt); var user = ToUInt64(userFt);
        if (!_hasCpuSample)
        {
            _prevIdle = idle; _prevKernel = kernel; _prevUser = user; _hasCpuSample = true;
            Thread.Sleep(250);
            return ReadWindowsCpuUsed();
        }
        var idleDelta = idle - _prevIdle; var kernelDelta = kernel - _prevKernel; var userDelta = user - _prevUser;
        _prevIdle = idle; _prevKernel = kernel; _prevUser = user;
        var total = kernelDelta + userDelta;
        if (total == 0) return 0;
        return 100.0 * (total - idleDelta) / total;
    }

    private static double ReadWindowsRamFree()
    {
        var m = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (!GlobalMemoryStatusEx(ref m) || m.ullTotalPhys == 0) return 0;
        return 100.0 * m.ullAvailPhys / m.ullTotalPhys;
    }

    private double ReadLinuxCpuUsed()
    {
        try
        {
            var parts = File.ReadLines("/proc/stat").First().Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1).Select(ulong.Parse).ToArray();
            var idle = parts[3] + (parts.Length > 4 ? parts[4] : 0);
            var total = parts.Aggregate(0UL, (a, b) => a + b);
            if (!_hasCpuSample)
            {
                _prevIdle = idle; _prevKernel = total; _hasCpuSample = true; Thread.Sleep(250); return ReadLinuxCpuUsed();
            }
            var totalDelta = total - _prevKernel; var idleDelta = idle - _prevIdle;
            _prevKernel = total; _prevIdle = idle;
            return totalDelta == 0 ? 0 : 100.0 * (totalDelta - idleDelta) / totalDelta;
        }
        catch { return 100; }
    }

    private static double ReadLinuxRamFree()
    {
        try
        {
            var dict = File.ReadLines("/proc/meminfo")
                .Select(l => l.Split(':', 2))
                .Where(a => a.Length == 2)
                .ToDictionary(a => a[0], a => ulong.Parse(a[1].Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries)[0]));
            return 100.0 * dict["MemAvailable"] / dict["MemTotal"];
        }
        catch { return 0; }
    }

    private static ulong ToUInt64(FILETIME f) => ((ulong)f.dwHighDateTime << 32) | f.dwLowDateTime;

    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetSystemTimes(out FILETIME idleTime, out FILETIME kernelTime, out FILETIME userTime);
    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)] private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    [StructLayout(LayoutKind.Sequential)] private struct FILETIME { public uint dwLowDateTime; public uint dwHighDateTime; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)] private struct MEMORYSTATUSEX
    {
        public uint dwLength; public uint dwMemoryLoad; public ulong ullTotalPhys; public ulong ullAvailPhys;
        public ulong ullTotalPageFile; public ulong ullAvailPageFile; public ulong ullTotalVirtual; public ulong ullAvailVirtual; public ulong ullAvailExtendedVirtual;
    }
}
