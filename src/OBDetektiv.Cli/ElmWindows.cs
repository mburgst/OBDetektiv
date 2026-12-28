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
        return ElmDiscovery.Select(root is null ? null : root.GetSubKeyNames, map is null ? null : Mapped, Locate, Status, Read);

        static uint? Locate(string instance) =>
            CM_Locate_DevNodeW(out uint node, instance, 0) == 0 ? node : null;
        static (uint, uint)? Status(uint node) =>
            CM_Get_DevNode_Status(out uint flags, out uint problem, node, 0) == 0 ? (flags, problem) : null;

        (object? Port, object? Service) Read(string key)
        {
            using var device = root!.OpenSubKey(key);
            using var parameters = device?.OpenSubKey("Device Parameters");
            var port = parameters?.GetValue("PortName");
            return (port, port is string ? device!.GetValue("Service") : null);
        }

        string[] Mapped(string port) => map!.GetValueNames()
            .Where(n => string.Equals(map.GetValue(n) as string, port, StringComparison.OrdinalIgnoreCase)).ToArray();
    }

    public static ElmReading Probe(ElmPort selected)=>WithPort(selected,link=>Elm327.Probe(link,selected));
    public static ElmFaultTrace Faults(ElmPort selected)=>WithPort(selected,link=>ElmFaults.Read(link,selected));
    public static ElmBatteryTrace Battery(ElmPort selected,int seconds)=>WithPort(selected,link=>ElmBatteryTest.Read(link,selected,seconds));
    public static ElmDataTrace Data(ElmPort selected)=>WithPort(selected,link=>ElmVehicleData.Read(link,selected));
    public static ElmLiveTrace Live(ElmPort selected,ElmLivePlan plan)=>WithPort(selected,link=>ElmLive.Read(link,selected,plan));

    private static T WithPort<T>(ElmPort selected,Func<SerialLink,T> read)
    {
        return AdapterAccess.Run("Eine andere Adapterprüfung läuft bereits.", () =>
        {
            ElmDiscovery.CheckConflicts(Process.GetProcessesByName);
            ElmPort.RequireSelected(Discover(), selected);
            using var link = new SerialLink(selected.Port);
            return read(link);
        }, "Vorheriger Adapterzugriff abgebrochen. Verbindung manuell prüfen.");
    }

    private sealed class SerialLink(string port) : ElmSerialLink, IDisposable
    {
        private readonly SerialPort _port = new(port, ElmPort.Baud, Parity.None, 8, StopBits.One)
        {
            Handshake = Handshake.None, DtrEnable = false, RtsEnable = false,
            ReadTimeout = 200, WriteTimeout = 1000
        };
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        public override long Milliseconds => _clock.ElapsedMilliseconds;
        public override void Wait() => Thread.Sleep(12);
        public override void Open() => _port.Open();
        protected override void ClosePort() => _port.Close();
        protected override bool IsOpen => _port.IsOpen;
        protected override int Pending => _port.BytesToRead;
        protected override int ReadByte() => _port.ReadByte();
        protected override void WriteFrame(string frame) => _port.Write(frame);
        public void Dispose() => _port.Dispose();
    }
}
