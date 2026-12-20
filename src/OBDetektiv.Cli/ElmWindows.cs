using OBDetektiv.Core;
using System.Diagnostics;
using System.IO.Ports;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace OBDetektiv.Cli;

// Only the supervised CLI child owns the serial port. No J2534 library is loaded.
[SupportedOSPlatform("windows")]
internal static class ElmWindows
{
    private const string UsbKey = ElmPort.Gd101UsbKey;

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint CM_Locate_DevNodeW(out uint node, string instanceId, uint flags);
    [DllImport("cfgmgr32.dll", ExactSpelling = true)]
    private static extern uint CM_Get_DevNode_Status(out uint status, out uint problem, uint node, uint flags);

    public static ElmPort[] Discover()
    {
        using var root = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\" + UsbKey);
        using var map = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DEVICEMAP\SERIALCOMM");
        if (root == null || map == null) return [];
        var candidates = new List<ElmPort>();
        foreach (var key in root.GetSubKeyNames())
        {
            string instance = UsbKey + "\\" + key;
            if (CM_Locate_DevNodeW(out uint node, instance, 0) != 0 ||
                CM_Get_DevNode_Status(out uint status, out uint problem, node, 0) != 0 ||
                (status & 8) == 0 || problem != 0) continue; // DN_STARTED, no reported problem
            using var device = root.OpenSubKey(key);
            using var parameters = device?.OpenSubKey("Device Parameters");
            if (parameters?.GetValue("PortName") is not string port) continue;
            var mapped = map.GetValueNames().Where(n => string.Equals(map.GetValue(n) as string, port,
                StringComparison.OrdinalIgnoreCase)).ToArray();
            if (ElmPort.FromWindows(instance, device?.GetValue("Service") as string, port, mapped) is { } found)
                candidates.Add(found);
        }
        return candidates.GroupBy(x => x.Port).Where(g => g.Count() == 1).Select(g => g.Single()).OrderBy(x => x.Port).ToArray();
    }

    public static ElmReading Probe(ElmPort selected)=>WithPort(selected,link=>Elm327.Probe(link,selected));
    public static ElmFaultTrace Faults(ElmPort selected)=>WithPort(selected,link=>ElmFaults.Read(link,selected));
    public static ElmBatteryTrace Battery(ElmPort selected,int seconds)=>WithPort(selected,link=>ElmBatteryTest.Read(link,selected,seconds));
    public static ElmDataTrace Data(ElmPort selected)=>WithPort(selected,link=>ElmVehicleData.Read(link,selected));
    public static ElmLiveTrace Live(ElmPort selected,ElmLivePlan plan)=>WithPort(selected,link=>ElmLive.Read(link,selected,plan));

    private static T WithPort<T>(ElmPort selected,Func<SerialLink,T> read)
    {
        using var mutex = new Mutex(false, AppPaths.AdapterMutex);
        bool held = false;
        try
        {
            try { held = mutex.WaitOne(0); }
            catch (AbandonedMutexException)
            {
                held = true;
                throw new InvalidOperationException("Vorheriger Adapterzugriff abgebrochen. Verbindung manuell prüfen.");
            }
            if (!held) throw new InvalidOperationException("Eine andere Adapterprüfung läuft bereits.");
            foreach (var name in new[] { "J1979Tester", "CarPort" })
            {
                var apps = Process.GetProcessesByName(name);
                foreach (var app in apps) app.Dispose();
                if (apps.Length > 0) throw new InvalidOperationException($"{name} zuerst schließen.");
            }
            ElmPort.RequireSelected(Discover(), selected);
            using var link = new SerialLink(selected.Port);
            return read(link);
        }
        finally { if (held) mutex.ReleaseMutex(); }
    }

    private sealed class SerialLink(string port) : IElmLiveLink, IElmDataLink, IDisposable
    {
        private readonly SerialPort _port = new(port, ElmPort.Baud, Parity.None, 8, StopBits.One)
        {
            Handshake = Handshake.None, DtrEnable = false, RtsEnable = false,
            ReadTimeout = 200, WriteTimeout = 1000
        };
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        public long Milliseconds => _clock.ElapsedMilliseconds;
        public void Wait() => Thread.Sleep(12);
        public void Open() => _port.Open();
        public void Close()
        {
            _port.Close();
            if (_port.IsOpen) throw new IOException("Schließen des GD101 nicht bestätigt.");
        }
        public void Dispose() => _port.Dispose();
        public int ReadAvailableByte()
        {
            if (_port.BytesToRead == 0) return -1;
            var b = _port.ReadByte();
            return b >= 0 ? b : throw new IOException("Serielle Eingabe unterbrochen.");
        }
        public void Send(ElmRequest request)
        {
            if (_port.BytesToRead != 0) throw new IOException("Unerwartete Eingangsdaten. Abbruch.");
            _port.Write(request switch
            {
                ElmRequest.Identify => "ATI\r",
                ElmRequest.ReadVoltage => "ATRV\r",
                _ => throw new ArgumentOutOfRangeException(nameof(request))
            });
        }
        public void Send(ElmFaultStep step)
        {
            if (_port.BytesToRead != 0) throw new IOException("Unerwartete Eingangsdaten. Abbruch.");
            _port.Write(ElmFaults.Command(step)+"\r");
        }
        public void SendCommand(string command)
        {
            if (!ElmVehicleData.Allowed(command)) throw new ArgumentOutOfRangeException(nameof(command));
            if (_port.BytesToRead != 0) throw new IOException("Unerwartete Eingangsdaten. Abbruch.");
            _port.Write(command+"\r");
        }
        public void SendPid(byte pid)
        {
            if (_port.BytesToRead != 0) throw new IOException("Unerwartete Eingangsdaten. Abbruch.");
            _port.Write(ElmLive.PidCommand(pid)+"\r");
        }
    }
}
