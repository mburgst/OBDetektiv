using OBDetektiv.Core;
using OBDetektiv.J2534;

internal static class OfflineStorageChecks
{
    internal static void Run(Action<bool, string> check)
    {
        void Reject(Action action, string reason)
        {
            try { action(); }
            catch (InvalidDataException) { check(true, reason); return; }
            throw new Exception("Unexpected acceptance: " + reason);
        }

        foreach (var (count, zoom, pan) in new (int, int, double)[] {
            (0,1,0), (Telemetry.MaxFrames+1,1,0), (2,3,0), (2,1,-1), (2,1,double.NaN), (2,1,101) })
            Reject(() => MeasurementWorkbench.Window(count, zoom, pan), "Invalid window bounds");
        foreach (var (first, last, position) in new (int, int, double)[] {
            (-1,1,0), (2,1,0), (0,Telemetry.MaxFrames,0), (0,1,-1), (0,1,double.NaN), (0,1,101) })
            Reject(() => MeasurementWorkbench.CursorIndex(first, last, position), "Invalid cursor bounds");
        foreach (int zoom in new[] {1,2,5,10})
        {
            int n = Telemetry.MaxFrames;
            var left = MeasurementWorkbench.Window(n, zoom, 0);
            var right = MeasurementWorkbench.Window(n, zoom, 100);
            check(left.First == 0 && right.Last == n-1 && left.Last == right.Last-right.First &&
                MeasurementWorkbench.CursorIndex(right.First, right.Last, 100)==right.Last,
                "Both ends reachable at zoom " + zoom);
        }

        var demo = Telemetry.MakeDemo(3);
        var selection = new MeasurementSelection(0,2,0,2,["coolant","speed"],80,[new(1,"mark")]);
        foreach (var bad in new[] {
            selection with { First=-1 }, selection with { Last=3 }, selection with { First=2,Last=1 },
            selection with { CursorA=-1 }, selection with { CursorA=3 }, selection with { CursorB=-1 }, selection with { CursorB=3 },
            selection with { Metrics=null! }, selection with { Metrics=[] }, selection with { Metrics=["coolant","coolant"] },
            selection with { Metrics=["rpm","load","speed","coolant","voltage"] }, selection with { Metrics=["missing"] },
            selection with { Markers=[null!] }, selection with { Markers=[new(3,"mark")] },
            selection with { Markers=[new(0,"no\nline")] }, selection with { ManualReference=double.PositiveInfinity } })
            Reject(() => MeasurementWorkbench.Review(demo,bad), "Invalid measurement selection");

        var firstFrame = demo.Frames[0];
        var original = firstFrame.Values[0];
        TelemetryRecording Changed(Measurement changed) => demo with
        {
            Frames=[firstFrame with { Values=[changed,..firstFrame.Values.Skip(1)] }, ..demo.Frames.Skip(1)]
        };
        Reject(() => Telemetry.Validate(Changed(original with { Value=null })), "Missing synthetic value");
        Reject(() => Telemetry.Validate(Changed(original with { Quality="ok" })), "Simulation with real status");
        Reject(() => MeasurementWorkbench.ValidateRecording(Changed(original with { Value=MeasurementWorkbench.MaxMagnitude+1 })),
            "Finite outlier exceeds display range");

        var dossier = DiagnosticDossier.NewCruise(SignalMatrix.Template,"automatic");
        var archive = SignalObservationArchive.Attach(dossier,dossier,"first");
        var entry = archive.SignalArchive!.Single();
        foreach (var invalid in new[] { null!, entry with { Label=null! }, entry with { Label="" },
            entry with { Label=" spaced" }, entry with { Label="a\tb" }, entry with { Label="aktuell" },
            entry with { Label=new string('x',101) }, entry with { Source="different" }, entry with { Context="manual" },
            entry with { VehicleProfileId="other" }, entry with { Signals="" }, entry with { Signals=new string('x',16001) } })
            Reject(() => DiagnosticDossier.Review(archive with { SignalArchive=[invalid] }), "Invalid historical observation");

        var temp = Directory.CreateTempSubdirectory("OBDetektiv-inputs-");
        try
        {
            string FileInRoot(string name) => Path.Combine(temp.FullName,name);
            string file = FileInRoot("selection.json");
            File.WriteAllText(file, ReportJson.Serialize(selection));
            var review = MeasurementWorkbench.Review(demo, MeasurementWorkbench.LoadSelection(file));
            check(review.Tracks.Count==2 && review.Markers.Single().Label=="mark" &&
                review.Tracks[0].ManualReference==80 && review.Tracks[1].ManualReference==null, "Selection round trip");
            foreach (string text in new[] { "[]", "{}", "{\"first\":0,\"first\":1}", "{\"extra\":1}", new string(' ',65537) })
            {
                File.WriteAllText(file,text);
                Reject(() => MeasurementWorkbench.LoadSelection(file), "Malformed selection input");
            }
            File.WriteAllBytes(file,[0xC0,0x80]);
            Reject(() => Telemetry.Load(file), "Reject invalid UTF-8 before parsing telemetry");
            var exported = Changed(original with { Raw="=bad" });
            Telemetry.Csv(exported,file);
            check(File.ReadLines(file).Skip(1).First().EndsWith(';') && !File.ReadAllText(file).Contains("=bad"),
                "Raw CSV field excludes non-hex input");
            Telemetry.Csv(Changed(original with { Raw="aB01" }),file);
            check(File.ReadLines(file).Skip(1).First().EndsWith(";aB01",StringComparison.Ordinal), "Hex raw data preserved");
            var incomplete = demo with
            {
                Source=ExternalMeasurements.Source,
                Frames=[firstFrame with { Values=firstFrame.Values.Select(m => m with
                    { Value=null, Raw=null, Quality="external-missing" }).ToArray() }]
            };
            string export = FileInRoot("missing.csv");
            Telemetry.ExportCsv(incomplete,export);
            Telemetry.Csv(incomplete,file);
            foreach (string csv in new[] { file,export })
                check(File.ReadLines(csv).Skip(1).All(row => row.EndsWith(";;external-missing;",StringComparison.Ordinal)),
                    "Both CSV representations leave missing values blank");

            // Inert byte arrays only. The architecture hint alone never qualifies a file for a probe.
            string header = FileInRoot("headers.bin");
            var driver = new Driver("synthetic","file","test","none","04.04",header,false,"x64");
            check(DriverInspection.Inspect(driver) is { ProbeCandidate:false, DriverId:"synthetic", Sha256:null } &&
                DriverInspection.InspectFile(header) is { ProbeCandidate:false, Source:"offline-driver-file", DriverId:"" },
                "Missing registered and unregistered files return distinct unavailable results");
            byte[] data = new byte[70];
            void Write(int offset,int signature,ushort machine)
            {
                BitConverter.GetBytes(offset).CopyTo(data,60);
                BitConverter.GetBytes(signature).CopyTo(data,64);
                BitConverter.GetBytes(machine).CopyTo(data,68);
                File.WriteAllBytes(header,data);
            }
            Write(64,0x4550,0x14C);
            check(Drivers.PeArchitecture(header)=="unbekannt","Missing file signature");
            data[0]=0x4D; data[1]=0x5A;
            foreach (int offset in new[] { -1,65,int.MaxValue })
            {
                Write(offset,0x4550,0x14C);
                check(Drivers.PeArchitecture(header)=="unbekannt","Invalid header offset " + offset);
            }
            Write(64,0,0x14C);
            check(Drivers.PeArchitecture(header)=="unbekannt","Missing PE signature");
            foreach (var (machine,arch) in new (ushort,string)[] { (0x14C,"x86"), (0x8664,"x64"), (0xAA64,"arm64"), (0,"unbekannt") })
            {
                Write(64,0x4550,machine);
                check(Drivers.PeArchitecture(header)==arch && !DriverInspection.InspectFile(header).ProbeCandidate,
                    "Truncated file with architecture hint " + arch + " is never accepted");
            }
        }
        finally { temp.Delete(true); }
    }
}
