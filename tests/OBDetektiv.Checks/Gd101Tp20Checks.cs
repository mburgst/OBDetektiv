using OBDetektiv.Core;
using OBDetektiv.J2534;
using System.Buffers.Binary;

internal static class Gd101Tp20Checks
{
    internal static void Run(Action<bool,string> check)
    {
        void Test(bool ok,string name) => check(ok,"GD101 TP20 " + name);
        var plan = Gd101Tp20.Plan();
        Test(plan.Select(p=>p.Address).SequenceEqual(["19","03","16"]) &&
            plan.All(t=>!t.LiveAllowed && t.Missing.Contains("tp-destination")) &&
            plan[1].Evidence=="different-variant-BA","comparison is never authorization");

        Test(plan.All(t => t.Candidate.Contains("TP 2.0") && t.AdapterPath.Contains("GD101") &&
            t.Q5Destination == "unverified" && t.Q5IdentityRequest == "unverified") &&
            (plan[0] with { Address = "unknown" }).ComparisonOnly == "Kein Vergleich.",
            "Transport descriptions cannot assign a route to an unknown module");
        foreach (var t in plan)
        {
            var c = Gd101Tp20Lab.Sample(t.Address);
            var r = Gd101Tp20.Parse(ReportJson.Serialize(c));
            Test(!r.LiveAllowed && r.Complete && r.Source=="simulation" && r.Address==t.Address &&
                r.SetupReplyId==0x200+c.Destination && r.TesterTx==c.Frames[2].CanId &&
                r.TesterRx==c.Frames[3].CanId && r.FramesChecked==11 &&
                r.Reply?.Outcome=="positive-option-unverified",t.Address+" complete synthetic channel");
            // Deliver the five ECU frames through a simulated J2534 buffer and switch
            // the expected receive ID after setup. Never call a vendor API.
            var raw = c.Frames.ToArray();
            for(int i=1;i<raw.Length;i++)
            {
                var f = raw[i];
                if(f.Direction!="rx") continue;
                var data = new byte[4128];
                BinaryPrimitives.WriteUInt32BigEndian(data,(uint)f.CanId);
                var b = Convert.FromHexString(f.Hex.Replace(" ",""));
                b.CopyTo(data,4);
                uint size = (uint)b.Length+4;
                int expected = (i==1 ? r.SetupReplyId : r.TesterRx)!.Value;
                raw[i] = Tp20CanEnvelope.Extract(5,0,size,size,data,f.ElapsedUs,expected)!;
                Test(raw[i]!=null && Tp20CanEnvelope.Extract(6,0,size,size,data,0,expected)==null &&
                    Tp20CanEnvelope.Extract(5,1,size,size,data,0,expected)==null &&
                    Tp20CanEnvelope.Extract(5,0,size,size,data,0,expected+1)==null &&
                    Tp20CanEnvelope.Extract(5,0,size,size-1,data,0,expected)==null,
                    t.Address+" raw CAN frame "+i);
            }
            Test(Gd101Tp20.Review(c with {Frames=raw})==r,t.Address+" raw CAN replay");
        }
        Test(Tp20CanEnvelope.Extract(5,0,5,5,[0,0,1,1],0,257)==null &&
            Tp20CanEnvelope.Extract(5,0,13,13,new byte[13],0,257)==null &&
            Tp20CanEnvelope.Extract(5,0,5,5,[0,0,8,1,0],0,2049)==null,"buffer bounds and 11 bit");

        var s = Gd101Tp20Lab.Sample("19");
        var f0 = s.Frames;
        Tp20Capture Change(int index,string? hex=null,int? id=null,int? us=null)
        {
            var frames = f0.ToArray();
            var old = frames[index];
            frames[index] = old with { Hex=hex??old.Hex, CanId=id??old.CanId, ElapsedUs=us??old.ElapsedUs };
            return s with { Frames=frames };
        }
        void Stop(Tp20Capture capture,string state)
        {
            var r = Gd101Tp20.Review(capture);
            Test(!r.LiveAllowed && !r.Complete && r.State==state &&
                 (state is not ("route-open" or "supply-open" or "voltage-out-of-range") || r.FramesChecked==0),
                state+" got "+r.State);
        }
        Stop(s with { Destination=null },"route-open");
        Stop(s with { RouteEvidence=null },"route-open");
        Stop(s with { Voltage=null },"supply-open");
        Stop(s with { Voltage=11.79m },"voltage-out-of-range");
        Stop(s with { Voltage=15.51m },"voltage-out-of-range");
        Stop(Change(0,"19 C0 00 10 60 03 01"),"invalid-setup");
        foreach (var request in new[] { "59 C0 00 10 60 08 01", "59 C0 00 10 60 03 00", "59 C0 00 11 60 03 01",
            "59 C1 00 10 60 03 01", "59 C0 01 10 60 03 01", "59 C0 00 10" })
            Stop(Change(0,request),"invalid-setup");
        foreach (var reply in new[] { "00 D0 60 02 40 07 01", "00 D0 60 08 40 07 01", "00 D1 60 03 40 07 01",
            "01 D0 60 03 40 07 01", "00 D0 60 03" })
            Stop(Change(1,reply),"invalid-setup");
        foreach (var parameters in new[] { "A1 04 8A FF 0A FF", "A0 10 8A FF 0A FF", "A0 04 8A 00 0A FF",
            "A0 04 8A FF 0A 00", "A0 04 8A FF C1 FF", "A0 04 8A" })
            Stop(Change(2,parameters),"parameters");
        Stop(Change(4,"11 00 02 1A 89"),"wrong-command");
        Stop(Change(4,"10 01 02 1A 89"),"wrong-command");
        Stop(Change(4,"10 00 01 1A 89"),"wrong-command");
        Stop(Change(9,"A3"),"disconnect-failed");
        Stop(Change(1,id:0x219),"wrong-channel");
        Stop(Change(1,"00 D6 00 00 00 00 01"),"setup-rejected");
        Stop(Change(1,"00 D0 60 03 60 03 01"),"invalid-setup");
        Stop(Change(1,"00 D0 60 03 40 17 01"),"invalid-setup");
        Stop(Change(1,"00 D0 61 03 40 07 01"),"invalid-setup");
        Stop(Change(1,"00 D0 60 03 40 07 02"),"invalid-setup");
        Stop(Change(2,id:0x7E0),"wrong-channel");
        Stop(Change(2,"A0 04 01 FF 0A FF"),"parameters");
        Stop(Change(3,"A1 00 8A FF 41 FF"),"parameters");
        Stop(Change(4,"10 00 02 10 89"),"wrong-command");
        Stop(Change(4,"10 00 02 1A 80"),"wrong-command");
        Stop(Change(4,"10 00 03 22 F1 87"),"wrong-command");
        Stop(Change(5,"91"),"invalid-ack");
        Stop(Change(2,"A0 04 14 FF 01 FF"),"ack-timeout");
        Stop(Change(2,"A0 01 8A FF 0A FF"),"block-error");
        Stop(Change(6,id:0x7E8),"wrong-channel");
        Stop(Change(7,"12 4F 2D 41"),"sequence-error");
        Stop(Change(7,"11 4F 2D"),"length-error");
        Stop(Change(7,us:18500),"gap");
        Stop(Change(8,"B1"),"invalid-ack");
        Stop(Change(10,"A3"),"disconnect-failed");
        Stop(s with {Closed=false},"close-failed");
        Stop(s with {Frames=[..f0,f0[^1]]},"extra-frames");
        for (int i=0;i<f0.Length;i++) Stop(s with {Frames=f0[..i]},"incomplete");
        foreach (var (hex,state) in new[]{("7F 1A 78","pending"),("7F 1A 31","negative"),("7F 22 31","unrelated")})
            Stop(s with {Frames=[..f0[..6],f0[6] with {Hex="10 00 03 "+hex},f0[8] with {Hex="B1"},..f0[9..]]},state);
        var manual = s with {Source="manual-unverified",VehicleAlias="privat",CapturedAt=DateTimeOffset.UnixEpoch.AddDays(10)};
        var report = Gd101Tp20.Parse(ReportJson.Serialize(manual));
        Test(report.Source==manual.Source && report.VehicleAlias==manual.VehicleAlias && report.CapturedAt==manual.CapturedAt &&
            !report.LiveAllowed && report.RouteEvidence==manual.RouteEvidence,"manual metadata");
        var json=ReportJson.Serialize(s);
        foreach (var bad in new[]{json.Insert(1,"\"liveAllowed\":true,"),json.Insert(1,"\"SOURCE\":\"simulation\","),
            ReportJson.Serialize(s with {Transport="iso15765"}),ReportJson.Serialize(s with {Source="verified"}),
            ReportJson.Serialize(s with {Address="01"}),ReportJson.Serialize(Change(1,id:2048)),
            ReportJson.Serialize(Change(1,us:-1)),ReportJson.Serialize(Change(2,us:5)),
            ReportJson.Serialize(Change(1,"001122334455667788")),ReportJson.Serialize(s with { Frames=Enumerable.Repeat(f0[0],129).ToArray() })})
        {
            bool refused=false;
            try { Gd101Tp20.Parse(bad); } catch(InvalidDataException) { refused=true; }
            Test(refused,"invalid import rejected");
        }
    }
}
