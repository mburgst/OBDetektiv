using OBDetektiv.Core;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using static OBDetektiv.J2534.PassThruAbi;

namespace OBDetektiv.J2534;

public sealed record Tp20AbiResult(string Address,string Scenario,string Architecture,int MessageSize,
    string[] Calls,int[] SupplyMv,int Sent,int Received,bool Closed,string[] Errors,Tp20Observation? Observation)
{
    public string Source => "simulation";
    public bool LiveAllowed => false;
    public bool Complete => Errors.Length==0 && Closed && Observation?.Dialogue?.Complete==true;
}

// Local reverse P/Invoke functions exercise the actual StdCall marshalling boundary.
// No DLL discovery, vendor symbols, serial interface or native library loading.
public static class Tp20NativeLab
{
    internal sealed class Fixture(string address,string scenario)
    {
        internal readonly Tp20Frame[] Frames=Gd101Tp20Lab.LongSample(address).Frames;
        internal readonly List<string> Calls=[];
        internal int Index,Time,Sent,Received,VoltageCount,FilterCount,ActiveId;
        internal bool Is(string fault)=>scenario==fault;
        internal void RequireComplete()
        {
            if (Index!=Frames.Length || ActiveId!=0) throw new IOException("incomplete-fixture");
        }
        internal int Step(string step)
        {
            Calls.Add(step);
            return Is(step) || Is("cleanup") && step is "read" or "stop-filter" or "disconnect" or "close" ? 7 : 0;
        }
    }

    [ThreadStatic] private static Fixture? current;
    private static Fixture F => current!;
    private static T Callback<T>(string name) where T:Delegate
    {
        var method=typeof(Tp20NativeLab).GetMethod(name,BindingFlags.Static|BindingFlags.NonPublic)!;
        return Marshal.GetDelegateForFunctionPointer<T>(method.MethodHandle.GetFunctionPointer());
    }
    private static readonly Tp20Functions Functions=new(
        Callback<Open>(nameof(Start)),Callback<Close>(nameof(Finish)),Callback<Ioctl>(nameof(Supply)),
        Callback<Connect>(nameof(Link)),Callback<Disconnect>(nameof(Unlink)),Callback<CanFilter>(nameof(FilterOn)),
        Callback<StopFilter>(nameof(FilterOff)),Callback<Transfer>(nameof(Transmit)),Callback<Transfer>(nameof(Receive)));

    public static Tp20AbiResult Run(string address,string scenario="ok")=>Run(address,scenario,out _);

    internal static Tp20AbiResult Run(string address,string scenario,out Tp20Frame[] frames)
    {
        if (scenario is not ("ok" or "open" or "close" or "voltage" or "drop" or "connect" or "disconnect" or
            "filter" or "switch" or "stop-filter" or "write" or "write-count" or "read" or "read-count" or
            "timeout" or "late" or "wrong-id" or "echo" or "iso" or "setup" or "sequence" or "ack" or "cleanup"))
            throw new ArgumentException("Unbekannter TP-ABI-Testfall.");

        var f=new Fixture(address,scenario);
        var session=new Tp20CanSession(Functions,()=>f.Time);
        Tp20Observation? observation=null;
        string[] errors=[];
        WithFixture(f, () =>
        {
            try
            {
                var capture=session.Rehearse(address);
                f.RequireComplete();
                observation=Tp20Observation.Inspect(capture);
            }
            catch (IOException ex) { errors=[ex.Message]; }
            catch (AggregateException ex) { errors=ex.Flatten().InnerExceptions.Select(e=>e.Message).ToArray(); }
        });
        frames=session.RecordedFrames;
        return new(address,scenario,RuntimeInformation.ProcessArchitecture.ToString(),Marshal.SizeOf<Msg>(),
            f.Calls.ToArray(),session.Supply.ToArray(),f.Sent,f.Received,session.Closed,errors,observation);
    }

    internal static void WithFixture(Fixture fixture, Action operation)
    {
        if (current!=null) throw new InvalidOperationException("Verschachtelter Test.");
        current=fixture;
        try { operation(); }
        finally { current=null; }
    }

    // Only blittable callback arguments. Inspect byte offsets independently from the managed Msg layout.
    private const int Device=41,Channel=42;
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvStdcall)])]
    private static int Start(nint name,nint id)
    {
        if (name!=0 || id==0) return 4;
        Marshal.WriteInt32(id,Device);
        return F.Step("open");
    }
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvStdcall)])]
    private static int Finish(uint id)=>id==Device ? F.Step("close") : 4;
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvStdcall)])]
    private static int Supply(uint id,uint code,nint input,nint output)
    {
        if (id!=Device || code!=3 || input!=0 || output==0) return 4;
        Marshal.WriteInt32(output,++F.VoltageCount==2 && F.Is("drop") ? 11790 : 12500);
        return F.Step("voltage");
    }
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvStdcall)])]
    private static int Link(uint id,uint protocol,uint flags,uint baud,nint channel)
    {
        if (id!=Device || protocol!=5 || flags!=0 || baud!=500000 || channel==0) return 4;
        Marshal.WriteInt32(channel,Channel);
        return F.Step("connect");
    }
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvStdcall)])]
    private static int Unlink(uint channel)=>channel==Channel ? F.Step("disconnect") : 4;

    private static bool Header(nint m,int id,int size) => m!=0 && Marshal.ReadInt32(m)==5 &&
        Marshal.ReadInt32(m,4)==0 && Marshal.ReadInt32(m,8)==0 && Marshal.ReadInt32(m,16)==size &&
        Marshal.ReadInt32(m,20)==0 && Marshal.ReadInt16(m,24)==0 &&
        Marshal.ReadByte(m,26)==id>>8 && Marshal.ReadByte(m,27)==(id&255);

    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvStdcall)])]
    private static int FilterOn(uint channel,uint type,nint mask,nint pattern,nint flow,nint filter)
    {
        if (channel!=Channel || type!=1 || flow!=0 || filter==0 || F.ActiveId!=0 || F.FilterCount>=2) return 4;
        int expected=F.Frames[F.FilterCount==0 ? 1 : 3].CanId;
        if (!Header(mask,0x7FF,4) || !Header(pattern,expected,4)) return 4;
        int rc=F.Step(F.FilterCount==0 ? "filter" : "switch");
        if (rc!=0) return rc;
        F.ActiveId=expected;
        Marshal.WriteInt32(filter,++F.FilterCount);
        return 0;
    }
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvStdcall)])]
    private static int FilterOff(uint channel,uint filter)
    {
        if (channel!=Channel || filter!=F.FilterCount || F.ActiveId==0) return 4;
        F.ActiveId=0;
        return F.Step("stop-filter");
    }

    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvStdcall)])]
    private static int Transmit(uint channel,nint msg,nint count,uint timeout) =>
        TransferFrame(channel,msg,count,timeout,true);
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvStdcall)])]
    private static int Receive(uint channel,nint msg,nint count,uint timeout) =>
        TransferFrame(channel,msg,count,timeout,false);

    private static int TransferFrame(uint channel,nint msg,nint count,uint timeout,bool tx)
    {
        // Never propagate a managed exception through the unmanaged call boundary.
        try
        {
            if (channel!=Channel || msg==0 || count==0 || Marshal.ReadInt32(count)!=1 ||
                timeout!=100 || F.ActiveId==0 || F.Index>=F.Frames.Length) return 4;
            var frame=F.Frames[F.Index];
            if (frame.Direction!=(tx ? "tx" : "rx")) return 4;
            int rc=F.Step(tx ? "write" : "read");
            if (rc!=0) return rc;
            var bytes=DiagnosticHex.Parse(frame.Hex,8);
            int size=bytes.Length+4;
            F.Time=frame.ElapsedUs;
            if (tx)
            {
                if (!Header(msg,frame.CanId,size)) return 4;
                for (int i=0;i<bytes.Length;i++)
                    if (Marshal.ReadByte(msg,28+i)!=bytes[i]) return 4;
                if (F.Is("write-count")) Marshal.WriteInt32(count,0);
                F.Sent++;
            }
            else
            {
                if (F.ActiveId!=frame.CanId) return 4;
                if (F.Is("timeout")) { Marshal.WriteInt32(count,0); return 16; }
                if (F.Is("late")) F.Time+=101000;
                if (F.Is("read-count")) Marshal.WriteInt32(count,2);
                if (F.Is("setup") && F.Index==1) bytes[1]=0xD6;
                if (F.Is("ack") && F.Index==5) bytes[0]=0xB2;
                if (F.Is("sequence") && F.Index==7) bytes[0]=0x22;
                Marshal.WriteInt32(msg,0,F.Is("iso") ? 6 : 5);
                Marshal.WriteInt32(msg,4,F.Is("echo") ? 1 : 0);
                Marshal.WriteInt32(msg,12,F.Time);
                Marshal.WriteInt32(msg,16,size);
                Marshal.WriteInt32(msg,20,size);
                Marshal.WriteByte(msg,26,(byte)(frame.CanId>>8));
                Marshal.WriteByte(msg,27,(byte)(frame.CanId+(F.Is("wrong-id") ? 1 : 0)));
                Marshal.Copy(bytes,0,msg+28,bytes.Length);
                F.Received++;
            }
            F.Index++;
            return 0;
        }
        catch { return 7; }
    }
}
