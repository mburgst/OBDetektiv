using OBDetektiv.Core;
using OBDetektiv.J2534;

internal static class AdapterAccessChecks
{
    internal static void Run(Action<bool, string> check)
    {
        // Never take the application mutex. Use an unnamed gate shared by test threads only.
        using var gate = new Mutex();
        const string busy = "fixture busy";
        int calls = 0;
        int Observe() => ++calls;
        bool AvailableFromAnotherThread()
        {
            bool available = false;
            var contender = new Thread(() =>
            {
                available = gate.WaitOne(0);
                if (available) gate.ReleaseMutex();
            });
            contender.Start();
            contender.Join();
            return available;
        }

        int value = AdapterAccess.Run(gate, busy, () =>
        {
            check(!AvailableFromAnotherThread(), "gate held throughout operation");
            return Observe();
        });
        check(value == 1 && AvailableFromAnotherThread(), "successful operation releases gate");
        var failure = new IOException("synthetic read failure");
        try
        {
            AdapterAccess.Run<int>(gate, busy, () => throw failure);
            throw new Exception("Lost failure");
        }
        catch (IOException ex) when (ex == failure)
        {
            check(AvailableFromAnotherThread(), "failed operation releases gate and preserves failure");
        }

        gate.WaitOne();
        Exception? refused = null;
        try
        {
            var other = new Thread(() =>
            {
                try { AdapterAccess.Run(gate, busy, Observe); }
                catch (Exception ex) { refused = ex; }
            });
            other.Start();
            if (!other.Join(TimeSpan.FromSeconds(5))) throw new TimeoutException("Gate waited instead of refusing");
            check(refused is InvalidOperationException { Message: busy } && calls == 1,
                "busy gate rejects without calling or releasing a foreign operation");
        }
        finally { gate.ReleaseMutex(); }

        var abandoned = new Thread(() => gate.WaitOne());
        abandoned.Start();
        abandoned.Join();
        try
        {
            AdapterAccess.Run(gate, busy, Observe, "interrupted");
            throw new Exception("Abandoned gate accepted");
        }
        catch (InvalidOperationException ex) when (ex.Message == "interrupted")
        {
            check(calls == 1 && AvailableFromAnotherThread(), "abandonment stops work and releases inherited ownership");
        }

        Driver entry = new("id","name","vendor","fixture","04.04","synthetic",false,"unknown");
        Driver? Lookup(string name) => name == "gone" ? null : entry with { Id = name };
        check(Drivers.ReadEntries(null, _ => throw new Exception("Absent parent")).Count == 0,
            "missing registration branch performs no lookups");
        check(Drivers.ReadEntries([], Lookup).Count == 0, "empty registration branch");
        var entries = Drivers.ReadEntries(["a","gone","b"], Lookup);
        check(entries.Select(x => x.Id).SequenceEqual(["a","b"]), "disappearing registration does not mask other entries");
    }
}
