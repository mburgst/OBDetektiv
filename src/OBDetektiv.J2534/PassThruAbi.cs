using System.Runtime.InteropServices;
namespace OBDetektiv.J2534;

// 04.04 uses 32-bit unsigned long on both Windows architectures.
internal static class PassThruAbi
{
    [StructLayout(LayoutKind.Sequential)] internal struct Msg
    {
        public uint ProtocolId,RxStatus,TxFlags,Timestamp,DataSize,ExtraDataIndex;
        [MarshalAs(UnmanagedType.ByValArray,SizeConst=4128)] public byte[] Data;
        public static Msg Create(params byte[] data){var m=new Msg{ProtocolId=6,TxFlags=0x40,DataSize=(uint)data.Length,Data=new byte[4128]};data.CopyTo(m.Data,0);return m;}
    }
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] internal delegate int Open(IntPtr name,out uint device);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] internal delegate int Close(uint device);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] internal delegate int Connect(uint device,uint protocol,uint flags,uint baud,out uint channel);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] internal delegate int Disconnect(uint channel);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] internal delegate int Filter(uint channel,uint type,ref Msg mask,ref Msg pattern,ref Msg flow,out uint id);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] internal delegate int Transfer(uint channel,ref Msg msg,ref uint count,uint timeout);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] internal delegate int Ioctl(uint device,uint id,IntPtr input,out uint value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] internal delegate int CanFilter(uint channel,uint type,ref Msg mask,ref Msg pattern,IntPtr flow,out uint id);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] internal delegate int StopFilter(uint channel,uint id);
}
