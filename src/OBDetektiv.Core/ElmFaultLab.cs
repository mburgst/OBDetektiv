using System.Text;

namespace OBDetektiv.Core;

public sealed record ElmFaultTrial(string Scenario,ElmFaultResult Result,string[] Commands,bool Passed);

public static class ElmFaultLab
{
    // Independent wire expectations, including expected stop point. No serial implementation in this lab.
    private const string Sequence="ATI ATRV ATD ATM0 ATTP6 ATDPN ATCAF1 ATFCSM0 ATCFC1 ATH1 ATSH7E0 ATCRA7E8 0100 ATRV 03 07 0A";
    private const int Full=17;
    // Count is the position of the scripted reply. Sent is the expected number of commands
    // (default: Count when the reply stops the run, otherwise the full sequence).
    // Pending/Permanent are the expected states of 07 and 0A ("-" = not sent).
    internal sealed record Scenario(string Id,string At,int Count,string Reply,string Expected,string[]? Codes=null,
        int Sent=0,string Pending="ok",string Permanent="ok",string[]? PendingCodes=null);
    private static readonly Scenario[] Cases=[
        new("stored","03",15,"7E8 06 43 02 01 33 04 20 00","ok",["P0133","P0420"]),
        new("empty","03",15,"7E8 02 43 00 00 00 00 00 00","ok",[]),
        new("multi","03",15,"7E8 10 0A 43 04 01 33 04 20\r7E8 21 01 00 03 00 00 00 00","ok",["P0133","P0420","P0100","P0300"]),
        new("compact","03",15,"7e80443010133","ok",["P0133"]),
        new("low","ATRV",2,"11.79V","voltage-out-of-range"),
        new("drop","ATRV",14,"11.79V","voltage-out-of-range"),
        new("identity","ATI",1,"OTHER","identity-invalid"),
        new("setup","ATTP6",5,"?","unsupported"),
        new("auto","ATDPN",6,"A6","setup"),
        new("filter","ATCRA7E8",12,"ERROR","setup"),
        new("route","0100",13,"7E9 06 41 00 BE 3F B8 13 00","invalid"),
        new("bitmap","0100",13,"7E8 06 41 00 00 00 00 00 00","route-invalid"),
        new("no-route","0100",13,"NO DATA","no-data"),
        new("no-data","03",15,"NO DATA","no-data"),
        new("timeout","03",15,"","timeout"),
        new("negative","03",15,"7E8 03 7F 03 22 00 00 00 00","rejected"),
        new("unsupported","03",15,"7E8 03 7F 03 11 00 00 00 00","unsupported"),
        new("pending","03",15,"7E8 03 7F 03 78 00 00 00 00","pending"),
        new("wrong","03",15,"7E9 02 43 00","invalid"),
        new("split","03",15,"7E8 02 4 3 00","invalid"),
        new("no-prompt","03",15,"7E8 02 43 00","incomplete"),
        new("no-header","03",15,"43 00","invalid"),
        new("zero-code","03",15,"7E8 04 43 01 00 00","invalid"),
        new("mixed","03",15,"7E8 02 43 00\r7E9 02 43 00","invalid"),
        new("count","03",15,"7E8 02 43 02","invalid"),
        new("sequence","03",15,"7E8 10 08 43 03 01 33 04 20\r7E8 22 01 00","invalid"),
        new("truncated","03",15,"7E8 10 08 43 03 01 33 04 20","invalid"),
        new("extra","03",15,"7E8 02 43 00\r>7E8 02 43 00","invalid"),
        new("overrun","03",15,new string('X',4096),"incomplete"),
        new("lost","0100",13,"","interrupted"),
        new("close","03",15,"7E8 02 43 00","close-failed"),
        new("pending-codes","07",16,"7E8 04 47 01 01 33","ok",[],PendingCodes:["P0133"]),
        new("pending-multi","07",16,"7E8 10 08 47 03 01 33 04 20\r7E8 21 01 00 00 00 00 00 00","ok",[],PendingCodes:["P0133","P0420","P0100"]),
        new("pending-unsupported","07",16,"7E8 03 7F 07 11 00 00 00 00","ok",[],Pending:"unsupported"),
        new("pending-silent","07",16,"NO DATA","ok",[],Pending:"no-data"),
        new("pending-timeout","07",16,"","ok",[],Sent:16,Pending:"timeout",Permanent:"-"),
        new("pending-busy","07",16,"7E8 03 7F 07 78 00 00 00 00","ok",[],Sent:16,Pending:"pending",Permanent:"-"),
        new("pending-wrong","07",16,"7E8 02 43 00","ok",[],Sent:16,Pending:"invalid",Permanent:"-"),
        new("permanent-codes","0A",17,"7E8 04 4A 01 04 20","ok",[]),
        new("permanent-unsupported","0A",17,"7E8 03 7F 0A 12 00 00 00 00","ok",[],Permanent:"unsupported"),
        new("permanent-silent","0A",17,"NO DATA","ok",[],Permanent:"no-data")
    ];

    public static IEnumerable<string> Names=>Cases.Select(c=>c.Id);
    internal static Scenario FindScenario(string name) => Cases.SingleOrDefault(x=>x.Id==name)??throw new ArgumentException("Unbekannter ELM-Fehlerspeichertest.");

    public static ElmFaultTrial Run(string name)
    {
        var scenario = FindScenario(name);
        var link=new Link(scenario);
        var trace=ElmFaults.Run(link,"DEMO",true);
        var result=ElmFaults.Review(trace,true);
        var passed = Matches(scenario, result, link.Commands, link.Closed);
        return new(name,result,link.Commands.ToArray(),passed);
    }

    internal static bool Matches(Scenario scenario, ElmFaultResult result, IReadOnlyList<string> commands, int closed)
    {
        int sent=scenario.Sent>0?scenario.Sent:scenario.Expected is "ok" or "close-failed"?Full:scenario.Count;
        var extra=result.Additional??[];
        bool Mode(string command,string expected,string[]? codes)
        {
            var m=extra.SingleOrDefault(x=>x.Command==command);
            if(expected=="-")return m==null;
            if(m==null || m.State!=expected || m.CapturedUtc!=null)return false;
            return expected=="ok"?m.Report is {Source:"simulation"} r && r.Codes.SequenceEqual(codes??[]):m.Report==null;
        }
        bool modes=result.State=="close-failed"?result.Additional==null:
            sent<16?extra.Length==0:
            Mode("07",scenario.Pending,scenario.PendingCodes) &&
            Mode("0A",scenario.Permanent,scenario.Id=="permanent-codes"?["P0420"]:null);
        return closed==1 && commands.SequenceEqual(Sequence.Split(' ').Take(sent)) &&
            result.State==scenario.Expected && result.CapturedUtc==null && modes &&
            (scenario.Codes==null?result.Report==null:
                result.Report is {Source:"simulation"} report && report.Codes.SequenceEqual(scenario.Codes));
    }

    private sealed class Link(Scenario scenario):IElmFaultLink
    {
        private Queue<byte> _bytes=new();
        public List<string> Commands {get;}=[];
        public int Closed {get;private set;}
        public long Milliseconds {get;private set;}
        public void Open(){}
        public void Close(){Closed++;if(scenario.Id=="close")throw new IOException();}
        public void Wait()=>Milliseconds+=10;
        public int ReadAvailableByte()=>_bytes.TryDequeue(out var b)?b:-1;
        public void Send(ElmRequest request)=>Reply(request==ElmRequest.Identify?"ATI":"ATRV");
        public void Send(ElmFaultStep step)=>Reply(ElmFaults.Command(step));
        private void Reply(string command)
        {
            Commands.Add(command);
            if(scenario.Id=="lost" && command=="0100")throw new IOException();
            string response=command==scenario.At && Commands.Count==scenario.Count?scenario.Reply:command switch
            {
                "ATI"=>"ELM327 v1.3a","ATRV"=>"12.56V","ATDPN"=>"6",
                "0100"=>"7E8 06 41 00 BE 3F B8 13 00","03"=>"7E8 02 43 00",
                "07"=>"7E8 02 47 00","0A"=>"7E8 02 4A 00",_=>"OK"
            };
            string end=scenario.Id=="no-prompt" && command=="03"?"\r":"\r\r>";
            if(response.Length>0)_bytes=new Queue<byte>(Encoding.ASCII.GetBytes(command+"\r\n"+response+end));
        }
    }
}
