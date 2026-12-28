namespace OBDetektiv.Core;

// Same named gate for the serial and J2534 supervisors. Wait and release on
// the calling thread. An abandoned mutex is owned but must never authorize I/O.
internal static class AdapterAccess
{
    internal const string Interrupted = "Vorheriger Worker abgebrochen. Adapter manuell prüfen und neu verbinden.";

    internal static T Run<T>(string busy, Func<T> operation, string interrupted = Interrupted)
    {
        using var gate = new Mutex(false, AppPaths.AdapterMutex);
        return Run(gate, busy, operation, interrupted);
    }

    internal static T Run<T>(Mutex gate, string busy, Func<T> operation, string interrupted = Interrupted)
    {
        bool held = false;
        try
        {
            try { held = gate.WaitOne(0); }
            catch (AbandonedMutexException ex)
            {
                held = true;
                throw new InvalidOperationException(interrupted, ex);
            }
            if (!held) throw new InvalidOperationException(busy);
            return operation();
        }
        finally
        {
            if (held) gate.ReleaseMutex();
        }
    }
}
