using System.Buffers.Binary;
using System.Text;

// Original PE metadata fixture. It has no entry point or callable test routines.
internal static class ProbePeFixture
{
    private const int OptionalHeader = 0x80 + 24, ExportData = 0x400, FirstName = 0x450;
    public const int FirstTarget=0x428,FirstOrdinal=0x470,ForwarderText=0x540;
    public static readonly string[] Names=["PassThruClose","PassThruIoctl","PassThruOpen","PassThruReadVersion"];

    // Vary only the synthetic table. No image is loaded and no exported function is invoked.
    internal static void VerifyTables(string path, Action<bool, string> check)
    {
        byte[] coff = new byte[64];
        BinaryPrimitives.WriteUInt16LittleEndian(coff, 0x014c);
        File.WriteAllBytes(path, coff);
        var obj = OBDetektiv.J2534.DriverInspection.InspectFile(path);
        using (var reader = new System.Reflection.PortableExecutable.PEReader(new MemoryStream(coff)))
            check(!obj.IsDll && !obj.ProbeCandidate && reader.PEHeaders.PEHeader == null &&
                OBDetektiv.J2534.ProbeExports.Inspect(reader).Entries.All(e => e.State == "missing"),
                "COFF without an optional header cannot provide DLL exports");

        foreach (string architecture in new[] { "x86", "x64", "arm64" })
        {
            int directory = OptionalHeader + (architecture == "x86" ? 96 : 112);
            var original = Create(architecture, Names);
            OBDetektiv.J2534.DriverInspectionResult Inspect(params (int Offset, int Value)[] edits)
            {
                var image = (byte[])original.Clone();
                foreach (var (offset, value) in edits)
                    BinaryPrimitives.WriteInt32LittleEndian(image.AsSpan(offset), value);
                File.WriteAllBytes(path, image);
                return OBDetektiv.J2534.DriverInspection.InspectFile(path);
            }

            var forwarded = Inspect((FirstTarget + 4, 0x1140), (ForwarderText, 0x00422e41)); // A.B
            check(forwarded.ProbeExports!.Entries.Single(e => e.Name == "PassThruIoctl").State == "forwarded",
                $"{architecture} forwarder has both library and target");
            var outside = Inspect((directory + 4, 0x240), (FirstTarget + 4, 0x1200));
        check(outside.ProbeExports!.Entries.Single(e => e.Name == "PassThruIoctl").State == "invalid-target",
            $"{architecture} forwarder in an enlarged directory beyond the section has no readable target");
        var incomplete = Inspect((FirstTarget + 4, 0x1140), (ForwarderText, 0x2e41)); // A.
            check(incomplete.ProbeExports!.Entries.Single(e => e.Name == "PassThruIoctl").State == "invalid-target",
                $"{architecture} forwarder needs a target after the separator");

            // The same export names in an executable cannot qualify it as a driver.
            var application = (byte[])original.Clone();
            BinaryPrimitives.WriteUInt16LittleEndian(application.AsSpan(OptionalHeader - 2), 0x0002);
            File.WriteAllBytes(path, application);
            var app = OBDetektiv.J2534.DriverInspection.InspectFile(path);
            check(!app.IsDll && app.PeArchitecture == architecture && app.Sha256 != null &&
                app.ProbeExports == null && app.CanExports == null && !app.ProbeCandidate,
                $"{architecture} non-library metadata cannot offer a probe");
            if (architecture == "x86")
            {
                var other = (byte[])original.Clone();
                BinaryPrimitives.WriteUInt16LittleEndian(other.AsSpan(OptionalHeader - 20), 0x01c4); // ARM Thumb-2
                File.WriteAllBytes(path, other);
                check(OBDetektiv.J2534.DriverInspection.InspectFile(path) is
                    { PeArchitecture: "unknown", IsDll: true, MatchesProcess: false, ProbeCandidate: false },
                    "Unsupported PE machine is distinct from a missing file");
            }

            foreach (var empty in new[] { Inspect((directory, 0), (directory + 4, 0)), Inspect((ExportData + 24, 0)) })
                check(empty.ProbeExports is { State: "read", RequiredPresent: false } probe &&
                    probe.Entries.All(e => e.State == "missing" && e.Rva == null) &&
                    empty.CanExports is { State: "read" } can && can.Entries.All(e => e.State == "missing"),
                    $"{architecture} accepts absent or unnamed exports as missing");

            foreach (var edit in new (int, int)[]
            {
                (directory + 4, 39),
                (ExportData + 20, -1), (ExportData + 20, 65537), (ExportData + 20, 0),
                (ExportData + 24, -1), (ExportData + 24, 65537),
                (ExportData + 28, 0), (ExportData + 32, 0), (ExportData + 36, 0),
                (FirstName, 0)
            })
            {
                var broken = Inspect(edit);
                check(broken.ProbeExports is { State: "invalid", RequiredPresent: false } probe &&
                    probe.Entries.All(e => e.State == "unavailable" && e.Rva == null) &&
                    broken.CanExports is { State: "invalid" } can &&
                    can.Entries.All(e => e.State == "unavailable" && e.Rva == null),
                    $"{architecture} rejects inconsistent export metadata at {edit}");
            }

            foreach (int target in new[] { -1, 0x0800, 0x1140, 0x117f })
                check(Inspect((FirstTarget, target)).ProbeExports is { State: "read", RequiredPresent: false } result &&
                    result.Entries.Single(e => e.Name == Names[0]).State == "invalid-target" &&
                    result.Entries.Count(e => e.State == "named") == Names.Length - 1,
                    $"{architecture} keeps an invalid target distinct from a missing export ({target})");
        }
    }

    public static byte[] Create(string architecture,params string[] exports)=>Create(architecture,0x200,0x200,exports);

    public static byte[] Create(string architecture,int codeVirtualSize,int codeRawSize,params string[] exports)
    {
        var image=new byte[0x800];
        const int pe=0x80,optional=OptionalHeader,edata=ExportData,exportRva=0x1000;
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
            U32(FirstName+4*i,exportRva+name-edata);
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
