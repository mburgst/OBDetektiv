using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

// Optional Windows counters for measure-startup.ps1. Read cumulative values
// around the whole launch, so no polling competes with the desktop.
public sealed class StartupPaging : IDisposable
{
    private IntPtr query;
    private readonly IntPtr available, input, output, reads;
    private long startInput, startOutput, startReads;

    public StartupPaging()
    {
        Check(PdhOpenQueryW(null, UIntPtr.Zero, out query));
        try
        {
            available = Add("Available MBytes");
            input = Add("Pages Input/sec");
            output = Add("Pages Output/sec");
            reads = Add("Page Reads/sec");
        }
        catch { Dispose(); throw; }
    }

    public long BeginSample()
    {
        Check(PdhCollectQueryData(query));
        startInput = Read(input);
        startOutput = Read(output);
        startReads = Read(reads);
        return Read(available);
    }

    public void EndSample(Process desktop)
    {
        var size = (uint)Marshal.SizeOf(typeof(MemoryCounters));
        MemoryCounters memory;
        if (!GetProcessMemoryInfo(desktop.Handle, out memory, size))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        ProcessFaults = memory.PageFaultCount;
        Check(PdhCollectQueryData(query));
        PagesIn = Read(input) - startInput;
        PagesOut = Read(output) - startOutput;
        PageReads = Read(reads) - startReads;
        if (PagesIn < 0 || PagesOut < 0 || PageReads < 0)
            throw new InvalidOperationException("Windows paging counters reset during startup.");
    }

    public uint ProcessFaults { get; private set; }
    public long PagesIn { get; private set; }
    public long PagesOut { get; private set; }
    public long PageReads { get; private set; }

    private IntPtr Add(string name)
    {
        IntPtr counter;
        Check(PdhAddEnglishCounterW(query, @"\Memory\" + name, UIntPtr.Zero, out counter));
        return counter;
    }

    private static long Read(IntPtr counter)
    {
        RawCounter value;
        Check(PdhGetRawCounterValue(counter, IntPtr.Zero, out value));
        if (value.Status != 1) Check(value.Status); // PDH_CSTATUS_NEW_DATA is valid too.
        return value.FirstValue;
    }

    private static void Check(uint status)
    {
        if (status != 0) throw new InvalidOperationException("Paging counter unavailable, PDH 0x" + status.ToString("X8"));
    }

    public void Dispose()
    {
        if (query != IntPtr.Zero) PdhCloseQuery(query);
        query = IntPtr.Zero;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RawCounter
    {
        public uint Status;
        public System.Runtime.InteropServices.ComTypes.FILETIME Timestamp;
        public long FirstValue, SecondValue;
        public uint MultiCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryCounters
    {
        public uint Size, PageFaultCount;
        public UIntPtr PeakWorkingSet, WorkingSet, PeakPaged, Paged, PeakNonPaged, NonPaged, Pagefile, PeakPagefile;
    }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint PdhOpenQueryW(string source, UIntPtr data, out IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint PdhAddEnglishCounterW(IntPtr query, string path, UIntPtr data, out IntPtr counter);
    [DllImport("pdh.dll")]
    private static extern uint PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll")]
    private static extern uint PdhGetRawCounterValue(IntPtr counter, IntPtr type, out RawCounter value);
    [DllImport("pdh.dll")]
    private static extern uint PdhCloseQuery(IntPtr query);
    [DllImport("psapi.dll", SetLastError = true)]
    private static extern bool GetProcessMemoryInfo(IntPtr process, out MemoryCounters counters, uint size);
}
