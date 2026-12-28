using System.Reflection;
using System.Runtime.InteropServices;
using OBDetektiv.Core;
using OBDetektiv.J2534;

internal static class Tp20CallbackChecks
{
    // Same StdCall boundary as the simulation, with nullable pointers for malformed calls.
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int Start(nint name,nint id);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int Supply(uint id,uint code,nint input,nint output);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int Link(uint id,uint protocol,uint flags,uint baud,nint channel);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int Filter(uint channel,uint type,nint mask,nint pattern,nint flow,nint filter);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int Transfer(uint channel,nint msg,nint count,uint timeout);

    private static T Callback<T>(string name) where T:Delegate
    {
        var method = typeof(Tp20NativeLab).GetMethod(name,BindingFlags.NonPublic|BindingFlags.Static)!;
        return Marshal.GetDelegateForFunctionPointer<T>(method.MethodHandle.GetFunctionPointer());
    }

    internal static void Verify(Action<bool,string> check)
    {
        var f = new Tp20NativeLab.Fixture("19","ok");
        void Reject(int status, string reason) => check(status==4, "synthetic callback rejects "+reason);
        var open=Callback<Start>("Start");
        var close=Callback<PassThruAbi.Close>("Finish");
        var supply=Callback<Supply>("Supply");
        var link=Callback<Link>("Link");
        var disconnect=Callback<PassThruAbi.Disconnect>("Unlink");
        var filter=Callback<Filter>("FilterOn");
        var stop=Callback<PassThruAbi.StopFilter>("FilterOff");
        var send=Callback<Transfer>("Transmit");
        var receive=Callback<Transfer>("Receive");
        var buffers = new byte[2*4152+4];
        var pin = GCHandle.Alloc(buffers,GCHandleType.Pinned);
        try
        {
            nint msg=pin.AddrOfPinnedObject(), pattern=msg+4152, slot=pattern+4152;
            void Header(nint target,int id,int length)
            {
                Marshal.WriteInt32(target,5);
                Marshal.WriteInt32(target,16,length);
                Marshal.WriteByte(target,26,(byte)(id>>8));
                Marshal.WriteByte(target,27,(byte)id);
            }
            Tp20NativeLab.WithFixture(f, () =>
            {
                try { Tp20NativeLab.Run("19"); check(false,"nested fixture"); }
                catch (InvalidOperationException) { check(true,"nested fixture rejected"); }
                Reject(open(slot,slot),"device name");
                Reject(open(0,0),"missing device output");
                Reject(close(0),"invalid device");
                Reject(supply(0,3,0,slot),"voltage device");
                Reject(supply(41,0,0,slot),"voltage selector");
                Reject(supply(41,3,slot,slot),"voltage input");
                Reject(supply(41,3,0,0),"voltage output");
                Reject(link(0,5,0,500000,slot),"connect device");
                Reject(link(41,6,0,500000,slot),"protocol");
                Reject(link(41,5,1,500000,slot),"flags");
                Reject(link(41,5,0,250000,slot),"baud");
                Reject(link(41,5,0,500000,0),"channel output");
                Reject(disconnect(0),"invalid channel");
                Reject(filter(0,1,msg,pattern,0,slot),"filter channel");
                Reject(filter(42,0,msg,pattern,0,slot),"filter type");
                Reject(filter(42,1,msg,pattern,slot,slot),"flow control");
                Reject(filter(42,1,msg,pattern,0,0),"filter output");
                Reject(filter(42,1,0,pattern,0,slot),"absent mask");
                Header(msg,0x7ff,4);
                foreach(int offset in new[]{0,4,8,16,20,24,26,27})
                {
                    buffers[offset]^=1;
                    Reject(filter(42,1,msg,pattern,0,slot),"mask byte "+offset);
                    buffers[offset]^=1;
                }
                Reject(filter(42,1,msg,pattern,0,slot),"wrong pattern");
                Reject(stop(0,0),"stop channel");
                Reject(stop(42,1),"unknown filter");
                Reject(stop(42,0),"inactive filter");
                Reject(send(0,msg,slot,100),"write channel");
                Reject(send(42,0,slot,100),"write message");
                Reject(send(42,msg,0,100),"write count pointer");
                Reject(send(42,msg,slot,100),"zero count");
                Marshal.WriteInt32(slot,1);
                Reject(send(42,msg,slot,101),"timeout budget");
                Reject(send(42,msg,slot,100),"inactive receive filter");
                check(f.Calls.Count==0,"bad inputs do not enter a simulation step");

                Header(pattern,f.Frames[1].CanId,4);
                check(filter(42,1,msg,pattern,0,slot)==0,"install simulation filter");
                Reject(filter(42,1,msg,pattern,0,slot),"duplicate filter");
                Reject(receive(42,msg,slot,100),"out of sequence read");
                Reject(send(42,msg,slot,100),"wrong frame header");
                var frame=f.Frames[0];
                var payload=DiagnosticHex.Parse(frame.Hex,8);
                Header(msg,frame.CanId,4+payload.Length);
                payload.CopyTo(buffers,28);
                buffers[28]^=1;
                Reject(send(42,msg,slot,100),"changed payload");
                check(f.Index==0 && f.Sent==0 && f.Received==0,"no rejected frame advances the dialogue");
                buffers[28]^=1;
                check(send(42,msg,slot,100)==0,"expected frame still accepted");
                f.ActiveId++;
                Reject(receive(42,msg,slot,100),"wrong receive filter");
                f.Index=f.Frames.Length;
                Reject(receive(42,msg,slot,100),"exhausted sample");
                check(stop(42,1)==0,"remove active filter");
                f.FilterCount=2;
                Reject(filter(42,1,msg,pattern,0,slot),"third filter");
            });
        }
        finally { pin.Free(); }
        foreach (var (index,filterId) in new[]{(0,0),(f.Frames.Length,1)})
        {
            f.Index=index;
            f.ActiveId=filterId;
            try { f.RequireComplete(); check(false,"incomplete fixture"); }
            catch (IOException e) { check(e.Message=="incomplete-fixture","pending frames or active filter"); }
        }
        var result=Tp20NativeLab.Run("19");
        check(result.Complete && !(result with {Closed=false}).Complete &&
            !(result with {Observation=null}).Complete &&
            !(result with {Observation=result.Observation! with {Dialogue=null}}).Complete,
            "a fresh dialogue requires observed completion and cleanup");
    }
}
