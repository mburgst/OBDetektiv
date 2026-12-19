namespace OBDetektiv.Core;

public static class Gd101Tp20Lab
{
    // Invented 48-byte record. Block size four requires an intermediate ACK.
    public static Tp20Capture LongSample(string address)
    {
        var sample = Sample(address);
        var frames = sample.Frames[..6].ToList();
        int rx = frames[3].CanId, tx = frames[2].CanId;
        var record = new byte[48];
        record[0]=0x5A;
        record[1]=0x9B;
        System.Text.Encoding.ASCII.GetBytes($"DEMO00000{address} 00{address}").CopyTo(record,2);
        void Add(string direction, int id, string hex) =>
            frames.Add(new(frames.Count*3000,direction,id,hex));
        int offset=0;
        for (int seq=0;offset<record.Length;seq++)
        {
            int n=Math.Min(seq==0 ? 5 : 7,record.Length-offset);
            bool end=offset+n==record.Length, ack=end || (seq+1)%4==0;
            int op=end ? 0x10 : ack ? 0 : 0x20;
            Add("rx",rx,$"{op|seq:X2}" + (seq==0 ? "0030" : "") + Convert.ToHexString(record,offset,n));
            if (ack) Add("tx",tx,$"{0xB0+seq+1:X2}");
            offset+=n;
        }
        Add("tx",tx,"A8");
        Add("rx",rx,"A8");
        return sample with {Frames=frames.ToArray()};
    }

    // Fictional destinations and channels. Deliberately unrelated to diagnostic labels.
    public static Tp20Capture Sample(string address)
    {
        int n = address switch { "19"=>0, "03"=>1, "16"=>2, _=>throw new ArgumentException("19 | 03 | 16") };
        int dest = 0x59+n, rx = 0x360+n, tx = 0x740+n;
        return new(Gd101Tp20.Schema,"simulation","TP-DEMO",DateTimeOffset.UnixEpoch,address,
            "Erfundene Zuordnung im Offline-Test",dest,12.5m,Gd101Tp20.Transport,
            [
                new(0,"tx",0x200,$"{dest:X2} C0 00 10 {rx&255:X2} 03 01"),
                new(3000,"rx",0x200+dest,$"00 D0 {rx&255:X2} 03 {tx&255:X2} 07 01"),
                new(6000,"tx",tx,"A0 04 8A FF 0A FF"),
                new(9000,"rx",rx,"A1 04 8A FF 41 FF"),
                new(12000,"tx",tx,"10 00 02 1A 9B"),
                new(15000,"rx",rx,"B1"),
                new(18000,"rx",rx,"20 00 08 5A 9B 44 45 4D"),
                new(21000,"rx",rx,$"11 4F 2D {0x41+n:X2}"),
                new(24000,"tx",tx,"B2"),
                new(27000,"tx",tx,"A8"),
                new(30000,"rx",rx,"A8")
            ],true);
    }
}
