using OBDetektiv.Core;
using System.Text;

internal static class SnapshotReplyChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var trace = ElmDataLab.Run("mil-on").Result.Trace;
        int Index(string command)
        {
            int index=Array.FindIndex(trace.Requests,e => e.Command==command);
            if (index<0) throw new InvalidOperationException("Missing demo request " + command);
            return index;
        }
        // Replace a reply in the synthetic capture, leaving all preceding evidence intact.
        ElmDataResult Reply(string command, string response, bool stop)
        {
            int index=Index(command);
            var requests=trace.Requests[..(stop ? index+1 : trace.Requests.Length)];
            requests[index]=requests[index] with { Hex=Convert.ToHexString(Encoding.ASCII.GetBytes(response+"\r>")) };
            return ElmVehicleData.ReviewSimulation(trace with { Requests=requests });
        }
        foreach (var (cmd,payload) in new[] {
            ("0101","4101"), ("010C","410C01"), ("017A","417A"), ("020000","4200"),
            ("020000","42000100000000"), ("020000","42000000"), ("020200","42020001"),
            ("020400","420400"), ("020C00","420C0000"), ("0600","4600"), ("0631","463101"),
            ("0900","490000"), ("0904","4904"), ("0904","490400"), ("0904","490411"),
            ("0904","49040101"), ("0906","4906"), ("0906","490600"), ("0906","490611"),
            ("0906","49060100"), ("090A","490A01") })
        {
            string body="7E8 0"+(payload.Length/2)+" "+string.Join(' ',payload.Chunk(2).Select(a=>new string(a)));
            var result=Reply(cmd,body,true);
            check(result.State=="invalid" && result.Trace.Requests.Length==Index(cmd)+1, "Invalid payload for " + cmd + " " + payload);
        }
        var wrongMid = Reply("0631","7E8 10 13 46 31 01 10 00 10\r7E8 21 00 00 00 15 32 01 10\r7E8 22 00 10 00 00 00 15 AA",true);
        check(wrongMid.State=="invalid","Mixed monitor IDs in one response");
        var badLength=Reply("0631","7E8 10 0B 46 31 01 10 00 10\r7E8 21 00 00 00 15 00 AA AA",true);
        check(badLength.State=="invalid","Trailing fragment after monitor record");
        var zero = Reply("020200","7E8 05 42 02 00 00 00",false);
        check(zero is { State:"ok", Data.FreezeFrameDtc:null }, "Empty freeze-frame DTC remains absent");
        var low = Reply("020200","7E8 05 42 02 00 00 01",false);
        check(low.Data?.FreezeFrameDtc=="P0001","Low byte alone is a DTC");
        var absent = Reply("020400","NO DATA",false);
        check(absent.Data!.NotAnswered.Any(x=>x.Contains("Freeze Frame")), "Missing freeze-frame value is explicitly identified");
    }
}
