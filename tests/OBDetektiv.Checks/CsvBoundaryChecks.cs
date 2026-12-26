using OBDetektiv.Core;
using System.Text.Json.Nodes;

internal static class CsvBoundaryChecks
{
    internal static void Run(Action<bool,string> check)
    {
        void Invalid(Action action,string reason)
        {
            try { action(); }
            catch (InvalidDataException) { check(true,reason);return; }
            check(false,reason);
        }

        var time = DateTimeOffset.Parse("2025-12-01T10:00:00+01:00");
        var column = new CsvColumn("n","rpm","rpm");
        var map = new CsvMapping("autodiag.csv-mapping.v1",";",".","t","elapsed-seconds",time,[column]);
        foreach(var bad in new CsvMapping[] {
            null!, map with { Schema="other" }, map with { Separator=" " },map with { DecimalSeparator=":" },
            map with { TimeHeader=" " }, map with { TimeHeader=new string('x',201) },map with { TimeFormat="guess" },
            map with { Columns=null! }, map with { Columns=[] }, map with { Columns=[null!] },
            map with { Columns=Enumerable.Repeat(column,ObdMode01.Live(true).Count+1).ToArray() },
            map with { Start=null }, map with { Start=default(DateTimeOffset) },
            map with { Columns=[column with {Header="t"}] },map with { Columns=[column with {Header=" "}] },
            map with { Columns=[column with {Header=new string('n',201)}] },
            map with { Columns=[column,column with {Header="other"}] },
            map with { Columns=[column with {Metric="other"}] },map with { Columns=[column with {Unit="°C"}] } })
            Invalid(()=>ExternalMeasurements.Validate(bad),"Invalid CSV mapping is refused before parsing");

        foreach(string csv in new[] { null!, "", "one", "t;t", "t; ", "t;"+new string('a',201), "t;n\u0000",
            "t;n\n1;2;3", "t;n\n1;\"unterminated","t;n\n1;\"ok\"x","t;n\n1;3\"4",
            new string('a',65537),new string(';',128),new string('ä',ExternalMeasurements.MaxBytes/2+1) })
            Invalid(()=>ExternalMeasurements.Preview(csv,";"),"CSV header, row and byte bounds");
        foreach(var (sep,limit) in new[]{(":",1),(";",0),(",",11)})
            Invalid(()=>ExternalMeasurements.Preview("t;n",sep,limit),"Reject invalid preview configuration");
        var preview = ExternalMeasurements.Preview("\uFEFFt;n\n\n0;\"a;\"\"b\"\"\"\n\n1;2\nbad",";",2);
        check(preview.Rows.Count==2 && preview.Rows[0][1]=="a;\"b\"" && preview.Headers[0]=="t","Quoted CSV, BOM, empty lines and preview cutoff");

        foreach(var row in new[]{"-1;1","604801;1","1;Infinity","0;NaN","x;12","1;1e300","1;1,2","1;2;3","2;3\n1;3"})
            Invalid(()=>ExternalMeasurements.Parse("t;n\n"+row,map),"Invalid elapsed time or number "+row.Replace('\n',' '));
        Invalid(()=>ExternalMeasurements.Parse("x;n\n1;2",map),"Reject unmapped time header");
        Invalid(()=>ExternalMeasurements.Parse("t;x\n1;2",map),"Reject unmapped value header");
        Invalid(()=>ExternalMeasurements.Parse("t;n\n"+string.Concat(Enumerable.Repeat("0;2\n",Telemetry.MaxFrames+1)),map),"Limit CSV recording length");
        Invalid(()=>ExternalMeasurements.Units("unregistered"),"No assumed unit for an unknown metric");
        var extremes=ExternalMeasurements.Parse("t;n\n0;0\n\n604800;",map);
        check(extremes.Frames[1].CapturedAt-extremes.Frames[0].CapturedAt==TimeSpan.FromDays(7) &&
            extremes.Frames[0].Values.Single(x=>x.Id=="rpm").Value==0 &&
            extremes.Frames[1].Values.Single(x=>x.Id=="rpm") is { Value:null,Quality:"external-missing" },"CSV endpoints distinguish zero from missing");
        foreach(var (key,unit,value,expected) in new (string,string,string,double)[] {
            ("coolant","°F","32",0),("iat","°F","212",100),("ambient","°F","-40",-40),("oil","°F","68",20),
            ("baro","mbar","1000",100),("baro","bar","1",100),("rail","MPa","10",100),("rail","kPa","500",5),
            ("speed","mph","10",16.09344),("rpm","rpm","1234",1234),("map","bar-absolute","2",200),
            ("map","mbar-absolute","2100",210),("voltage","mV","12500",12.5),("maf","kg/h","36",10) })
        {
            var config=map with {Columns=[new("n",key,unit)],Separator="\t",DecimalSeparator=","};
            var parsed=ExternalMeasurements.Parse("t\tn\n1,5\t"+value,config);
            var measured=parsed.Frames.Single().Values.Single(x=>x.Id==key);
            check(ExternalMeasurements.Units(key).Contains(unit) && measured.Value is {} v && Math.Abs(v-expected)<1e-8 &&
                measured.Quality=="external-unverified" && parsed.Frames.Single().CapturedAt==time.AddMilliseconds(1500),"Explicit conversion "+key+" "+unit);
        }

        var dir=Directory.CreateTempSubdirectory("obdetektiv-map-");
        try
        {
            var path=Path.Combine(dir.FullName,"mapping.json");
            var document=JsonNode.Parse(ReportJson.Serialize(map))!.AsObject();
            foreach(var start in new string?[]{null,"2026-03-01T10:00:00",""})
            {
                if (start=="") document.Remove("start"); else document["start"]=start;
                File.WriteAllText(path,document.ToJsonString());
                Invalid(()=>ExternalMeasurements.LoadMapping(path),"Reject implicit start offset in saved mapping");
            }
            File.WriteAllText(path,"null");
            Invalid(()=>ExternalMeasurements.LoadMapping(path),"Reject missing mapping object");
            using(var stream=File.Create(path)) stream.SetLength(ExternalMeasurements.MaxBytes+1);
            Invalid(()=>ExternalMeasurements.LoadMapping(path),"Reject oversized mapping");
            Invalid(()=>ExternalMeasurements.ReadSnapshot(path),"Reject oversized CSV before materializing the file");
        }
        finally { dir.Delete(true); }
    }
}
