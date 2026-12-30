using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
namespace OBDetektiv.J2534;
public record Driver(string Id, string Name, string Vendor, string RegistryView, string Api, string LibraryPath, bool FileExists, string Architecture);
public record ProbeResult(string Source, string DriverId, string Firmware, string DllVersion, string ApiVersion, string Status, double? SupplyVoltage=null, string? VoltageStatus=null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? JournalRunId{get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? DriverSha256{get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? VoltageUtc{get;init;}
    public ProbeAssessment Assessment=>ProbeAssessment.Review(this);
}
public static class Drivers
{
    public static IReadOnlyList<Driver> Discover() =>
        Discover(OperatingSystem.IsWindows(), new InstalledDrivers());

    // Only the public entry point supplies the private registry implementation.
    internal interface IRegistrations
    {
        IReadOnlyList<Driver> Read();
    }

    internal static IReadOnlyList<Driver> Discover(bool windows, IRegistrations registrations) =>
        windows ? registrations.Read() : [];

    private sealed class InstalledDrivers : IRegistrations
    {
        [System.Runtime.Versioning.SupportedOSPlatform("windows")]
        public IReadOnlyList<Driver> Read() =>
            ListRegistrations(Environment.Is64BitOperatingSystem, ReadRegistrations);
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    internal static IReadOnlyList<Driver> ListRegistrations(bool is64Bit,
        Func<RegistryView, string, IEnumerable<Driver>> read)
    {
        var result=new List<Driver>();
        foreach(var view in is64Bit ? new[]{RegistryView.Registry32,RegistryView.Registry64} : new[]{RegistryView.Registry32})
        foreach(var api in new[]{"04.04","05.00"})
            result.AddRange(read(view, api));
        return result;
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static IEnumerable<Driver> ReadRegistrations(RegistryView view, string api)
    {
        using var root=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,view);
        using var key=root.OpenSubKey("SOFTWARE\\PassThruSupport."+api);
        return ReadRegistrationTree(view, api, key, parent => parent.GetSubKeyNames(),
            (parent, name) => parent.OpenSubKey(name), (child, field) => child.GetValue(field));
    }

    // Only the opened child belongs to this reader. The caller owns the root.
    internal static IReadOnlyList<Driver> ReadRegistrationTree<TKey>(RegistryView view, string api, TKey? parent,
        Func<TKey,string[]> names, Func<TKey,string,TKey?> open, Func<TKey,string,object?> value)
        where TKey : class, IDisposable
    {
        return ReadEntries(parent is null ? null : names(parent), name =>
        {
            using var item = open(parent!, name);
            return item is null ? null : Registration(view, api, name, field => value(item, field));
        });
    }

    // Materialize while the parent is open. An individual registration may
    // have disappeared between listing its name and opening the child.
    internal static IReadOnlyList<Driver> ReadEntries(string[]? names,
        Func<string, Driver?> read)
    {
        var entries = new List<Driver>();
        if (names is null) return entries;
        foreach (var name in names)
            if (read(name) is { } driver) entries.Add(driver);
        return entries;
    }

    internal static Driver Registration(RegistryView view, string api, string name, Func<string,object?> read)
    {
        string Get(string key) => read(key)?.ToString() ?? "";
        var path = Environment.ExpandEnvironmentVariables(Get("FunctionLibrary")).Trim().Trim('"');
        var exists = File.Exists(path);
        string label = Get("Name");
        return new($"{view}:{api}:{name}", label.Length > 0 ? label : name,
            Get("Vendor"), view.ToString(), api, path, exists, exists ? PeArchitecture(path) : "unbekannt");
    }
    public static string PeArchitecture(string path)
    {
        try {
            using var f=File.OpenRead(path); using var b=new BinaryReader(f);
            if(b.ReadUInt16()!=0x5A4D) return "unbekannt";
            f.Position=0x3c; var offset=b.ReadInt32();
            if(offset<0 || offset>f.Length-6) return "unbekannt";
            f.Position=offset; if(b.ReadUInt32()!=0x4550) return "unbekannt";
            return b.ReadUInt16() switch {0x014c=>"x86",0x8664=>"x64",0xaa64=>"arm64",_=>"unbekannt"};
        } catch(IOException) {return "unbekannt";} catch(UnauthorizedAccessException) {return "unbekannt";}
    }
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int Open(IntPtr name,out uint device);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int Close(uint device);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] internal delegate int ReadVersion(uint device,IntPtr firmware,IntPtr dll,IntPtr api);
    internal delegate bool ExportLookup(nint image, string name, out nint address);
    internal static readonly ExportLookup NativeExport = NativeLibrary.TryGetExport;
    private static readonly Func<nint,PassThruAbi.Ioctl> BindIoctl = Marshal.GetDelegateForFunctionPointer<PassThruAbi.Ioctl>;

    internal static nint? FindExport(nint image, string name, ExportLookup lookup) =>
        lookup(image, name, out var address) ? address : null;

    internal static ReadProbeVoltage? VoltageReader(nint image, ExportLookup lookup, Func<nint,PassThruAbi.Ioctl> bind)
    {
        if (FindExport(image, "PassThruIoctl", lookup) is not { } pointer) return null;
        var ioctl = bind(pointer);
        return device =>
        {
            int status = ioctl(device, 0x03, IntPtr.Zero, out var millivolts);
            return (status, millivolts);
        };
    }

    internal static void RequireWindows(bool windows, string message)
    {
        if (!windows) throw new PlatformNotSupportedException(message);
    }

    // Only READ_VBATT is permitted here; no CAN channel or ECU access.
    public static ProbeResult Probe(string id)=>Probe(id,null,null);

    public static ProbeResult Probe(string id,string? expectedSha256,string? expectedLibraryPath)
    {
        ProbeDriverBinding.ValidateExpectation(expectedSha256,expectedLibraryPath);
        RequireWindows(OperatingSystem.IsWindows(), "J2534-Probe benötigt Windows.");
        var driver = SelectProbeDriver(Discover(), id, RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant());
        // Serialize access even across separately started local processes.
        return OBDetektiv.Core.AdapterAccess.Run("Eine andere OBDetektiv-Probe läuft bereits.", () =>
        {
            // Hold the checked file open for reading across the subsequent native load.
            using var checkedFile=File.OpenRead(driver.LibraryPath);
            var inspection=DriverInspection.InspectOpened(driver,checkedFile);
            var binding = RequireProbeInspection(driver, inspection, expectedSha256, expectedLibraryPath);
            var lib = LoadInspected(driver,inspection,checkChannel:false);
            try {
                T Export<T>(string name) where T:Delegate => Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(lib,name));
                var open=Export<Open>("PassThruOpen");var close=Export<Close>("PassThruClose");var version=Export<ReadVersion>("PassThruReadVersion");
                return AdapterProbeSequence.Run("hardware-probe",id,
                    ()=>{int status=open(IntPtr.Zero,out var device);return (status,device);},
                    device=>close(device),device=>ReadNativeVersions(version,device),
                    () => VoltageReader(lib, NativeExport, BindIoctl), WorkerStageJournal.Record) with{DriverSha256=binding.Sha256};
            } finally {NativeLibrary.Free(lib);}
        });
    }
    internal static Driver SelectProbeDriver(IEnumerable<Driver> registrations, string id, string arch)
    {
        var driver=registrations.SingleOrDefault(x=>x.Id==id) ?? throw new ArgumentException("Treiber-ID nicht gefunden.");
        if(driver.Api!="04.04") throw new NotSupportedException("Nur J2534 04.04 wird in dieser Version geöffnet.");
        if(!driver.FileExists || !Path.IsPathFullyQualified(driver.LibraryPath)) throw new FileNotFoundException("Registrierte Treiber-DLL fehlt oder Pfad ist relativ.");
        if(driver.Architecture!=arch) throw new InvalidOperationException($"DLL: {driver.Architecture}; Prozess: {arch}. CLI in passender Architektur veröffentlichen.");
        return driver;
    }

    internal static ProbeDriverBinding RequireProbeInspection(Driver driver, DriverInspectionResult inspection,
        string? expectedSha256, string? expectedLibraryPath)
    {
        if(!inspection.ProbeCandidate)throw new InvalidOperationException("Statische DLL-Prüfung für die Adapterprobe nicht bestanden. "+DriverInspection.Summary(inspection));
        var binding=ProbeDriverBinding.FromInspection(driver,inspection);
        binding.RequireExpected(expectedSha256,expectedLibraryPath);
        if (inspection.LoaderEvidence is not null && (expectedSha256 is null || expectedLibraryPath is null))
            throw new InvalidOperationException("GD101 V2.3 benötigt SHA-256 und DLL-Pfad aus der registrierten Treiberprüfung.");
        return binding;
    }

    internal static bool RequiresVerifiedLoad(DriverInspectionResult inspection, bool checkChannel)
    {
        if (inspection.LoaderEvidence != Gd101LoaderReview.Evidence) return false;
        if (checkChannel && inspection.SandboxObservation is null)
            throw new InvalidOperationException("GD101 V2.3 · Dateibefund stimmt nicht mit den zehn geprüften Exporten überein.");
        return true;
    }

    private static readonly Action<nint,bool> VerifyImage = Gd101LoaderReview.VerifyLoadedImage;
    private static readonly Action<nint> FreeImage = NativeLibrary.Free;

    // Both callers keep the inspected file open through the entire native operation.
    internal static nint LoadInspected(Driver driver,DriverInspectionResult inspection,bool checkChannel) =>
        LoadInspected(inspection, checkChannel,
            () => NativeLibrary.Load(driver.LibraryPath),
            () => NativeLibrary.Load(driver.LibraryPath, typeof(Drivers).Assembly,
                DllImportSearchPath.UseDllDirectoryForDependencies | DllImportSearchPath.System32),
            VerifyImage, FreeImage);

    // Ownership transfers to the caller only after all required checks have passed.
    internal static nint LoadInspected(DriverInspectionResult inspection, bool checkChannel,
        Func<nint> load, Func<nint> loadRestricted, Action<nint,bool> verify, Action<nint> free)
    {
        if (!RequiresVerifiedLoad(inspection, checkChannel)) return load();
        var image = loadRestricted();
        try { verify(image, checkChannel); return image; }
        catch { free(image); throw; }
    }

    internal static ProbeVersionReading ReadNativeVersions(ReadVersion version,uint device)
    {
        var firmware=Marshal.AllocHGlobal(256);var dll=IntPtr.Zero;var api=IntPtr.Zero;
        try
        {
            dll=Marshal.AllocHGlobal(256);api=Marshal.AllocHGlobal(256);
            var zero=new byte[256];
            foreach(var buffer in new[]{firmware,dll,api})Marshal.Copy(zero,0,buffer,256);
            int status=version(device,firmware,dll,api);
            return status==0?new(status,Decode(firmware),Decode(dll),Decode(api)):new(status,"","","");
        }
        finally
        {
            Marshal.FreeHGlobal(firmware);
            if(dll!=IntPtr.Zero)Marshal.FreeHGlobal(dll);
            if(api!=IntPtr.Zero)Marshal.FreeHGlobal(api);
        }
    }
    private static string Decode(IntPtr p) {var bytes=new byte[256];Marshal.Copy(p,bytes,0,bytes.Length);var n=Array.IndexOf(bytes,(byte)0);return Encoding.ASCII.GetString(bytes,0,n<0?bytes.Length:n);}
}
