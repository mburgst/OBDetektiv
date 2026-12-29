using System.Globalization;
using System.Net;
using System.Text;

namespace OBDetektiv.Core;

// A self-contained, private print view. Only encoded text enters the document.
public sealed class OfflineTestSheet
{
    private static string Encode(string text)=>WebUtility.HtmlEncode(VinMask.Apply(text));
    private readonly StringBuilder _body=new();

    public OfflineTestSheet(string title,string source)
    {
        _body.Append("""
            <!doctype html><html lang="de"><head><meta charset="utf-8">
            <meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src 'unsafe-inline'; base-uri 'none'; form-action 'none'">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <style>
            body{font:15px/1.45 system-ui,sans-serif;color:#142941;margin:2em auto;padding:0 1em;max-width:980px}
            header{font-weight:bold;letter-spacing:.08em;color:#00655f;border-bottom:3px solid #00776c;padding-bottom:.6em}
            h1{font-size:1.55em}h2{font-size:1.1em;margin:1.3em 0 .4em}
            table{border-collapse:collapse;width:100%;font-size:.92em}th,td{text-align:left;vertical-align:top;border-bottom:1px solid #c9d6dd;padding:.45em}
            th{background:#e5eff3}tr.flag{border-left:4px solid #b75a00;background:#fff3dd}
            p,td{overflow-wrap:anywhere}tr,li{break-inside:avoid}h2{break-after:avoid}
            @media print{body{margin:0;padding:0;font-size:10pt}@page{margin:14mm}}
            </style>
            """);
        _body.Append($"<title>{Encode(title)}</title></head><body><header>OBDetektiv · PRIVAT · {Encode(source)}</header><h1>{Encode(title)}</h1>");
    }

    public void Text(string text)=>_body.Append($"<p>{Encode(text)}</p>");
    public void Heading(string text)=>_body.Append($"<h2>{Encode(text)}</h2>");
    public void StartTable(params string[] labels)
    {
        _body.Append("<table><thead><tr>");
        foreach(var label in labels)_body.Append($"<th>{Encode(label)}</th>");
        _body.Append("</tr></thead><tbody>");
    }
    public void Row(bool flag,params string[] cells)
    {
        _body.Append(flag?"<tr class=\"flag\">":"<tr>");
        foreach(var cell in cells)_body.Append($"<td>{Encode(cell)}</td>");
        _body.Append("</tr>");
    }
    public void EndTable()=>_body.Append("</tbody></table>");
    public string Finish()=>_body.ToString()+"</body></html>";

    public static string Cruise(GraCycleComparison result)
    {
        var sheet=new OfflineTestSheet("Tempomat · Vergleich der Zündzyklen",
            result.Source=="simulation"?"SIMULATION":"OFFLINE · ungeprüft");
        sheet.Text("Stand · Automatik · Zündung an · Motor aus. GRA-Funktion und Spannung laut Angabe.");
        sheet.StartTable("Zyklus","Aufnahme UTC","GRA gemeldet","Spannung");
        void Context(string slot,GraCycleInfo info)
        {
            var c=info.Context;
            sheet.Row(false,slot+" · "+c.CycleId,info.CapturedUtc??"unbekannt",
                c.ReportedCruise switch {"working"=>"funktionierte","failed"=>"ausgefallen",_=>"unbekannt"},
                c.SupplyVolts is {} v?v.ToString(CultureInfo.GetCultureInfo("de-DE"))+" V":"unbekannt");
        }
        Context("A",result.A);
        Context("B",result.B);
        sheet.EndTable();
        sheet.Heading("Nächste Prüfung");
        sheet.Text(result.NextCheck);
        sheet.Text(result.Plan.FunctionContext);
        foreach(var contrast in result.Plan.Contrasts)sheet.Text(contrast.Finding);
        sheet.Heading($"Vergleichbar · {result.Plan.Complete} von {result.Plan.Planned} geplanten Spuren");
        sheet.Text("01 Motor · 16 Lenksäule · jeweils vor / bei / nach Betätigung · ? unbekannt");
        sheet.StartTable("Spur","A","B","Vergleich");
        static string Track(GraTrack? t)=>t==null?"fehlt":string.Join(" / ",t.Points.Select(p=>p.Active switch
            {true=>"an",false=>"aus",_=>"?"}));
        foreach(var r in result.Rows)
        {
            var state=r.ComparisonState switch
            {
                "blocked"=>"gesperrt","incomplete"=>r.ChangedPhases.Length>0?"Teildifferenz":"Lücke",
                "changed"=>"verschieden","same" when r.A!.State=="expected"=>"gleich",_=>"gleich auffällig"
            };
            sheet.Row(state!="gleich",GraFollowUp.Name(r.Module,r.Step),Track(r.A),Track(r.B),
                state+(r.ChangedPhases.Length>0?" · "+GraFollowUp.Phases(r.ChangedPhases):""));
        }
        sheet.EndTable();
        if(result.Plan.Open.Length>0)sheet.Heading("Offene Punkte");
        foreach(var item in result.Plan.Open)sheet.Text("□ "+item);
        sheet.Heading("Grenzen und Zuordnung");
        sheet.Text(result.Limit);
        sheet.Text("Drei einzelne Stichproben je Bedienung. Keine Live-Freigabe. Die Revisionen beziehen sich auf die gespeicherten Zyklusdaten.");
        sheet.Text("A · "+result.A.Revision);
        sheet.Text("B · "+result.B.Revision);
        return sheet.Finish();
    }
}
