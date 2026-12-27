using OBDetektiv.Core;

internal static class OfflineFrameChecks
{
    internal static void Run(Action<bool,string> check)
    {
        void Reject<T>(Action action,string reason) where T:Exception
        {
            try { action(); }
            catch (T) { check(true,"Reject "+reason); return; }
            check(false,"Expected rejection of "+reason);
        }
        foreach(var value in new[]{null,"","  ","Z1","0","0102",new string('F',36)})
            Reject<InvalidDataException>(()=>DiagnosticHex.Parse(value!,1),"malformed one-byte field");
        foreach(var n in new[]{-1,256})
        {
            Reject<ArgumentOutOfRangeException>(()=>KwpOffline.Decode("identity",n,"5A00"),"KWP identifier "+n);
            Reject<ArgumentOutOfRangeException>(()=>FreezeFrameOffline.Decode(n,0,"4202000000"),"freeze PID "+n);
            Reject<ArgumentOutOfRangeException>(()=>FreezeFrameOffline.Decode(2,n,"4202000000"),"frame number "+n);
        }
        Reject<ArgumentException>(()=>FreezeFrameOffline.Decode(255,0,"42FF00"),"uncatalogued PID");
        foreach(var (hex,status) in new[]{("7F1A","invalid"),("7F2178","unrelated"),("7F1A78","pending"),
            ("7F1A11","negative"),("61","unrelated"),("5A","invalid"),("5A00","positive-option-unverified")})
            check(KwpOffline.Decode("identity",0x9B,hex).Outcome==status,"KWP identity "+status+" "+hex);
        foreach(var (hex,status) in new[]{("7F02","invalid"),("7F0178","unrelated"),("7F0278","pending"),
            ("7F0211","negative"),("4102","unrelated"),("4202","invalid"),("4201000000","unrelated"),
            ("4202010000","unrelated"),("4202000000","no-stored-frame-indicated"),("4202000001","positive"),
            ("4202000100","positive")})
            check(FreezeFrameOffline.Decode(2,0,hex).Outcome==status,"Freeze trigger "+status+" "+hex);
        foreach(var lines in new[]{null,"  \n",new string('1',32769),string.Concat(Enumerable.Repeat("10\n",1025))})
            Reject<InvalidDataException>(()=>Tp20Offline.Decode(lines!),"invalid TP input length");
        foreach (var (data,status) in new[]{("100001","invalid"),("100000AA","invalid"),("101000AA","invalid"),
            ("200002AA\n11","invalid"),("200001AA","length-error"),("2F0002AA\n10BB","assembled")})
            check(Tp20Offline.Decode(data).Outcome==status,"Segment length and rollover "+status);
        var dir=Directory.CreateTempSubdirectory("OBDetektiv-segments-");
        try
        {
            var path=Path.Combine(dir.FullName,"offline.txt");
            File.WriteAllText(path,"2F0002AA\n10BB");
            check(Tp20Offline.Load(path).PayloadHex=="AABB","Assembled file at sequence wrap");
            File.WriteAllText(path,new string('X',32769));
            Reject<InvalidDataException>(()=>Tp20Offline.Load(path),"oversized segment file");
        }
        finally { dir.Delete(true); }

        var c=Gd101Tp20Lab.Sample("03");
        foreach (var entry in Gd101Tp20.Plan())
            check(entry.ComparisonOnly.Length>0 && entry.Q5Destination=="unverified" &&
                entry.Q5IdentityRequest=="unverified" && !entry.LiveAllowed,"Comparison only for "+entry.Address);
        foreach(var bad in new Tp20Capture[]{ null!,c with {Schema="invalid"},c with {Source="live"},
            c with {VehicleAlias=""},c with {VehicleAlias="A "},c with {VehicleAlias="A\tB"},
            c with {VehicleAlias=new string('x',65)},c with {RouteEvidence=new string('x',161)},
            c with {CapturedAt=default},c with {CapturedAt=DateTimeOffset.UtcNow.AddDays(1)},
            c with {Destination=0},c with {Destination=256},c with {Address="01"},c with {Transport="unknown"},
            c with {Frames=null!},c with {Frames=Enumerable.Repeat(c.Frames[0],129).ToArray()} })
            Reject<InvalidDataException>(()=>Gd101Tp20.Review(bad),"invalid synthetic capture header or bounds");
        var first=c.Frames[0];
        foreach(var f in new Tp20Frame[]{ null!,first with {ElapsedUs=-1},first with {ElapsedUs=5000001},
            first with {CanId=0},first with {CanId=2048},first with {Direction="unknown"} })
            Reject<InvalidDataException>(()=>Gd101Tp20.Review(c with {Frames=[f]}),"invalid normalized frame");

        // Change just one field of a fictional recording. Never send or replay to a device.
        void Stopped(Tp20Capture capture,string expected,string name)
        {
            var result=Gd101Tp20.Review(capture);
            check(result.State==expected && !result.Complete && !result.LiveAllowed,
                $"Offline TP {name} expects {expected}, got {result.State}");
        }
        Tp20Capture Replace(Tp20Capture sample,int index,string hex)
        {
            var frames=sample.Frames.ToArray();
            frames[index]=frames[index] with {Hex=hex};
            return sample with {Frames=frames};
        }
        Tp20Capture ByteAt(Tp20Capture sample,int index,int offset,byte value)
        {
            var bytes=DiagnosticHex.Parse(sample.Frames[index].Hex,8);
            bytes[offset]=value;
            return Replace(sample,index,Convert.ToHexString(bytes));
        }
        foreach (var (index,positions,state) in new[]{
            (0,new[]{0,1,2,3,4,5,6},"invalid-setup"), (1,new[]{0,1,2,3,5,6},"invalid-setup"),
            (2,new[]{0,1,3,5},"parameters"),(4,new[]{0,1,2,3,4},"wrong-command"),
            (9,new[]{0},"disconnect-failed"),(10,new[]{0},"disconnect-failed") })
        {
            var bytes=DiagnosticHex.Parse(c.Frames[index].Hex,8);
            foreach (var pos in positions)
                Stopped(ByteAt(c,index,pos,(byte)(bytes[pos]^0x80)),state,$"frame {index} byte {pos}");
            Stopped(Replace(c,index,"00"),state,"truncated frame "+index);
        }
        foreach (int id in new[]{0,0x200,0x200+c.Destination!.Value})
        {
            Tp20Capture SetId(Tp20Capture sample,int i,int p)=>ByteAt(ByteAt(sample,i,p,(byte)id),i,p+1,(byte)(id>>8));
            Stopped(SetId(SetId(c,0,4),1,2),"invalid-setup","reserved receive ID");
            Stopped(SetId(c,1,4),"invalid-setup","reserved send ID");
        }
        foreach (var bad in new[]{"A0008AFF0AFF","A0108AFF0AFF","A00401FF41FF"})
            Stopped(Replace(c,2,bad),"parameters","block size or timing");
        Stopped(Replace(c,5,"B100"),"invalid-ack","oversized acknowledgement");
        Stopped(ByteAt(c,6,0,0x40),"sequence-error","unexpected control");
        Stopped(c with { Frames=[first with {Direction="rx"},..c.Frames[1..]] },"wrong-channel","wrong direction");
    }
}
