using OBDetektiv.Core;
using System.Diagnostics;
using System.IO.Ports;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace OBDetektiv.Cli;

// Only the supervised CLI child owns the serial port. No J2534 library is loaded.
internal static class ElmWindows
{
    private const string UsbKey = ElmPort.Gd101UsbKey;
    private static readonly Func<string, IDisposable[]> FindProcesses = Process.GetProcessesByName;

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint CM_Locate_DevNodeW(out uint node, string instanceId, uint flags);
    [DllImport("cfgmgr32.dll", ExactSpelling = true)]
    private static extern uint CM_Get_DevNode_Status(out uint status, out uint problem, uint node, uint flags);

    public static ElmPort[] Discover() => Discover(OperatingSystem.IsWindows(), new InstalledPorts());

    internal interface IPorts
    {
        ElmPort[] Read();
    }

    internal static ElmPort[] Discover(bool windows, IPorts ports)
    {
        if (!windows) throw new PlatformNotSupportedException("GD101-Erkennung benötigt Windows.");
        return ports.Read();
    }

    private sealed class InstalledPorts : IPorts
    {
        [SupportedOSPlatform("windows")]
        public ElmPort[] Read() => ReadPorts();
    }

    [SupportedOSPlatform("windows")]
    private static ElmPort[] ReadPorts()
    {
        using var root = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\" + UsbKey);
        using var map = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DEVICEMAP\SERIALCOMM");
        return ElmDiscovery.FromRegistry(root, map, new WindowsKeys(), Locate, Status);

        static (uint, uint) Locate(string instance)
        {
            uint result = CM_Locate_DevNodeW(out uint node, instance, 0);
            return (result, node);
        }

        static (uint, uint, uint) Status(uint node)
        {
            uint result = CM_Get_DevNode_Status(out uint flags, out uint problem, node, 0);
            return (result, flags, problem);
        }
    }

    [SupportedOSPlatform("windows")]
    private sealed class WindowsKeys : ElmDiscovery.IDeviceKeys<RegistryKey>
    {
        public string[] Children(RegistryKey key) => key.GetSubKeyNames();
        public string[] Names(RegistryKey key) => key.GetValueNames();
        public RegistryKey? Open(RegistryKey key, string name) => key.OpenSubKey(name);
        public object? Value(RegistryKey key, string name) => key.GetValue(name);
    }

    public static ElmReading Probe(ElmPort selected)=>WithPort(selected,link=>Elm327.Probe(link,selected));
    public static ElmFaultTrace Faults(ElmPort selected)=>WithPort(selected,link=>ElmFaults.Read(link,selected));
    public static ElmBatteryTrace Battery(ElmPort selected,int seconds)=>WithPort(selected,link=>ElmBatteryTest.Read(link,selected,seconds));
    public static ElmDataTrace Data(ElmPort selected)=>WithPort(selected,link=>ElmVehicleData.Read(link,selected));
    public static ElmLiveTrace Live(ElmPort selected,ElmLivePlan plan)=>WithPort(selected,link=>ElmLive.Read(link,selected,plan));

    private static T WithPort<T>(ElmPort selected,Func<SerialLink,T> read)
    {
        ElmDiscovery.RequireWindows(OperatingSystem.IsWindows());
        return AdapterAccess.Run("Eine andere Adapterprüfung läuft bereits.", () =>
        {
            ElmDiscovery.CheckConflicts(FindProcesses);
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
