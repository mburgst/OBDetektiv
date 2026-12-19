using System.Reflection;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using OBDetektiv.Core;
using OBDetektiv.J2534;
using static OBDetektiv.J2534.PassThruAbi;

// Test executable only. No path, command, target address or scenario from the user.
if (!OperatingSystem.IsWindows() || args.Length!=0) return 2;
var expected=Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>()
    .Single(a=>a.Key=="FixtureHash").Value;
if (expected is not {Length:64}) return 2;
string path=Path.Combine(AppContext.BaseDirectory,"OBDetektiv.SyntheticCan.dll");
using var locked=File.OpenRead(path);
if (Convert.ToHexString(SHA256.HashData(locked))!=expected) return 3;
locked.Position=0;
using (var pe=new PEReader(locked,PEStreamOptions.LeaveOpen))
{
    if (pe.PEHeaders.PEHeader is not { AddressOfEntryPoint:0, ImportTableDirectory.Size:0,
            DelayImportTableDirectory.Size:0, ThreadLocalStorageTableDirectory.Size:0 }) return 4;
}
var module=NativeLibrary.Load(path);
try
{
    T Resolve<T>(string name) where T:Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(module,name));
    var begin=Resolve<Begin>("FixtureBegin");
    var time=Resolve<Counter>("FixtureTime");
    var done=Resolve<Counter>("FixtureDone");
    var api=new Tp20Functions(Resolve<Open>("PassThruOpen"),Resolve<Close>("PassThruClose"),
        Resolve<Ioctl>("PassThruIoctl"),Resolve<Connect>("PassThruConnect"),Resolve<Disconnect>("PassThruDisconnect"),
        Resolve<CanFilter>("PassThruStartMsgFilter"),Resolve<StopFilter>("PassThruStopMsgFilter"),
        Resolve<Transfer>("PassThruWriteMsgs"),Resolve<Transfer>("PassThruReadMsgs"));
    string[][] errors=[
        [],["voltage-out-of-range"],["timeout"],["invalid-envelope"],
        ["read-0x00000007","stop-filter-0x00000007","disconnect-0x00000007","close-0x00000007"],
        ["switch-0x00000007"],["write-count"],["read-count"]
    ];
    int[] counts=[18,4,1,1,1,2,0,1];
    for(uint i=0;i<errors.Length;i++)
    {
        if (begin(i)!=0) throw new InvalidDataException("Fixture refused reset");
        var session=new Tp20CanSession(api,()=>time());
        string[] actual=[];
        Tp20Observation? observation=null;
        try { observation=Tp20Observation.Inspect(session.Rehearse("19")); }
        catch (IOException e) { actual=[e.Message]; }
        catch (AggregateException e) { actual=e.Flatten().InnerExceptions.Select(x=>x.Message).ToArray(); }
        if (done()!=1 || session.Closed!=(i!=4) || session.RecordedFrames.Length!=counts[i] ||
            !errors[i].Order().SequenceEqual(actual.Order()) ||
            (i==0 ? observation is not {Dialogue.Complete:true,PartCandidate:"DEMO0000019",Service:"1A 9B",LiveAllowed:false}
                : observation!=null))
            throw new InvalidDataException($"Native fixture {i} failed: {string.Join(", ",actual)}");
        Console.WriteLine($"PASS: {RuntimeInformation.ProcessArchitecture} simulation {i} / {counts[i]} frames / {string.Join(", ",actual)}");
    }
    return 0;
}
finally { NativeLibrary.Free(module); }

[UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int Begin(uint scenario);
[UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int Counter();
