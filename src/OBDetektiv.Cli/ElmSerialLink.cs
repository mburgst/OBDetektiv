using OBDetektiv.Core;

namespace OBDetektiv.Cli;

// Keep the serial framing and allowlists independent of the Windows port handle.
internal abstract class ElmSerialLink : IElmLiveLink, IElmDataLink
{
    public abstract long Milliseconds { get; }
    public abstract void Wait();
    public abstract void Open();
    protected abstract void ClosePort();
    protected abstract bool IsOpen { get; }
    protected abstract int Pending { get; }
    protected abstract int ReadByte();
    protected abstract void WriteFrame(string frame);

    public void Close()
    {
        ClosePort();
        if (IsOpen) throw new IOException("Schließen des GD101 nicht bestätigt.");
    }

    public int ReadAvailableByte()
    {
        if (Pending == 0) return -1;
        var b = ReadByte();
        return b >= 0 ? b : throw new IOException("Serielle Eingabe unterbrochen.");
    }

    public void Send(ElmRequest request)
    {
        if (Pending != 0) throw new IOException("Unerwartete Eingangsdaten. Abbruch.");
        WriteFrame(request switch
        {
        ElmRequest.Identify => "ATI\r",
        ElmRequest.ReadVoltage => "ATRV\r",
        _ => throw new ArgumentOutOfRangeException(nameof(request))
        });
    }

    public void Send(ElmFaultStep step)
    {
        if (Pending != 0) throw new IOException("Unerwartete Eingangsdaten. Abbruch.");
        WriteFrame(ElmFaults.Command(step) + "\r");
    }

    public void SendCommand(string command)
    {
        if (!ElmVehicleData.Allowed(command)) throw new ArgumentOutOfRangeException(nameof(command));
        if (Pending != 0) throw new IOException("Unerwartete Eingangsdaten. Abbruch.");
        WriteFrame(command + "\r");
    }

    public void SendPid(byte pid)
    {
        if (Pending != 0) throw new IOException("Unerwartete Eingangsdaten. Abbruch.");
        WriteFrame(ElmLive.PidCommand(pid) + "\r");
    }
}

internal static class ElmSelection
{
    public static bool Started(uint status, uint problem) => (status & 8) != 0 && problem == 0; // DN_STARTED

    public static ElmPort[] Unique(IEnumerable<ElmPort> candidates) =>
        candidates.GroupBy(x => x.Port).Where(g => g.Count() == 1)
            .Select(g => g.Single()).OrderBy(x => x.Port).ToArray();

    public static void CheckConflict(string name, int count)
    {
        if (count > 0) throw new InvalidOperationException($"{name} zuerst schließen.");
    }
}
