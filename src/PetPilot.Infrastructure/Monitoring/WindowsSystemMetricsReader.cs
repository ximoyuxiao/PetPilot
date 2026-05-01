using System.Runtime.InteropServices;
using PetPilot.Application.Monitoring;

namespace PetPilot.Infrastructure.Monitoring;

public sealed class WindowsSystemMetricsReader : ISystemMetricsReader
{
    private readonly object _sync = new();
    private CpuTicks _previousTicks;
    private bool _hasBaseline;

    public ValueTask<RawSystemMetrics> ReadAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var cpuUsage = ReadCpuUsage();
        var memoryUsage = ReadMemoryUsage();

        return ValueTask.FromResult(new RawSystemMetrics(
            DateTimeOffset.Now,
            cpuUsage,
            memoryUsage));
    }

    private double ReadCpuUsage()
    {
        if (!NativeMethods.GetSystemTimes(out var idle, out var kernel, out var user))
        {
            return 0;
        }

        var current = new CpuTicks(
            idle.ToUInt64(),
            kernel.ToUInt64(),
            user.ToUInt64());

        lock (_sync)
        {
            if (!_hasBaseline)
            {
                _previousTicks = current;
                _hasBaseline = true;
                return 0;
            }

            var idleDelta = current.Idle - _previousTicks.Idle;
            var kernelDelta = current.Kernel - _previousTicks.Kernel;
            var userDelta = current.User - _previousTicks.User;
            var totalDelta = kernelDelta + userDelta;

            _previousTicks = current;

            if (totalDelta == 0)
            {
                return 0;
            }

            var busyDelta = totalDelta - idleDelta;
            var raw = busyDelta * 100.0 / totalDelta;
            return Math.Clamp(raw, 0, 100);
        }
    }

    private static double ReadMemoryUsage()
    {
        var status = new NativeMethods.MemoryStatusEx();
        status.Initialize();

        if (!NativeMethods.GlobalMemoryStatusEx(ref status) || status.TotalPhysical == 0)
        {
            return 0;
        }

        var used = status.TotalPhysical - status.AvailablePhysical;
        var raw = used * 100.0 / status.TotalPhysical;
        return Math.Clamp(raw, 0, 100);
    }

    private readonly record struct CpuTicks(ulong Idle, ulong Kernel, ulong User);

    private static class NativeMethods
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct FileTime
        {
            public uint LowDateTime;
            public uint HighDateTime;

            public ulong ToUInt64() => ((ulong)HighDateTime << 32) | LowDateTime;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        internal struct MemoryStatusEx
        {
            private uint _length;
            public uint MemoryLoad;
            public ulong TotalPhysical;
            public ulong AvailablePhysical;
            public ulong TotalPageFile;
            public ulong AvailablePageFile;
            public ulong TotalVirtual;
            public ulong AvailableVirtual;
            public ulong AvailableExtendedVirtual;

            public void Initialize()
            {
                _length = (uint)Marshal.SizeOf<MemoryStatusEx>();
            }
        }

        [DllImport("kernel32.dll")]
        internal static extern bool GetSystemTimes(
            out FileTime idleTime,
            out FileTime kernelTime,
            out FileTime userTime);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        internal static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx lpBuffer);
    }
}
