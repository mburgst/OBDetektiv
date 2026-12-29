using static OBDetektiv.J2534.PassThruAbi;
using System.Diagnostics;
using System.Runtime.InteropServices;
using OBDetektiv.Core;
namespace OBDetektiv.J2534;

// Experimental SAE J1979 Mode 01 and confirmed DTC Mode 03, 11-bit ISO15765, 500 kbit/s.
// v0.4 also permits a single typed UDS identity or DTC-status request after PID 00.
// No raw command surface, address scan, session change or automatic fallback.
public static class StandardObd
{
    private const uint Iso15765=6;
    public static int NativeMessageSize=>Marshal.SizeOf<Msg>();
    public static TelemetryRecording ReadSnapshot(ProbeDriverBinding driver)=> (TelemetryRecording)Read(driver,false);
    public static ObdFaultReport ReadFaults(ProbeDriverBinding driver)=> (ObdFaultReport)Read(driver,true);
    public static UdsReadResult ReadEngineUds(ProbeDriverBinding driver,UdsReadOperation operation)=> (UdsReadResult)Read(driver,false,operation);
    public static RouteEvidence ReadRoute(ProbeDriverBinding driver)=> (RouteEvidence)Read(driver,false,routeOnly:true);
    private static object Read(ProbeDriverBinding binding,bool faultsOnly,UdsReadOperation? uds=null,bool routeOnly=false)
    {
        Drivers.RequireWindows(OperatingSystem.IsWindows(), "Windows erforderlich.");
        var d = SelectDriver(Drivers.Discover(), binding, RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant(), NativeMessageSize);
        return AdapterAccess.Run("Anderer OBDetektiv-Hardwarezugriff läuft.", () =>
        {
            using var checkedFile=File.OpenRead(d.LibraryPath);
            var inspection=DriverInspection.InspectOpened(d,checkedFile);
            binding.RequireInspection(d,inspection);
            var lib=Drivers.LoadInspected(d,inspection,checkChannel:true);
            try{
                T Export<T>(string n)where T:Delegate=>Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(lib,n));
                var api = new ChannelFunctions(Export<Open>("PassThruOpen"), Export<Close>("PassThruClose"),
                    Export<Connect>("PassThruConnect"), Export<Disconnect>("PassThruDisconnect"),
                    Export<Ioctl>("PassThruIoctl"), Export<Filter>("PassThruStartMsgFilter"),
                    Export<Transfer>("PassThruReadMsgs"), Export<Transfer>("PassThruWriteMsgs"));
                return RunChannel(api, faultsOnly, uds, routeOnly);
            }finally{NativeLibrary.Free(lib);}
        });
    }

    // Only Read binds a driver. Offline checks supply managed callbacks with synthetic handles.
    internal sealed record ChannelFunctions(Open Open, Close Close, Connect Connect, Disconnect Disconnect,
        Ioctl Ioctl, Filter Filter, Transfer Read, Transfer Write);

    internal static object RunChannel(ChannelFunctions api, bool faultsOnly, UdsReadOperation? uds, bool routeOnly)
    {
        uint OpenDevice()
        {
            Check(api.Open(IntPtr.Zero, out var device), "Open");
            return device;
        }
        return DriverLifecycle.Run<object>(
            () => WorkerStageJournal.Run(WorkerStage.Open, OpenDevice),
            device=>WorkerStageJournal.Run(WorkerStage.Close,()=>Check(api.Close(device),"Close")),
            device=>WorkerStageJournal.Run(WorkerStage.Voltage,()=>{
                var status = api.Ioctl(device, 3, IntPtr.Zero, out var mv);
                RequireSupply(status, mv);
            }),
            device=>WorkerStageJournal.Run(WorkerStage.Connect,()=>{Check(api.Connect(device,Iso15765,0,500000,out var channel),"Connect");return channel;}),
            channel=>WorkerStageJournal.Run(WorkerStage.Disconnect,()=>Check(api.Disconnect(channel),"Disconnect")),
            channel=>WorkerStageJournal.Run(WorkerStage.Filter,()=>{
                var mask=Msg.Create(255,255,255,255);var pattern=Msg.Create(0,0,7,0xE8);var flow=Msg.Create(0,0,7,0xE0);
                Check(api.Filter(channel,3,ref mask,ref pattern,ref flow,out _),"StartMsgFilter");
            }),
            channel=>WorkerStageJournal.Run<object>(WorkerStage.Exchange,()=>{
                // One outstanding request, physical engine candidate only. No raw public API.
                byte[]? Exchange(byte[] payload,Func<byte[],UdsReplyKind> classify,int budgetMs,RouteRecorder? trace=null){
                    var data=new byte[4+payload.Length];data[2]=7;data[3]=0xE0;payload.CopyTo(data,4);
                    var clock=Stopwatch.StartNew();
                    return EngineExchange.Run(
                        ()=>{var request=Msg.Create(data);uint n=1;int rc=api.Write(channel,ref request,ref n,300);return new DriverWrite(rc,n);},
                        timeout=>{var response=Msg.Create();uint n=1;int rc=api.Read(channel,ref response,ref n,timeout);return new DriverRead(rc,n,response.ProtocolId,response.RxStatus,response.DataSize,response.ExtraDataIndex,response.Data);},
                        ()=>clock.ElapsedMilliseconds, Thread.Sleep, classify,budgetMs,trace);
                }
                return ReadSession(Exchange,faultsOnly,uds,routeOnly);
            }));
    }

    // The test assembly supplies only a scripted exchange. The real channel is local to Read
    // and cannot be reached through this callback or via an imported recording.
    internal delegate byte[]? SessionExchange(byte[] payload, Func<byte[], UdsReplyKind> classify,
        int budgetMs, RouteRecorder? trace = null);

    internal static object ReadSession(SessionExchange exchange, bool faultsOnly, UdsReadOperation? uds, bool routeOnly)
    {
        byte[]? Query(byte? pid){
            if((pid is null)!=faultsOnly)throw new InvalidOperationException("Falscher Abfragemodus.");
            var service=(byte)(pid is null?3:1);
            var payload=pid is byte p?new byte[]{1,p}:new byte[]{3};
            var bytes=exchange(payload,b=>{
                if(b.Length==3&&b[0]==0x7F&&b[1]==service)return b[2]==0x78?UdsReplyKind.Pending:UdsReplyKind.Negative;
                if(b[0]==service+0x40&& (pid is null||(b.Length>=2&&b[1]==pid.Value)))return UdsReplyKind.Positive;
                return UdsReplyKind.Unrelated;
            },800);
            if(bytes is {Length:3}&&bytes[0]==0x7F)throw new IOException($"ECU lehnt Mode {service:X2} ab (NRC 0x{bytes[2]:X2}).");
            return bytes;
        }
        if(routeOnly){
            var trace=new RouteRecorder();
            var bytes=exchange([1,0],EngineExchange.ClassifyRoute,800,trace);
            return RouteCheck.Interpret(bytes,"obd-route-experimental") with {Timeline=trace.Finish()};
        }
        if(uds is UdsReadOperation operation){
            var bitmap=Query(0)??throw new TimeoutException("Motorroute nicht bestätigt (PID 00). Keine UDS-Anfrage gesendet.");
            _=ObdMode01.Supports(0,bitmap,1); // validates exact bitmap shape
            var bytes=exchange(UdsRead.Request(operation),b=>UdsRead.Classify(operation,b).Kind,4000)
                ??throw new TimeoutException("Keine finale UDS-Antwort; keine Aussage über Fehlerfreiheit. Keine Wiederholung.");
            return UdsRead.Interpret(operation,bytes,"uds-engine-experimental","11-bit CAN 7E0/7E8; VAG-Zuordnung unbestätigt");
        }
        if(faultsOnly){var payload=Query(null)??throw new TimeoutException("Keine positive Mode-03-Antwort; keine Aussage über Fehlerfreiheit.");return ObdFaults.Parse(payload,"obd-mode03-experimental","7E8");}
        var pages=new Dictionary<byte,byte[]>();var p0=Query(0)??throw new TimeoutException("Keine Antwort auf standardisierte Mode-01-PID-00-Abfrage. Kein weiterer Versuch.");pages[0]=p0;
        if(ObdMode01.Supports(0,p0,0x20)){var p20=Query(0x20)??throw new TimeoutException("PID-20-Bitmap fehlt.");pages[0x20]=p20;if(ObdMode01.Supports(0x20,p20,0x40))pages[0x40]=Query(0x40)??throw new TimeoutException("PID-40-Bitmap fehlt.");}
        var values=new List<Measurement>();bool stop=false;
        foreach(var p in ObdMode01.Pids){
            var page=(byte)((p.Id-1)/32*32);
            if(!pages.TryGetValue(page,out var bitmap)||!ObdMode01.Supports(page,bitmap,p.Id)){values.Add(ObdMode01.Missing(p,"unsupported"));continue;}
            if(stop){values.Add(ObdMode01.Missing(p,"no-response"));continue;}
            var bytes=Query(p.Id);var value=bytes is null?ObdMode01.Missing(p,"no-response"):ObdMode01.Decode(p,bytes);values.Add(value);if(value.Quality!="ok")stop=true;
        }
        return new TelemetryRecording("autodiag.telemetry.v1","obd-mode01-experimental","Nicht verifiziertes Fahrzeug (standardisierte Motor-PIDs)",[new(DateTimeOffset.UtcNow,values)]);
    }

    internal static Driver SelectDriver(IEnumerable<Driver> registrations, ProbeDriverBinding binding, string arch, int messageSize)
    {
        var d=registrations.SingleOrDefault(x=>x.Id==binding.DriverId)??throw new ArgumentException("Treiber nicht gefunden.");
        binding.RequireRegistration(d);
        RequireCompatible(d,arch,messageSize);
        return d;
    }

    internal static void RequireCompatible(Driver d,string arch,int messageSize)
    {
        if(d.Api!="04.04"||!d.FileExists||!Path.IsPathFullyQualified(d.LibraryPath)||d.Architecture!=arch)
            throw new InvalidOperationException("J2534 04.04, absoluter DLL-Pfad und passende Prozessarchitektur erforderlich.");
        if(messageSize!=4152)throw new InvalidOperationException("PASSTHRU_MSG Layout ungültig.");
    }

    internal static void RequireSupply(int status, uint mv)
    {
        Check(status,"READ_VBATT");
        if(mv<11800||mv>15500)throw new InvalidOperationException($"Versorgung {mv/1000.0:0.00#} V außerhalb der konservativen OBDetektiv-Freigabe (11,8–15,5 V).");
    }

    private static void Check(int rc,string name){if(rc!=0)throw new IOException($"J2534 {name}: 0x{rc:X8}");}
}
