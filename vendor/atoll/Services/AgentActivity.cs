using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DynamicIsland.Services;

internal static class AgentActivityRules
{
    /// <summary>Only event-confirmed work drives the character; a locally sampled CPU/I/O state never does.</summary>
    internal static bool DrivesCharacter(bool processMonitored, string state, bool eventDriven = false)
        => (!processMonitored || eventDriven) && state is "working" or "waiting";
}

/// <summary>
/// Turns one-second CPU samples into a calm "a task is executing" signal. A single background tick is ignored;
/// two seconds of real work start it, and a short decay keeps the list's active label from flapping.
/// </summary>
internal sealed class AgentWorkSignal
{
    internal const double BusyCpuPercent = 3.0;
    private const double StartHeat = 3.0, KeepHeat = 2.2, NeededBusySeconds = 1.5, TimeConstant = 1.0;

    internal double Heat { get; private set; }
    internal double BusySeconds { get; private set; }
    internal bool Working { get; private set; }

    // CPU alone misses model waits; the app's network/file traffic keeps a light heartbeat while a response streams.
    private const double IoWeight = 0.25;

    /// <summary>Feed one CPU-only sample; returns true when the working state changed.</summary>
    internal bool Observe(double cpuPercent, double seconds = 1.0) => Observe(cpuPercent, 0, seconds);

    /// <summary>Feed CPU and process-tree I/O (KiB/s); returns true when the working state changed.</summary>
    internal bool Observe(double cpuPercent, double ioKBytesPerSecond, double seconds)
    {
        double dt = Math.Clamp(seconds, 0.05, 5.0), cpu = Math.Max(0, cpuPercent);
        double evidence = Math.Max(cpu, Math.Max(0, ioKBytesPerSecond) * IoWeight);
        double alpha = 1 - Math.Exp(-dt / TimeConstant);
        Heat += (evidence - Heat) * alpha;
        if (evidence >= BusyCpuPercent) BusySeconds = Math.Min(10, BusySeconds + dt);
        else BusySeconds = Math.Max(0, BusySeconds - dt * 0.4);

        bool was = Working;
        if (!Working)
        {
            if (BusySeconds >= NeededBusySeconds && Heat >= StartHeat) Working = true;
        }
        else if (Heat < KeepHeat)
        {
            Working = false;
            BusySeconds = 0;
        }
        return Working != was;
    }

    internal void Reset() { Heat = 0; BusySeconds = 0; Working = false; }
}

internal readonly record struct AgentProcessSample(int Count, double CpuSeconds, ulong IoBytes, DateTime? EarliestStart, string Title);

/// <summary>
/// Samples the agent's root processes together with every helper they launched. Tools run in child shells, so their
/// CPU is part of the task even when the Electron window itself only waits for the result.
/// </summary>
internal static class AgentProcessTree
{
    private const uint TH32CS_SNAPPROCESS = 0x00000002;
    private static readonly IntPtr InvalidHandle = new(-1);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PROCESSENTRY32W
    {
        public uint Size, Usage, ProcessId;
        public UIntPtr DefaultHeapId;
        public uint ModuleId, Threads, ParentProcessId;
        public int BasePriority;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string ExeFile;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Process32FirstW(IntPtr snapshot, ref PROCESSENTRY32W entry);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Process32NextW(IntPtr snapshot, ref PROCESSENTRY32W entry);
    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetProcessIoCounters(IntPtr process, out IO_COUNTERS counters);

    [StructLayout(LayoutKind.Sequential)]
    private struct IO_COUNTERS
    {
        public ulong ReadOperations, WriteOperations, OtherOperations;
        public ulong ReadBytes, WriteBytes, OtherBytes;
    }

    private static ulong IoBytes(Process process)
    {
        try
        {
            if (GetProcessIoCounters(process.Handle, out var counters))
                return counters.ReadBytes + counters.WriteBytes + counters.OtherBytes;
        }
        catch { /* protected or already exited */ }
        return 0;
    }

    private static Dictionary<int, List<int>> Children()
    {
        var map = new Dictionary<int, List<int>>();
        IntPtr snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
        if (snap == IntPtr.Zero || snap == InvalidHandle) return map;
        try
        {
            var e = new PROCESSENTRY32W { Size = (uint)Marshal.SizeOf<PROCESSENTRY32W>(), ExeFile = "" };
            if (!Process32FirstW(snap, ref e)) return map;
            do
            {
                if (!map.TryGetValue((int)e.ParentProcessId, out var list)) map[(int)e.ParentProcessId] = list = [];
                list.Add((int)e.ProcessId);
            } while (Process32NextW(snap, ref e));
        }
        finally { CloseHandle(snap); }
        return map;
    }

    internal static AgentProcessSample Sample(string[] names)
    {
        int count = 0;
        double cpu = 0;
        ulong io = 0;
        string title = "";
        DateTime? earliest = null;
        var roots = new HashSet<int>();
        foreach (var name in names)
        {
            Process[] list;
            try { list = Process.GetProcessesByName(name); }
            catch { continue; }
            foreach (var proc in list)
            {
                try
                {
                    roots.Add(proc.Id);
                    count++;
                    cpu += proc.TotalProcessorTime.TotalSeconds;
                    io += IoBytes(proc);
                    var started = proc.StartTime;
                    if (earliest is null || started < earliest) earliest = started;
                    if (title.Length == 0)
                    {
                        var t = proc.MainWindowTitle;
                        if (!string.IsNullOrWhiteSpace(t)) title = t.Trim();
                    }
                }
                catch { roots.Remove(proc.Id); /* process ended or access denied */ }
                finally { proc.Dispose(); }
            }
        }
        if (count == 0) return new(0, 0, 0, null, "");

        var children = Children();
        var seen = new HashSet<int>(roots);
        var queue = new Queue<int>(roots);
        while (queue.Count > 0)
        {
            if (!children.TryGetValue(queue.Dequeue(), out var next)) continue;
            foreach (int pid in next)
            {
                if (!seen.Add(pid)) continue;
                queue.Enqueue(pid);
                try
                {
                    using var child = Process.GetProcessById(pid);
                    cpu += child.TotalProcessorTime.TotalSeconds;
                    io += IoBytes(child);
                }
                catch { /* a short-lived tool finished between the snapshot and this read */ }
            }
        }
        return new(count, cpu, io, earliest, title);
    }
}
