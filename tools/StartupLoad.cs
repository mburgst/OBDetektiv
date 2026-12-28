using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

// Used only by measure-startup.ps1. Workers end even if UI Automation stalls.
public sealed class StartupLoad : IDisposable
{
    [DllImport("kernel32.dll")]
    private static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);

    private const int TimeoutMs = 60000;
    private readonly Thread[] workers = new Thread[Environment.ProcessorCount];
    private readonly Stopwatch lifetime = Stopwatch.StartNew();
    private volatile bool stopping;
    private ulong idleStart, totalStart;

    public StartupLoad()
    {
        for (int i = 0; i < workers.Length; i++)
        {
            workers[i] = new Thread(Compute) { IsBackground = true };
            workers[i].Start();
        }
    }

    private void Compute()
    {
        var data = new int[4096];
        for (int i = 0; i < data.Length; i++) data[i] = i;
        while (!stopping && lifetime.ElapsedMilliseconds < TimeoutMs)
        {
            Array.Reverse(data);
            Array.Sort(data);
        }
    }

    private static ulong ReadTimes(out ulong idle)
    {
        ulong kernel, user;
        if (!GetSystemTimes(out idle, out kernel, out user))
            throw new InvalidOperationException("Cannot read Windows processor times.");
        return kernel + user; // Kernel time includes idle time.
    }

    public void BeginSample()
    {
        totalStart = ReadTimes(out idleStart);
    }

    public double EndSample()
    {
        ulong idle;
        ulong total = ReadTimes(out idle) - totalStart;
        if (total == 0 || lifetime.ElapsedMilliseconds >= TimeoutMs)
            throw new InvalidOperationException("No valid CPU sample during startup.");
        return 100.0 * (1.0 - (double)(idle - idleStart) / total);
    }

    public void Dispose()
    {
        stopping = true;
        foreach (var worker in workers) worker.Join();
    }
}
