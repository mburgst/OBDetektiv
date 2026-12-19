using System.Buffers.Binary;
using System.Text;

// Original PE metadata fixture. It has no entry point or callable test routines.
internal static class ProbePeFixture
{
    public const int FirstTarget=0x428,FirstOrdinal=0x470,ForwarderText=0x540;
    public static readonly string[] Names=["PassThruClose","PassThruIoctl","PassThruOpen","PassThruReadVersion"];

    public static byte[] Create(string architecture,params string[] exports)=>Create(architecture,0x200,0x200,exports);

    public static byte[] Create(string architecture,int codeVirtualSize,int codeRawSize,params string[] exports)
    {
        var image=new byte[0x800];
        const int pe=0x80,optional=pe+24,edata=0x400,exportRva=0x1000;
        bool pe32=architecture=="x86";
        int optionalSize=pe32?0xe0:0xf0;
        ushort machine=architecture switch{"x86"=>0x014c,"x64"=>0x8664,"arm64"=>0xaa64,_=>throw new ArgumentException(nameof(architecture))};
        U16(0,0x5a4d);U32(0x3c,pe);
        U32(pe,0x4550);U16(pe+4,machine);U16(pe+6,2);U16(pe+20,optionalSize);U16(pe+22,0x2002);
        U16(optional,pe32?0x10b:0x20b);
        U32(optional+32,0x1000);U32(optional+36,0x200);
        U32(optional+56,0x3000);U32(optional+60,0x400);U16(optional+68,3);
        int directories=optional+(pe32?96:112);
        U32(directories-4,16);
        U32(directories,exportRva);U32(directories+4,0x180);
        Section(optional+optionalSize,".edata",exportRva,edata,0x200,0x200,0x40000040);
        Section(optional+optionalSize+40,".text",0x2000,codeRawSize==0?0:0x600,codeVirtualSize,codeRawSize,0x60000020);

        U32(edata+16,1);
        U32(edata+20,exports.Length);U32(edata+24,exports.Length);
        U32(edata+28,exportRva+(FirstTarget-edata));U32(edata+32,exportRva+0x50);U32(edata+36,exportRva+0x70);
        int name=0x480;
        for(int i=0;i<exports.Length;i++)
        {
            U32(FirstTarget+4*i,0x2000+i);
            U32(0x450+4*i,exportRva+name-edata);
            U16(FirstOrdinal+2*i,i);
            name+=Encoding.ASCII.GetBytes(exports[i],image.AsSpan(name))+1;
        }
        return image;

        void U16(int position,int value)=>BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(position),(ushort)value);
        void U32(int position,int value)=>BinaryPrimitives.WriteInt32LittleEndian(image.AsSpan(position),value);
        void Section(int position,string name,int virtualAddress,int rawOffset,int virtualSize,int rawSize,int characteristics)
        {
            Encoding.ASCII.GetBytes(name,image.AsSpan(position));
            U32(position+8,virtualSize);U32(position+12,virtualAddress);U32(position+16,rawSize);U32(position+20,rawOffset);U32(position+36,characteristics);
        }
    }
}
