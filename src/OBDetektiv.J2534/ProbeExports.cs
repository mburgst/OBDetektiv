using System.Reflection.PortableExecutable;
using System.Text;

namespace OBDetektiv.J2534;

public sealed record ProbeExport(string Name,bool Required,string State)
{
    public int? Rva { get; init; }
}
public sealed record CanExport(string Name,string State,int? Rva);
public sealed record CanExportReview(string State,IReadOnlyList<CanExport> Entries)
{
    public bool LiveAllowed => false;
    public bool AbiVerified => false;
    public string Limit => "Statische PE-Dateidaten. Ein früherer Ladebefund wird separat ausgewiesen. ABI, Adapter und Audi-Kanal bleiben ungeprüft.";
}
public sealed record ProbeExportReview(string State,IReadOnlyList<ProbeExport> Entries)
{
    public bool RequiredPresent=>State=="read"&&ProbeExports.HasRequired(Entries);
}

// Reads PE metadata only. In particular, forwarders are reported but never resolved.
internal static class ProbeExports
{
    private static readonly string[] Required=["PassThruOpen","PassThruClose","PassThruReadVersion"];
    private static readonly string[] Names=[..Required,"PassThruIoctl"];
    private static readonly string[] ChannelNames=["PassThruConnect","PassThruDisconnect","PassThruStartMsgFilter",
        "PassThruStopMsgFilter","PassThruWriteMsgs","PassThruReadMsgs"];

    internal static bool HasRequired(IReadOnlyList<ProbeExport> entries)=>Required.All(name=>
        entries.Count(x=>x.Name==name&&x.State is "named" or "forwarded")==1);

    public static ProbeExportReview Inspect(PEReader pe)
    {
        var (state,entries)=Read(pe,Names);
        return new(state,Array.AsReadOnly(entries.Select(x=>new ProbeExport(x.Name,Required.Contains(x.Name),x.State){Rva=x.Rva}).ToArray()));
    }

    // Keep channel metadata separate. It cannot grant or revoke a probe.
    public static CanExportReview InspectCan(PEReader pe)
    {
        var (state,entries)=Read(pe,ChannelNames);
        return new(state,Array.AsReadOnly(entries));
    }

    private static (string State,CanExport[] Entries) Read(PEReader pe,string[] requested)
    {
        int nameLength=requested.Max(x=>x.Length)+1;
        var states=new Dictionary<string,CanExport>(StringComparer.Ordinal);
        (string,CanExport[]) Result(string state,string fallback) =>
            (state,requested.Select(name=>state=="read" && states.TryGetValue(name,out var found)
                ? found : new CanExport(name,fallback,null)).ToArray());
        var directory=pe.PEHeaders.PEHeader?.ExportTableDirectory??default;
        if(directory.RelativeVirtualAddress==0&&directory.Size==0)return Result("read","missing");
        try
        {
            if(directory.Size<40)throw new BadImageFormatException();
            var header=pe.GetSectionData(directory.RelativeVirtualAddress).GetReader(20,20);
            int addressCount=header.ReadInt32(),nameCount=header.ReadInt32();
            int addressRva=header.ReadInt32(),nameRva=header.ReadInt32(),ordinalRva=header.ReadInt32();
            if(addressCount is <0 or >65536||nameCount is <0 or >65536||nameCount>0&&addressCount==0)
                throw new BadImageFormatException();
            if(nameCount==0)return Result("read","missing");
            if(addressRva<=0||nameRva<=0||ordinalRva<=0)throw new BadImageFormatException();
            var addresses=pe.GetSectionData(addressRva).GetReader(0,addressCount*4);
            var names=pe.GetSectionData(nameRva).GetReader(0,nameCount*4);
            var ordinals=pe.GetSectionData(ordinalRva).GetReader(0,nameCount*2);
            for(int i=0;i<nameCount;i++)
            {
                var name=pe.GetSectionData(names.ReadInt32());
                int ordinal=ordinals.ReadUInt16();
                if(name.Length==0||ordinal>=addressCount)throw new BadImageFormatException();
                var prefix=name.GetContent(0,Math.Min(name.Length,nameLength)).AsSpan();
                int end=prefix.IndexOf((byte)0);
                if(end<=0)continue;
                string text=Encoding.ASCII.GetString(prefix[..end]);
                if(!requested.Contains(text,StringComparer.Ordinal))continue;
                addresses.Offset=ordinal*4;
                int target=addresses.ReadInt32();
                string state=Target(pe,directory,target);
                if(!states.TryAdd(text,new(text,state,target>0 ? target : null)))throw new BadImageFormatException();
            }
            return Result("read","missing");
        }
        catch(Exception ex) when(ex is BadImageFormatException or ArgumentOutOfRangeException or OverflowException)
        {
            return Result("invalid","unavailable");
        }
    }

    private static string Target(PEReader pe,DirectoryEntry directory,int address)
    {
        if(address==0)return "missing";
        if(address<0)return "invalid-target";
        long offset=(long)address-directory.RelativeVirtualAddress;
        if(offset<0||offset>=directory.Size)
        {
            int index=pe.PEHeaders.GetContainingSectionIndex(address);
            if(index<0)return "invalid-target";
            var section=pe.PEHeaders.SectionHeaders[index];
            if(!section.SectionCharacteristics.HasFlag(SectionCharacteristics.MemExecute)||section.SizeOfRawData<0)
                return "invalid-target";
            long sectionOffset=(long)address-section.VirtualAddress;
            // A virtual address can be inside an executable section without any corresponding file bytes.
            if(sectionOffset>=section.SizeOfRawData&&sectionOffset<section.VirtualSize)
                return "virtual-executable-target";
            return pe.GetSectionData(address).Length>0?"named":"invalid-target";
        }
        var data=pe.GetSectionData(address);
        if(data.Length==0)return "invalid-target";
        int length=(int)Math.Min(Math.Min(directory.Size-offset,data.Length),4096);
        var target=data.GetContent(0,length).AsSpan();
        int end=target.IndexOf((byte)0);
        int dot=target.IndexOf((byte)'.');
        return dot>0&&dot+1<end?"forwarded":"invalid-target";
    }

}
