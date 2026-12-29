using OBDetektiv.Core;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using static OBDetektiv.J2534.PassThruAbi;

namespace OBDetektiv.J2534;

// Only Tp20NativeLab supplies these functions. No resolver for vendor libraries,
// no external capture, driver path, user-defined message or target byte.
internal sealed record Tp20Functions(Open Open, Close Close, Ioctl Ioctl, Connect Connect, Disconnect Disconnect,
    CanFilter Filter, StopFilter Stop, Transfer Write, Transfer Read);

internal sealed class Tp20CanSession(Tp20Functions api, Func<int> elapsedUs)
{
    private const uint Can=5, PassFilter=1, BudgetMs=100;
    private readonly List<Tp20Frame> frames=[];
    private uint channel;
    private uint device;
    private int mv;
    private Tp20Capture template=null!;
    internal List<int> Supply { get; }=[];
    internal Tp20Frame[] RecordedFrames => frames.ToArray();
    internal bool Closed { get; private set; }

    private static void Check(int rc,string phase)
    {
        if (rc!=0) throw new IOException($"{phase}-0x{rc:X8}");
    }

    private void Voltage()
    {
        Check(api.Ioctl(device,3,IntPtr.Zero,out uint value),"voltage");
        Supply.Add(checked((int)value));
        if (value is <11800 or >15500) throw new IOException("voltage-out-of-range");
        mv=(int)value;
    }

    internal static Msg Message(uint id, ReadOnlySpan<byte> payload=default)
    {
        if (payload.Length>8) throw new InvalidDataException("can-size");
        var data=new byte[4128];
        BinaryPrimitives.WriteUInt32BigEndian(data,id);
        payload.CopyTo(data.AsSpan(4));
        return new(){ProtocolId=Can,DataSize=(uint)payload.Length+4,Data=data};
    }

    private T Filtered<T>(int expectedId,string phase,Func<T> body) => DriverLifecycle.Resource(
        () => {
            var mask=Message(0x7FF);
            var pattern=Message((uint)expectedId);
            Check(api.Filter(channel,PassFilter,ref mask,ref pattern,IntPtr.Zero,out var filter),phase);
            return filter;
        }, filter=>Check(api.Stop(channel,filter),"stop-filter"), _=>body());

    private int Time(int start)
    {
        int now=elapsedUs();
        if (now<start || now-start>BudgetMs*1000 || now>5_000_000) throw new IOException("deadline");
        return now;
    }

    private void Send(int id,params byte[] bytes)
    {
        var msg=Message((uint)id,bytes);
        uint count=1;
        int start=elapsedUs();
        Check(api.Write(channel,ref msg,ref count,BudgetMs),"write");
        if (count!=1) throw new IOException("write-count");
        frames.Add(new(Time(start),"tx",id,Convert.ToHexString(bytes)));
    }

    private byte[] Receive(int id)
    {
        var msg=new Msg { ProtocolId=Can,Data=new byte[4128] };
        uint count=1;
        int start=elapsedUs();
        int rc=api.Read(channel,ref msg,ref count,BudgetMs);
        int now=Time(start);
        if (count==0 && rc is 0 or 9 or 16) throw new IOException("timeout");
        Check(rc,"read");
        if (count!=1) throw new IOException("read-count");
        var frame=Tp20CanEnvelope.Extract(msg.ProtocolId,msg.RxStatus,msg.DataSize,msg.ExtraDataIndex,msg.Data,now,id)
            ?? throw new IOException("invalid-envelope");
        frames.Add(frame);
        return DiagnosticHex.Parse(frame.Hex,8);
    }

    private Tp20Capture Capture() => template with {Voltage=mv/1000m,Frames=frames.ToArray(),Closed=Closed};

    // Reuse the same protocol checks as file review before advancing the dialogue.
    private Tp20Report Prefix()
    {
        var r=Gd101Tp20.Review(Capture());
        if (r.State!="incomplete" || r.FramesChecked!=frames.Count) throw new IOException(r.State);
        return r;
    }

    internal Tp20Capture Rehearse(string address)
    {
        RequireLayout(Marshal.SizeOf<Msg>(), Marshal.OffsetOf<Msg>(nameof(Msg.Data)));
        template=Gd101Tp20Lab.Sample(address);
        int dest=template.Destination!.Value;
        // Only a built-in synthetic route can reach this point.
        var request=DiagnosticHex.Parse(template.Frames[0].Hex,7);
        DriverLifecycle.Resource(
            ()=> { Check(api.Open(IntPtr.Zero,out device),"open"); return device; },
            d=> { Check(api.Close(d),"close"); Closed=true; },
            d=> {
                Voltage();
                return DriverLifecycle.Resource(
                    ()=> { Check(api.Connect(d,Can,0,500000,out channel),"connect"); return channel; },
                    ch=>Check(api.Disconnect(ch),"disconnect"),
                    _=> {
                        int answer=0x200+dest;
                        var setup=Filtered(answer,"filter",()=> {
                            Send(0x200,request);
                            Receive(answer);
                            return Prefix();
                        });
                        var (rx, tx) = RequireChannel(setup);
                        return Filtered(rx,"switch",()=>Exchange(rx,tx));
                    });
            });
        return Capture();
    }

    internal static void RequireLayout(int size, nint offset)
    {
        if (size != 4152 || offset != 24) throw new InvalidOperationException("abi-layout");
    }

    internal static (int Rx, int Tx) RequireChannel(Tp20Report setup)
    {
        if (setup.TesterRx is not int rx || setup.TesterTx is not int tx)
            throw new IOException("setup-incomplete");
        return (rx, tx);
    }

    internal static void RequireTiming(byte[]? parameters)
    {
        // Only this timing profile belongs to the built-in simulation.
        if (parameters is not [0xA1,4,0x8A,0xFF,0x41,0xFF]) throw new IOException("timing-profile");
    }

    private bool Exchange(int rx,int tx)
    {
        Send(tx,0xA0,4,0x8A,0xFF,0x0A,0xFF);
        var parameters=Receive(rx);
        Prefix();
        RequireTiming(parameters);
        Voltage();
        Send(tx,0x10,0,2,0x1A,0x9B);
        Receive(rx);
        Prefix();

        var data=new List<string>();
        for (int i=0;i<32;i++)
        {
            var part=Receive(rx);
            int op=part[0]>>4;
            if (op>3 || (part[0]&15)!=(i&15)) throw new IOException("sequence-error");
            data.Add(Convert.ToHexString(part));
            var assembled=Tp20Offline.Decode(string.Join('\n',data));
            bool end=(op&1)!=0;
            if (assembled.Outcome!=(end ? "assembled" : "incomplete")) throw new IOException(assembled.Outcome);
            Prefix();
            if (op<2)
            {
                Send(tx,(byte)(0xB0|((i+1)&15)));
                Prefix();
            }
            if (!end) continue;
            Send(tx,0xA8);
            Receive(rx);
            var r=Gd101Tp20.Review(Capture());
            if (!r.Disconnected) throw new IOException(r.State);
            return true;
        }
        throw new IOException("frame-budget");
    }
}
